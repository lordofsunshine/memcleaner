using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace MemCleanerLegacy
{
    internal static class Program
    {
        private static Mutex _mutex;
        private static EventWaitHandle _activate;

        [STAThread]
        private static void Main(string[] args)
        {
            Environment.CurrentDirectory = AppDomain.CurrentDomain.BaseDirectory;
            if (!NativeMethods.SetDllDirectory(string.Empty))
            {
                LegacyLog.Warn("The current directory could not be removed from the native DLL search path.");
            }

            var hidden = HasArgument(args, "--tray");
            var elevatedRequested = HasArgument(args, "--elevated");
            var removeAutostart = HasArgument(args, "--remove-autostart");

            if (!IsElevated())
            {
                if (elevatedRequested)
                {
                    MessageBox.Show(L.T("adminRequired"), "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var arguments = hidden ? "--elevated --tray" : "--elevated";
                if (removeAutostart)
                {
                    arguments += " --remove-autostart";
                }

                if (!StartElevated(arguments))
                {
                    MessageBox.Show(L.T("adminRequired"), "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            if (removeAutostart)
            {
                var message = Autostart.RemoveAllOwnedTasks();
                if (!string.IsNullOrEmpty(message))
                {
                    MessageBox.Show(message, "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            string instanceKey;
            try
            {
                instanceKey = LegacyStorage.InstanceKey;
            }
            catch (Exception error)
            {
                LegacyLog.WriteEmergency("Protected application storage could not be initialized: " + error);
                MessageBox.Show(L.T("unexpectedError"), "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var instanceName = "Local\\memcleaner-legacy." + instanceKey;
            var eventName = "Local\\memcleaner-legacy-activate." + instanceKey;

            try
            {
                _activate = new EventWaitHandle(false, EventResetMode.AutoReset, eventName, out _, BuildEventSecurity());
            }
            catch (Exception error)
            {
                LegacyLog.Error("The activation event could not be created with restricted access.", error);
                try
                {
                    _activate = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
                }
                catch (Exception fallbackError)
                {
                    LegacyLog.Error("The activation event could not be created.", fallbackError);
                    MessageBox.Show(L.T("unexpectedError"), "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            try
            {
                _mutex = new Mutex(true, instanceName, out var first, BuildMutexSecurity());
                if (!first)
                {
                    SignalActivation();
                    _activate.Close();
                    _mutex.Close();
                    return;
                }
            }
            catch (Exception error)
            {
                LegacyLog.Error("The single-instance lock could not be created.", error);
                MessageBox.Show(L.T("unexpectedError"), "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _activate.Close();
                return;
            }

            var settings = LegacySettings.Load();
            L.Apply(settings.Language);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (sender, e) => ReportFatal(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (sender, e) => ReportFatal(e.ExceptionObject as Exception);

            try
            {
                Application.Run(new MainForm(settings, hidden, _activate));
            }
            finally
            {
                _activate.Close();
                ReleaseMutex();
            }
        }

        private static bool HasArgument(string[] args, string expected)
        {
            return args != null && Array.Exists(args, item => string.Equals(item, expected, StringComparison.OrdinalIgnoreCase));
        }

        private static void ReleaseMutex()
        {
            if (_mutex == null)
            {
                return;
            }

            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }
            _mutex.Close();
            _mutex = null;
        }

        private static bool IsElevated()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void SignalActivation()
        {
            try
            {
                _activate.Set();
            }
            catch (Exception)
            {
            }
        }

        private static bool StartElevated(string arguments)
        {
            try
            {
                var info = new ProcessStartInfo(Application.ExecutablePath, arguments)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                };

                Process.Start(info);
                return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        private static MutexSecurity BuildMutexSecurity()
        {
            var security = new MutexSecurity();
            var user = WindowsIdentity.GetCurrent().User;

            if (user != null)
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

            if (user != null)
            {
                security.AddAccessRule(new EventWaitHandleAccessRule(user, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            }

            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            security.AddAccessRule(new EventWaitHandleAccessRule(system, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            return security;
        }

        private static void ReportFatal(Exception error)
        {
            if (error != null)
            {
                LegacyLog.Error("Fatal application error.", error);
            }

            MessageBox.Show(L.T("unexpectedError"), "memcleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
