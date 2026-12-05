using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MemCleaner.Localization;
using MemCleaner.Models;
using MemCleaner.Services;
using MemCleaner.ViewModels;

namespace MemCleaner;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private TrayService? _tray;
    private HotkeyService? _hotkey;
    private MainWindow? _window;
    private MainViewModel? _viewModel;
    private Thread? _listener;
    private volatile bool _exiting;
    private bool _errorReported;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterExceptionHandlers();

        var startHidden = HasArgument(e.Args, "--tray");
        var elevationRequested = HasArgument(e.Args, "--elevated");
        var removeAutostart = HasArgument(e.Args, "--remove-autostart");

        if (!ElevationService.IsElevated())
        {
            if (elevationRequested)
            {
                ShowStartupError(Loc.T("adminRequired"));
                Shutdown();
                return;
            }

            var arguments = startHidden ? "--elevated --tray" : "--elevated";
            if (removeAutostart)
            {
                arguments += " --remove-autostart";
            }

            if (ElevationService.TryStartElevated(arguments))
            {
                Shutdown();
                return;
            }

            ShowStartupError(Loc.T("adminRequired"));
            Shutdown();
            return;
        }

        if (removeAutostart)
        {
            if (!AutostartService.RemoveAllOwnedTasks())
            {
                ShowStartupError(Loc.T("autostartDeleteFailed"));
            }
            Shutdown();
            return;
        }

        var settingsService = new SettingsService();
        var historyService = new HistoryService();
        AppSettings settings;
        IReadOnlyList<CleanupRecord> initialHistory;

        try
        {
            var startupData = await Task.Run(() => (Settings: settingsService.Load(), History: historyService.Load()));
            settings = startupData.Settings;
            initialHistory = startupData.History;
        }
        catch (Exception error)
        {
            LogService.Error("Startup data could not be loaded.", error);
            settings = AppSettings.CreateDefault();
            initialHistory = Array.Empty<CleanupRecord>();
        }

        Loc.Apply(Loc.ParseSetting(settings.Language));

        try
        {
            _activateEvent = EventWaitHandleAcl.Create(
                false,
                EventResetMode.AutoReset,
                BuildEventName(),
                out _,
                BuildEventSecurity());
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            LogService.Error("The activation event could not be created.", error);
            try
            {
                _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, BuildEventName());
            }
            catch (Exception fallbackError) when (fallbackError is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
            {
                LogService.Error("The activation event fallback could not be created.", fallbackError);
            }
        }

        if (!TryCreateMutex(BuildInstanceName(), out var alreadyRunning))
        {
            if (alreadyRunning)
            {
                SignalActivation();
            }
            else
            {
                ShowStartupError(Loc.T("startupLockFailed"));
            }
            _activateEvent?.Dispose();
            _activateEvent = null;
            Shutdown();
            return;
        }

        var probe = new MemoryProbe();
        var cleaner = new MemoryCleanerService(probe);
        var autoClean = new AutoCleanService();
        var autostart = new AutostartService();
        _viewModel = new MainViewModel(probe, cleaner, settingsService, settings, initialHistory, historyService, autoClean, autostart);

        _tray = new TrayService();
        _tray.OpenRequested += ShowWindow;
        _tray.CleanRequested += () => _ = _viewModel.RunCleanAsync(CleanupTrigger.Manual);
        _tray.SettingsRequested += () =>
        {
            ShowWindow();
            _viewModel.Navigate("settings");
        };
        _tray.ExitRequested += ExitApplication;
        _tray.AutoCleanToggled += () => _viewModel.IsAutoEnabled = !_viewModel.IsAutoEnabled;
        _tray.AutoCleanChecked = _viewModel.IsAutoEnabled;

        _viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.IsAutoEnabled))
            {
                _tray.AutoCleanChecked = _viewModel.IsAutoEnabled;
            }
        };
        _viewModel.TooltipUpdated += (_, text) => _tray.UpdateTooltip(text);
        _viewModel.NotificationRequested += (_, message) => _tray.Notify(message);
        _viewModel.LanguageChanged += (_, _) => _tray.RefreshLanguage();

        _hotkey = new HotkeyService(() => _ = _viewModel.RunCleanAsync(CleanupTrigger.Manual));
        var hotkeyRegistered = _hotkey.SetEnabled(_viewModel.ActiveSettings.HotkeyEnabled);
        _viewModel.SetHotkeyRegistered(!_viewModel.ActiveSettings.HotkeyEnabled || hotkeyRegistered);

        _viewModel.SettingsApplied += (_, _) =>
        {
            var enabled = _viewModel.ActiveSettings.HotkeyEnabled;
            var registered = _hotkey?.SetEnabled(enabled) ?? false;
            _viewModel.SetHotkeyRegistered(!enabled || registered);
        };

        StartActivationListener();

        if (!startHidden)
        {
            ShowWindow();
        }

        LogService.Info("memcleaner started.");
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _viewModel?.FlushPendingSettings();
        if (_window is not null)
        {
            _window.ForceClose = true;
        }
        base.OnSessionEnding(e);
    }

    private static bool HasArgument(IEnumerable<string> arguments, string expected)
        => arguments.Any(argument => string.Equals(argument, expected, StringComparison.OrdinalIgnoreCase));

    private static void ShowStartupError(string message)
    {
        MessageBox.Show(message, "memcleaner", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private bool TryCreateMutex(string name, out bool alreadyRunning)
    {
        alreadyRunning = false;
        try
        {
            _mutex = MutexAcl.Create(true, name, out var created, BuildMutexSecurity());
            if (created)
            {
                return true;
            }

            alreadyRunning = true;
            _mutex.Dispose();
            _mutex = null;
            return false;
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            LogService.Error("The single-instance mutex could not be created.", error);
            _mutex?.Dispose();
            _mutex = null;
            return false;
        }
    }

    private void SignalActivation()
    {
        try
        {
            _activateEvent?.Set();
        }
        catch (Exception error) when (error is ObjectDisposedException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not signal the running instance: " + error.Message);
        }
    }

    private void RegisterExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            LogService.Error("Unhandled interface error.", args.Exception);
            args.Handled = true;
            if (_errorReported)
            {
                return;
            }
            _errorReported = true;
            MessageBox.Show(Loc.T("unexpectedError"), "memcleaner", MessageBoxButton.OK, MessageBoxImage.Warning);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogService.Error("Unhandled application error.", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogService.Error("A background task failed.", args.Exception);
            args.SetObserved();
        };
    }

    private void StartActivationListener()
    {
        if (_activateEvent is null)
        {
            return;
        }

        _listener = new Thread(() =>
        {
            while (!_exiting)
            {
                try
                {
                    if (!_activateEvent.WaitOne(500))
                    {
                        continue;
                    }
                    if (_exiting)
                    {
                        break;
                    }
                    Dispatcher.BeginInvoke(ShowWindow);
                }
                catch (Exception error) when (error is ObjectDisposedException or TaskCanceledException or InvalidOperationException)
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "MemCleaner.ActivationListener"
        };

        _listener.Start();
    }

    private void ShowWindow()
    {
        if (_viewModel is null)
        {
            return;
        }

        if (_window is null)
        {
            _window = new MainWindow { DataContext = _viewModel };
            MainWindow = _window;
            new WindowInteropHelper(_window).EnsureHandle();
            WindowAppearance.ApplyDarkFrame(_window);
            _window.IsVisibleChanged += (_, _) => UpdateUiVisibility();
            _window.StateChanged += (_, _) => UpdateUiVisibility();
        }

        if (!_window.IsVisible)
        {
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
        _window.Topmost = true;
        _window.Topmost = false;
        UpdateUiVisibility();
    }

    private void UpdateUiVisibility()
    {
        if (_window is null || _viewModel is null)
        {
            return;
        }

        _viewModel.SetUiVisible(_window.IsVisible && _window.WindowState != WindowState.Minimized);
    }

    private void ExitApplication()
    {
        _viewModel?.FlushPendingSettings();
        if (_window is not null)
        {
            _window.ForceClose = true;
            _window.Close();
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        _viewModel?.FlushPendingSettings();
        _listener?.Join(600);
        _hotkey?.Dispose();
        _tray?.Dispose();
        _activateEvent?.Dispose();

        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        _mutex?.Dispose();
        LogService.Info("memcleaner stopped.");
        LogService.Shutdown();
        base.OnExit(e);
    }

    private static MutexSecurity BuildMutexSecurity()
    {
        var security = new MutexSecurity();
        var user = WindowsIdentity.GetCurrent().User;
        if (user is not null)
        {
            security.AddAccessRule(new MutexAccessRule(user, MutexRights.FullControl, AccessControlType.Allow));
        }
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        security.AddAccessRule(new MutexAccessRule(system, MutexRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private static EventWaitHandleSecurity BuildEventSecurity()
    {
        var security = new EventWaitHandleSecurity();
        var user = WindowsIdentity.GetCurrent().User;
        if (user is not null)
        {
            security.AddAccessRule(new EventWaitHandleAccessRule(user, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        }
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        security.AddAccessRule(new EventWaitHandleAccessRule(system, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private static string BuildInstanceName() => "Local\\MemCleaner.Instance." + AppPaths.InstanceKey;
    private static string BuildEventName() => "Local\\MemCleaner.Activate." + AppPaths.InstanceKey;
}
