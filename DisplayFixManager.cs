using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace LegionGo2Installer
{
    // Windows-only lifecycle management. The embedded helper itself never needs
    // administrator privileges, and uses an interactive, least-privilege task.
    internal static class DisplayFixManager
    {
        private const string MpoPath = @"SOFTWARE\Microsoft\Windows\Dwm";
        private const string MpoValue = "OverlayTestMode";
        private const string StatePath = @"Software\LegionGoAMDDriverToolkit\DisplayFix";
        private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StandaloneRunName = "LegionGoEGPUDisplayFix";
        private const string ResourceName = "EGpuDisplayFix.exe";
        private static string Sid
        {
            get { return WindowsIdentity.GetCurrent().User.Value; }
        }
        private static string TaskName { get { return "LegionGoEGPUDisplayFix-" + Sid; } }
        private static string HelperPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "LegionGoAMDDriverToolkit", "DisplayFix", Sid, "eGPUDisplayFix.exe");
            }
        }

        internal sealed class State
        {
            internal bool Enabled;
            internal bool LegacyAlways;
            internal bool HelperPresent;
            internal bool MpoDisabled;
            internal bool CanRestoreMpo;
        }

        internal static State ReadState()
        {
            string xml;
            bool exists = TaskExists(out xml);
            return new State
            {
                Enabled = exists,
                LegacyAlways = exists && xml.IndexOf("--always", StringComparison.OrdinalIgnoreCase) >= 0,
                HelperPresent = File.Exists(HelperPath),
                MpoDisabled = IsMpoDisabled(),
                CanRestoreMpo = HasMpoBackup()
            };
        }

        internal static bool IsMpoDisabled()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(MpoPath))
            {
                object raw = k == null ? null : k.GetValue(MpoValue);
                return raw is int && (int)raw == 5 && k.GetValueKind(MpoValue) == RegistryValueKind.DWord;
            }
        }

        private static bool HasMpoBackup()
        {
            using (RegistryKey s = Registry.CurrentUser.OpenSubKey(StatePath))
                return s != null && s.GetValue("MpoBackupKind") is int;
        }

        // Returns true only if this invocation made a change. Save the original
        // value before altering it, and do not claim changes made by others.
        private static bool EnsureMpoDisabled()
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(MpoPath))
            {
                object original = k.GetValue(MpoValue);
                if (original != null && (!(original is int) || k.GetValueKind(MpoValue) != RegistryValueKind.DWord))
                    throw new InvalidOperationException("OverlayTestMode has a non-DWORD value. It was left unchanged.");
                if (original is int && (int)original == 5) return false;

                using (RegistryKey s = Registry.CurrentUser.CreateSubKey(StatePath))
                {
                    if (original != null) s.SetValue("MpoBackupValue", (int)original, RegistryValueKind.DWord);
                    else s.DeleteValue("MpoBackupValue", false);
                    s.SetValue("MpoBackupKind", original == null ? 0 : 1, RegistryValueKind.DWord);
                    try { k.SetValue(MpoValue, 5, RegistryValueKind.DWord); }
                    catch
                    {
                        s.DeleteValue("MpoBackupKind", false);
                        s.DeleteValue("MpoBackupValue", false);
                        throw;
                    }
                }
                return true;
            }
        }

        // Restore the saved target; preserve unrelated external edits.
        private static bool RestoreMpo()
        {
            using (RegistryKey s = Registry.CurrentUser.OpenSubKey(StatePath, true))
            {
                if (s == null || !(s.GetValue("MpoBackupKind") is int))
                    throw new InvalidOperationException("The feature did not record an original MPO value. Nothing was changed.");
                int kind = (int)s.GetValue("MpoBackupKind");
                object previous = s.GetValue("MpoBackupValue");
                if (kind != 0 && (kind != 1 || !(previous is int)))
                    throw new InvalidOperationException("The MPO backup is invalid. No graphics registry setting was changed.");
                bool changed = false;
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(MpoPath))
                {
                    object current = k.GetValue(MpoValue);
                    if (current is int && (int)current == 5 && k.GetValueKind(MpoValue) == RegistryValueKind.DWord)
                    {
                        if (kind == 0) k.DeleteValue(MpoValue, false);
                        else k.SetValue(MpoValue, (int)previous, RegistryValueKind.DWord);
                        changed = true;
                    }
                }
                s.DeleteValue("MpoBackupKind", false);
                s.DeleteValue("MpoBackupValue", false);
                return changed;
            }
        }

        private static void CheckStandalone()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunPath))
                if (key != null && key.GetValue(StandaloneRunName) != null)
                    throw new InvalidOperationException("Disable the earlier standalone display-fix helper (Setup.cmd, option 3) before enabling this integrated version.");
            string oldPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LegionGoEGPUDisplayFix", "eGPUDisplayFix.exe");
            foreach (Process process in Process.GetProcessesByName("eGPUDisplayFix"))
            {
                using (process)
                {
                    string path;
                    try { path = process.MainModule.FileName; }
                    catch (Exception) { continue; }
                    if (string.Equals(path, oldPath, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The standalone helper is still running. Stop it with Setup.cmd, option 3.");
                }
            }
        }

        internal static bool Enable()
        {
            CheckStandalone();
            string existingXml;
            bool existingTask = TaskExists(out existingXml);
            if (existingTask && (!File.Exists(HelperPath) ||
                existingXml.IndexOf("--always", StringComparison.OrdinalIgnoreCase) >= 0))
                throw new InvalidOperationException("Disable the previous helper task before enabling automatic mode. If security software quarantined the helper, review the detection before enabling it again.");
            bool mpoChanged = false;
            try
            {
                // Stop only this integrated helper before replacing it.
                if (existingTask) EndTask();
                StopHelper();
                ExtractHelper();
                mpoChanged = EnsureMpoDisabled();
                RegisterTask();
                RunChecked("/Run /TN " + Quote(TaskName));
                return mpoChanged;
            }
            catch
            {
                // Roll back a new startup task on an unsuccessful installation.
                // Do not delete an existing task during a failed reconfiguration.
                if (!existingTask)
                {
                    try { EndTask(); DeleteTask(); StopHelper(); } catch { }
                }
                if (mpoChanged) { try { RestoreMpo(); } catch { } }
                throw;
            }
        }

        internal static bool Disable()
        {
            string xml;
            bool hadTask = TaskExists(out xml);
            bool hadHelper = hadTask || File.Exists(HelperPath);
            // The Disable confirmation explicitly authorizes removing an existing
            // MPO-disable override when no original value was saved. Record its
            // default restore target first, so a failed cleanup remains retryable.
            if (hadHelper && !HasMpoBackup() && IsMpoDisabled())
            {
                using (RegistryKey s = Registry.CurrentUser.CreateSubKey(StatePath))
                {
                    s.DeleteValue("MpoBackupValue", false);
                    s.SetValue("MpoBackupKind", 0, RegistryValueKind.DWord);
                }
            }
            if (hadTask)
            {
                EndTask();
                DeleteTask();
            }
            StopHelper();
            if (File.Exists(HelperPath)) File.Delete(HelperPath);
            return HasMpoBackup() && RestoreMpo();
        }

        private static void ExtractHelper()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(HelperPath));
            string temp = HelperPath + ".new";
            try
            {
                using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
                {
                    if (source == null) throw new InvalidOperationException("The embedded display-fix helper is missing. Rebuild the installer.");
                    using (FileStream target = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                        source.CopyTo(target);
                }
                if (File.Exists(HelperPath)) File.Replace(temp, HelperPath, null);
                else File.Move(temp, HelperPath);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        private static void StopHelper()
        {
            foreach (Process process in Process.GetProcessesByName("eGPUDisplayFix"))
            {
                using (process)
                {
                    string path;
                    try { path = process.MainModule.FileName; }
                    catch (Exception) { continue; }
                    if (!string.Equals(path, HelperPath, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!process.HasExited)
                    {
                        process.Kill();
                        if (!process.WaitForExit(5000))
                            throw new InvalidOperationException("The display-fix helper did not stop.");
                    }
                }
            }
        }

        private static bool TaskExists(out string xml)
        {
            string error;
            int code = RunScheduler("/Query /TN " + Quote(TaskName) + " /XML", out xml, out error);
            return code == 0;
        }
        private static void EndTask()
        {
            string output, error;
            RunScheduler("/End /TN " + Quote(TaskName), out output, out error);
        }
        private static void DeleteTask()
        {
            string xml;
            if (TaskExists(out xml)) RunChecked("/Delete /TN " + Quote(TaskName) + " /F");
        }

        private static string Quote(string s) { return "\"" + s + "\""; }
        private static string Xml(string s) { return SecurityElement.Escape(s); }

        private static void RegisterTask()
        {
            const string mode = "--auto";
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Description>Optional Legion Go AMD eGPU internal-display workaround.</Description></RegistrationInfo>" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Xml(Sid) + "</UserId></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"User\"><UserId>" + Xml(Sid) + "</UserId>" +
                "<LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<StartWhenAvailable>true</StartWhenAvailable><AllowStartOnDemand>true</AllowStartOnDemand>" +
                "<Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>" +
                "<Actions Context=\"User\"><Exec><Command>" + Xml(HelperPath) + "</Command><Arguments>" + mode +
                "</Arguments></Exec></Actions></Task>";
            // Staging is inside the administrator-controlled installation folder.
            string temp = Path.Combine(Path.GetDirectoryName(HelperPath), "task-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(temp, xml, Encoding.Unicode);
                RunChecked("/Create /TN " + Quote(TaskName) + " /XML " + Quote(temp) + " /F");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static void RunChecked(string arguments)
        {
            string output, error;
            int code = RunScheduler(arguments, out output, out error);
            if (code != 0)
                throw new InvalidOperationException("Task Scheduler: " + (error + " " + output).Trim());
        }

        private static int RunScheduler(string arguments, out string output, out string error)
        {
            string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
            var psi = new ProcessStartInfo(executable, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (Process p = Process.Start(psi))
            {
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(20000))
                {
                    try { p.Kill(); } catch { }
                    throw new InvalidOperationException("Task Scheduler did not respond within 20 seconds.");
                }
                output = stdout.GetAwaiter().GetResult();
                error = stderr.GetAwaiter().GetResult();
                return p.ExitCode;
            }
        }
    }
}
