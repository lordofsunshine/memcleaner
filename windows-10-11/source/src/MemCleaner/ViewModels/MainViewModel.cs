using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MemCleaner.Infrastructure;
using MemCleaner.Localization;
using MemCleaner.Models;
using MemCleaner.Services;

namespace MemCleaner.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private static readonly SolidColorBrush AccentBrush = Frozen(0x3D, 0xDC, 0x84);
    private static readonly SolidColorBrush WarningBrush = Frozen(0xE2, 0xB4, 0x5F);
    private static readonly SolidColorBrush MutedBrush = Frozen(0x94, 0xA3, 0x9B);

    private readonly MemoryProbe _probe;
    private readonly MemoryCleanerService _cleaner;
    private readonly SettingsService _settingsService;
    private readonly HistoryService _historyService;
    private readonly AutoCleanService _autoClean;
    private readonly AutostartService _autostart;
    private readonly UpdateService _updateService = new();
    private readonly List<double> _samples = new();
    private readonly List<CleanupRecord> _records = new();
    private readonly AnimatedChannel _percentChannel = new();
    private readonly AnimatedChannel _usedChannel = new();
    private readonly AnimatedChannel _freeChannel = new();
    private readonly AnimatedChannel _cachedChannel = new();
    private readonly AnimatedChannel _commitChannel = new();
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _animationTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _statusTimer;
    private readonly CancellationTokenSource _cleanupCancellation = new();
    private readonly object _saveSync = new();
    private Task<bool> _pendingSave = Task.FromResult(true);
    private long _lastRefreshErrorTicks;
    private bool _shutdownFlushed;

    private bool _isSettingsPage;
    private bool _isBusy;
    private bool _uiVisible;
    private bool _showStatus;
    private bool _channelsReady;
    private bool _lastSaveSucceeded = true;
    private bool _autostartApplied;
    private double _commitLimit;
    private string _statusText = string.Empty;
    private Brush _statusBrush = MutedBrush;
    private string _lastTooltip = string.Empty;
    private double _usedPercent;
    private double[] _samplesView = Array.Empty<double>();
    private string _usedPercentText = "0%";
    private string _usedText = "0";
    private string _freeText = "0";
    private string _cachedText = "0";
    private string _standbyText = "0";
    private string _modifiedText = "0";
    private string _totalText = "0";
    private string _commitText = "0";
    private string _lastResult = string.Empty;
    private Brush _lastResultBrush = MutedBrush;
    private bool _hasLastResult;
    private bool _isCheckingUpdates;
    private bool _updateAvailable;
    private bool _updateNoticeDismissed;
    private string _updateVersion = string.Empty;
    private string _updateUrl = UpdateService.ReleasesPage;
    private string _updateStatusText = string.Empty;
    private Brush _updateStatusBrush = MutedBrush;

    public MainViewModel(
        MemoryProbe probe,
        MemoryCleanerService cleaner,
        SettingsService settingsService,
        AppSettings initialSettings,
        IReadOnlyList<CleanupRecord> initialHistory,
        HistoryService historyService,
        AutoCleanService autoClean,
        AutostartService autostart)
    {
        _probe = probe;
        _cleaner = cleaner;
        _settingsService = settingsService;
        _historyService = historyService;
        _autoClean = autoClean;
        _autostart = autostart;

        ActiveSettings = initialSettings.Clone();
        Loc.Apply(Loc.ParseSetting(ActiveSettings.Language));
        _autoClean.Settings = ActiveSettings;

        Settings = new SettingsViewModel(ActiveSettings);
        Settings.Changed += OnSettingsChanged;
        Settings.LanguageChanged += OnLanguageChanged;

        History = new ObservableCollection<HistoryRow>();
        _records.AddRange(initialHistory);
        RebuildHistory();

        CleanCommand = new AsyncRelayCommand(() => RunCleanAsync(CleanupTrigger.Manual), () => !IsBusy);
        NavigateCommand = new RelayCommand(Navigate);
        ResetSettingsCommand = new RelayCommand(_ => Settings.ResetToDefaults());
        CheckUpdatesCommand = new AsyncRelayCommand(() => CheckUpdatesAsync(true), () => !_isCheckingUpdates);
        OpenUpdateCommand = new RelayCommand(_ => OpenUpdatePage());
        DismissUpdateCommand = new RelayCommand(_ =>
        {
            _updateNoticeDismissed = true;
            OnPropertyChanged(nameof(ShowUpdateNotice));
        });

        _timer = new DispatcherTimer
        {
            Interval = ActiveSettings.AutoCleanEnabled ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(10)
        };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();

        _animationTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _animationTimer.Tick += (_, _) => StepAnimation();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            PersistSettings();
        };

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(3200) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            ShowStatus = false;
        };

        Refresh();
        _ = ReconcileAutostartAsync();
        _ = CheckUpdatesOnStartupAsync();
    }

    public event EventHandler? SettingsApplied;
    public event EventHandler<string>? NotificationRequested;
    public event EventHandler<string>? TooltipUpdated;
    public event EventHandler? LanguageChanged;

    public AppSettings ActiveSettings { get; }
    public SettingsViewModel Settings { get; }
    public ObservableCollection<HistoryRow> History { get; }
    public ICommand CleanCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand ResetSettingsCommand { get; }
    public ICommand CheckUpdatesCommand { get; }
    public ICommand OpenUpdateCommand { get; }
    public ICommand DismissUpdateCommand { get; }

    public bool IsOverviewPage => !_isSettingsPage;

    public bool IsSettingsPage
    {
        get => _isSettingsPage;
        private set
        {
            if (SetProperty(ref _isSettingsPage, value))
            {
                OnPropertyChanged(nameof(IsOverviewPage));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CleanButtonText));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string CleanButtonText => Loc.T(IsBusy ? "cleanButtonBusy" : "cleanButton");

    public bool ShowStatus
    {
        get => _showStatus;
        private set => SetProperty(ref _showStatus, value);
    }

    public string SaveStatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public Brush SaveStatusBrush
    {
        get => _statusBrush;
        private set => SetProperty(ref _statusBrush, value);
    }

    public double UsedPercent
    {
        get => _usedPercent;
        private set => SetProperty(ref _usedPercent, value);
    }

    public double[] Samples
    {
        get => _samplesView;
        private set => SetProperty(ref _samplesView, value);
    }

    public string UsedPercentText
    {
        get => _usedPercentText;
        private set => SetProperty(ref _usedPercentText, value);
    }

    public string UsedText
    {
        get => _usedText;
        private set => SetProperty(ref _usedText, value);
    }

    public string AvailableText
    {
        get => _freeText;
        private set => SetProperty(ref _freeText, value);
    }

    public string CachedText
    {
        get => _cachedText;
        private set => SetProperty(ref _cachedText, value);
    }

    public string StandbyText
    {
        get => _standbyText;
        private set => SetProperty(ref _standbyText, value);
    }

    public string ModifiedText
    {
        get => _modifiedText;
        private set => SetProperty(ref _modifiedText, value);
    }

    public string TotalText
    {
        get => _totalText;
        private set => SetProperty(ref _totalText, value);
    }

    public string CommitText
    {
        get => _commitText;
        private set => SetProperty(ref _commitText, value);
    }

    public string LastResult
    {
        get => _lastResult;
        private set => SetProperty(ref _lastResult, value);
    }

    public Brush LastResultBrush
    {
        get => _lastResultBrush;
        private set => SetProperty(ref _lastResultBrush, value);
    }

    public bool HasLastResult
    {
        get => _hasLastResult;
        private set => SetProperty(ref _hasLastResult, value);
    }

    public bool IsAutoEnabled
    {
        get => Settings.AutoCleanEnabled;
        set => Settings.AutoCleanEnabled = value;
    }

    public string AutoSummary
    {
        get
        {
            if (!ActiveSettings.AutoCleanEnabled)
            {
                return Loc.T("autoOff");
            }

            var parts = new List<string>();

            if (ActiveSettings.UseInterval)
            {
                parts.Add(Loc.F("autoEvery", ActiveSettings.IntervalMinutes));
            }

            if (ActiveSettings.UseThreshold)
            {
                parts.Add(Loc.F("autoAtThreshold", ActiveSettings.ThresholdPercent));
            }

            if (parts.Count == 0)
            {
                return Loc.T("autoNone");
            }

            var summary = Humanize.Join(parts);
            return char.ToUpper(summary[0], Loc.Current.Culture) + summary[1..];
        }
    }

    public string AutoDetails
    {
        get
        {
            if (History.Count == 0)
            {
                return Loc.T("autoLastNone");
            }

            var last = History[0];
            return Loc.F("autoLast", last.Time, last.AvailableIncrease);
        }
    }

    public string AreasText => Humanize.Areas(ActiveSettings.Areas);

    public string AreasLine => Loc.F("overviewAreasPrefix", AreasText);

    public string TotalLabel => Humanize.TotalOf(TotalText);

    public bool HasHistory => History.Count > 0;

    public bool MinimizeToTray => ActiveSettings.MinimizeToTray;

    public string VersionText => BuildVersionText();

    public string InstalledVersionText => Loc.F("versionLabel", UpdateService.CurrentVersionText);

    public bool ShowUpdateNotice => _updateAvailable && !_updateNoticeDismissed;

    public string UpdateMessage => Loc.F("updateAvailable", _updateVersion);

    public string UpdateStatusText => _updateStatusText;

    public Brush UpdateStatusBrush => _updateStatusBrush;

    public bool HasUpdateStatus => _updateStatusText.Length > 0;

    public void Navigate(object? parameter)
    {
        switch (parameter as string)
        {
            case "settings":
                IsSettingsPage = true;
                break;
            case "overview":
                IsSettingsPage = false;
                break;
        }
    }

    public void SetUiVisible(bool visible)
    {
        if (_uiVisible == visible)
        {
            return;
        }

        _uiVisible = visible;
        _timer.Interval = visible
            ? TimeSpan.FromMilliseconds(1500)
            : ActiveSettings.AutoCleanEnabled ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(10);

        if (visible)
        {
            Refresh();
        }
        else
        {
            _animationTimer.Stop();
        }
    }

    public void SetHotkeyRegistered(bool registered)
    {
        Settings.SetHotkeyMessage(registered ? string.Empty : Loc.T("hotkeyTaken"));
    }

    public async Task RunCleanAsync(CleanupTrigger trigger)
    {
        try
        {
            await RunCleanCoreAsync(trigger);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            LogService.Error("Cleanup command failed.", error);
            IsBusy = false;
            _autoClean.IsBusy = false;
        }
    }

    private async Task RunCleanCoreAsync(CleanupTrigger trigger)
    {
        if (IsBusy)
        {
            return;
        }

        if (ActiveSettings.Areas == CleanupArea.None)
        {
            LastResultBrush = WarningBrush;
            HasLastResult = true;
            LastResult = Loc.T("validationAreas");
            return;
        }

        IsBusy = true;
        _autoClean.IsBusy = true;
        HasLastResult = true;
        LastResultBrush = MutedBrush;
        LastResult = Loc.T(trigger == CleanupTrigger.Manual ? "resultCleaning" : "resultAutoStarted");

        CleanResult? result = null;
        Exception? failure = null;

        try
        {
            result = await _cleaner.CleanAsync(ActiveSettings.Areas, ActiveSettings.ExcludedProcesses, _cleanupCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error)
        {
            failure = error;
            LogService.Error("Memory cleanup failed.", error);
        }
        finally
        {
            IsBusy = false;
            _autoClean.IsBusy = false;
        }

        if (failure is not null)
        {
            _autoClean.NotifyFailed();
            LastResultBrush = WarningBrush;
            LastResult = Loc.F("resultFailed", failure.Message);
            return;
        }

        if (result is null)
        {
            return;
        }

        if (result.Succeeded
            && result.CompletedAreas > 0
            && result.AvailableIncreaseBytes >= CleanupThresholds.HistoryBytes)
        {
            _autoClean.NotifyCleaned();
        }
        else if (!result.Cancelled)
        {
            _autoClean.NotifyFailed();
        }

        if (result.Cancelled)
        {
            LastResultBrush = MutedBrush;
            LastResult = Loc.T("resultCancelled");
            return;
        }

        var meaningful = result.AvailableIncreaseBytes >= CleanupThresholds.HistoryBytes;

        if (result.Errors.Count > 0)
        {
            LastResultBrush = WarningBrush;
            var prefix = meaningful
                ? Loc.F("resultPartial", Humanize.Bytes(result.AvailableIncreaseBytes))
                : Loc.T("resultPartialNoIncrease");
            var rest = result.Errors.Count > 1 ? Loc.F("resultPartialMore", result.Errors.Count - 1) : string.Empty;
            LastResult = prefix + result.Errors[0] + "." + rest;
        }
        else if (!meaningful)
        {
            LastResultBrush = MutedBrush;
            LastResult = Loc.T("resultNothing");
        }
        else
        {
            LastResultBrush = AccentBrush;
            LastResult = Loc.F("resultAvailableIncrease", Humanize.Bytes(result.AvailableIncreaseBytes), Humanize.Seconds(result.Duration.TotalSeconds));
        }

        if (meaningful)
        {
            var record = new CleanupRecord
            {
                Timestamp = DateTime.Now,
                AvailableIncreaseBytes = result.AvailableIncreaseBytes,
                DurationSeconds = result.Duration.TotalSeconds,
                Trigger = trigger
            };

            var historySaved = await Task.Run(() => _historyService.Append(record));
            if (!historySaved)
            {
                LogService.Warn("The cleanup record could not be saved to disk.");
                LastResultBrush = WarningBrush;
                LastResult += Loc.T("historySaveFailed");
            }
            else
            {
                _records.Insert(0, record);
            }

            while (_records.Count > HistoryService.Limit)
            {
                _records.RemoveAt(_records.Count - 1);
            }

            if (historySaved)
            {
                RebuildHistory();
                OnPropertyChanged(nameof(HasHistory));
                OnPropertyChanged(nameof(AutoDetails));
            }
        }

        if (trigger != CleanupTrigger.Manual
            && ActiveSettings.NotifyOnClean
            && result.AvailableIncreaseBytes >= CleanupThresholds.NotificationBytes)
        {
            NotificationRequested?.Invoke(this, Loc.F("notifyAvailableIncrease", Humanize.Bytes(result.AvailableIncreaseBytes)));
        }

        Refresh();
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsAutoEnabled));
        OnPropertyChanged(nameof(AutoSummary));
        _timer.Interval = _uiVisible ? TimeSpan.FromMilliseconds(1500) : ActiveSettings.AutoCleanEnabled ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(10);
        OnPropertyChanged(nameof(AreasText));
        OnPropertyChanged(nameof(AreasLine));
        OnPropertyChanged(nameof(MinimizeToTray));
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        Loc.Apply(Loc.ParseSetting(ActiveSettings.Language));
        RebuildHistory();
        ApplyAnimatedTexts();
        Settings.RefreshFromModel();
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(InstalledVersionText));
        OnPropertyChanged(nameof(UpdateMessage));
        SetUpdateStatus(string.Empty, MutedBrush);
        OnPropertyChanged(string.Empty);

        if (ShowStatus && SaveStatusText.Length > 0)
        {
            SaveStatusText = Loc.T(_lastSaveSucceeded ? "savedStatus" : "saveFailedStatus");
        }

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PersistSettings()
    {
        var snapshot = ActiveSettings.Clone();
        lock (_saveSync)
        {
            _pendingSave = _pendingSave.ContinueWith(
                _ => Task.Run(() => _settingsService.Save(snapshot)),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default).Unwrap();
            _ = UpdateSaveStatusAsync(_pendingSave, snapshot);
        }
    }

    private async Task UpdateSaveStatusAsync(Task<bool> pendingSave, AppSettings snapshot)
    {
        var success = false;
        try
        {
            success = await pendingSave.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            LogService.Error("Settings persistence failed.", error);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        await dispatcher.InvokeAsync(() =>
        {
            _lastSaveSucceeded = success;
            if (success)
            {
                SaveStatusText = Loc.T("savedStatus");
                SaveStatusBrush = AccentBrush;
                SettingsApplied?.Invoke(this, EventArgs.Empty);

                if (_autostartApplied != snapshot.StartWithWindows)
                {
                    _ = ApplyAutostartAsync(snapshot.StartWithWindows);
                }
            }
            else
            {
                SaveStatusText = Loc.T("saveFailedStatus");
                SaveStatusBrush = WarningBrush;
            }

            ShowStatus = true;
            _statusTimer.Stop();
            _statusTimer.Start();
        });
    }

    public void FlushPendingSettings()
    {
        if (_shutdownFlushed)
        {
            return;
        }

        _shutdownFlushed = true;
        _saveTimer.Stop();
        _statusTimer.Stop();
        _animationTimer.Stop();
        _timer.Stop();

        try
        {
            Task<bool> pending;
            lock (_saveSync)
            {
                pending = _pendingSave;
            }
            pending.GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            LogService.Error("A pending settings save failed during shutdown.", error);
        }

        _lastSaveSucceeded = _settingsService.Save(ActiveSettings);
        if (!_lastSaveSucceeded)
        {
            LogService.Warn("The final settings save failed during shutdown.");
        }
        _cleanupCancellation.Cancel();
    }

    private async Task ReconcileAutostartAsync()
    {
        var result = await _autostart.ApplyAsync(ActiveSettings.StartWithWindows, Environment.ProcessPath);
        _autostartApplied = ActiveSettings.StartWithWindows && result.Success;
        if (!result.Success)
        {
            Settings.SetAutostartMessage(result.Message);
            SaveStatusText = result.Message;
            SaveStatusBrush = WarningBrush;
            ShowStatus = true;
        }
    }

    private async Task ApplyAutostartAsync(bool enabled)
    {
        var result = await _autostart.ApplyAsync(enabled, Environment.ProcessPath);

        if (result.Success)
        {
            _autostartApplied = enabled;
            Settings.SetAutostartMessage(string.Empty);
            return;
        }

        Settings.SetAutostartMessage(result.Message);
        SaveStatusText = result.Message;
        SaveStatusBrush = WarningBrush;
        ShowStatus = true;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void Refresh()
    {
        try
        {
            var snapshot = _probe.Read();
            var tooltip = Loc.F(
                "tooltipLine",
                Humanize.Percent(snapshot.UsedPercent),
                Humanize.Bytes(snapshot.AvailableBytes));

            if (tooltip != _lastTooltip)
            {
                _lastTooltip = tooltip;
                TooltipUpdated?.Invoke(this, tooltip);
            }

            var trigger = _autoClean.Evaluate(snapshot);

            if (trigger.HasValue)
            {
                _ = RunCleanAsync(trigger.Value);
            }

            _samples.Add(snapshot.UsedPercent);
            if (_samples.Count > 60)
            {
                _samples.RemoveAt(0);
            }

            if (!_uiVisible)
            {
                return;
            }

            Samples = _samples.ToArray();
            UsedPercent = snapshot.UsedPercent;
            TotalText = Humanize.Bytes(snapshot.TotalBytes);
            _commitLimit = snapshot.CommitLimitBytes;
            StandbyText = Humanize.Bytes(snapshot.StandbyBytes);
            ModifiedText = Humanize.Bytes(snapshot.ModifiedBytes);

            if (!_channelsReady)
            {
                _percentChannel.Jump(snapshot.UsedPercent);
                _usedChannel.Jump(snapshot.UsedBytes);
                _freeChannel.Jump(snapshot.AvailableBytes);
                _cachedChannel.Jump(snapshot.CachedBytes);
                _commitChannel.Jump(snapshot.CommitBytes);
                _channelsReady = true;
                ApplyAnimatedTexts();
            }
            else
            {
                var stamp = Stopwatch.GetTimestamp();
                _percentChannel.AnimateTo(snapshot.UsedPercent, stamp);
                _usedChannel.AnimateTo(snapshot.UsedBytes, stamp);
                _freeChannel.AnimateTo(snapshot.AvailableBytes, stamp);
                _cachedChannel.AnimateTo(snapshot.CachedBytes, stamp);
                _commitChannel.AnimateTo(snapshot.CommitBytes, stamp);
                _animationTimer.Start();
            }

        }
        catch (Exception error)
        {
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref _lastRefreshErrorTicks) > 30000)
            {
                Interlocked.Exchange(ref _lastRefreshErrorTicks, now);
                LogService.Error("Could not refresh memory statistics.", error);
            }
        }
    }

    private void StepAnimation()
    {
        var stamp = Stopwatch.GetTimestamp();
        var active = _percentChannel.Step(stamp);
        active |= _usedChannel.Step(stamp);
        active |= _freeChannel.Step(stamp);
        active |= _cachedChannel.Step(stamp);
        active |= _commitChannel.Step(stamp);

        if (active)
        {
            ApplyAnimatedTexts();
        }
        else
        {
            _animationTimer.Stop();
        }
    }

    private void ApplyAnimatedTexts()
    {
        UsedPercentText = Humanize.Percent(_percentChannel.Value);
        UsedText = Humanize.Bytes(_usedChannel.Value);
        AvailableText = Humanize.Bytes(_freeChannel.Value);
        CachedText = Humanize.Bytes(_cachedChannel.Value);
        CommitText = Humanize.Bytes(_commitChannel.Value) + " " + Humanize.TotalOf(Humanize.Bytes(_commitLimit));
    }

    private void RebuildHistory()
    {
        History.Clear();

        foreach (var record in _records.Take(HistoryService.Limit))
        {
            History.Add(new HistoryRow(record));
        }
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4), _cleanupCancellation.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await CheckUpdatesAsync(false);
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (_isCheckingUpdates)
        {
            return;
        }

        _isCheckingUpdates = true;

        if (manual)
        {
            SetUpdateStatus(Loc.T("updateChecking"), MutedBrush);
        }

        try
        {
            var result = await _updateService.CheckAsync(_cleanupCancellation.Token);

            switch (result.Status)
            {
                case UpdateCheckStatus.Available:
                    _updateAvailable = true;
                    _updateVersion = result.Version;
                    _updateUrl = string.IsNullOrWhiteSpace(result.Url) ? UpdateService.ReleasesPage : result.Url;
                    _updateNoticeDismissed = false;
                    OnPropertyChanged(nameof(UpdateMessage));
                    OnPropertyChanged(nameof(ShowUpdateNotice));
                    if (manual)
                    {
                        SetUpdateStatus(Loc.F("updateNew", result.Version), AccentBrush);
                    }
                    break;

                case UpdateCheckStatus.UpToDate:
                    _updateAvailable = false;
                    _updateNoticeDismissed = false;
                    OnPropertyChanged(nameof(ShowUpdateNotice));
                    if (manual)
                    {
                        SetUpdateStatus(Loc.T("updateUpToDate"), AccentBrush);
                    }
                    break;

                default:
                    if (manual)
                    {
                        SetUpdateStatus(Loc.T("updateFailed"), WarningBrush);
                    }
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            LogService.Error("The update check failed unexpectedly.", error);
            if (manual)
            {
                SetUpdateStatus(Loc.T("updateFailed"), WarningBrush);
            }
        }
        finally
        {
            _isCheckingUpdates = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void OpenUpdatePage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_updateUrl) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            LogService.Warn("The release page could not be opened: " + error.Message);
            SetUpdateStatus(Loc.T("updateOpenFailed"), WarningBrush);
        }
    }

    private void SetUpdateStatus(string text, Brush brush)
    {
        _updateStatusText = text ?? string.Empty;
        _updateStatusBrush = brush;
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(UpdateStatusBrush));
        OnPropertyChanged(nameof(HasUpdateStatus));
    }

    private static string BuildVersionText()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        var text = version is null ? "1.0.0" : version.ToString(3);
        return Loc.F("versionLabel", text) + " · lordofsunshine";
    }

    private static SolidColorBrush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
