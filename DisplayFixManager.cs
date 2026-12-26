using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Management;
using System.Text.RegularExpressions;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Security;
using System.Security.AccessControl;
using System.Xml;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using PowerLineStatus = System.Windows.Forms.PowerLineStatus;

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

    // USB4 external Windows boot workaround from the supplied eGPU.io registry guide.
    // Only the six named, existing Windows driver Start values are eligible.
    internal static class Usb4BootFixManager
    {
        private const string BackupPath = @"SOFTWARE\LegionGoAMDDriverToolkit\Usb4BootFix";
        private const string BackupValue = "OriginalStartValues";
        private const string ProtectionPath = @"Software\LegionGoAMDDriverToolkit\Usb4BootProtection";
        // Observe Windows Update's restart-required events without polling.
        internal const string UpdateRestartEventQuery =
            "*[System[(Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] or Provider[@Name='WindowsUpdateClient']) and (EventID=21 or EventID=22)]]";

        internal static bool IsUpdateRestartEvent(string provider, int id)
        {
            return (id == 21 || id == 22) &&
                (string.Equals(provider, "Microsoft-Windows-WindowsUpdateClient", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(provider, "WindowsUpdateClient", StringComparison.OrdinalIgnoreCase));
        }

        // WM_QUERYENDSESSION: ordinary shutdown/restart only, not logoff,
        // maintenance-driven application closure or critical/forced shutdown.
        internal static bool ShouldCheckShutdown(bool enabled, uint flags)
        {
            return enabled && (flags & (0x00000001u | 0x40000000u | 0x80000000u)) == 0;
        }
        internal static readonly string[] Drivers = {
            "UASPStor", "Usb4DeviceRouter", "Usb4HostRouter", "USBHUB3", "USBXHCI", "WpdUpFltr"
        };

        internal sealed class State
        {
            internal bool Configured;
            internal bool HasBackup;
            internal int BootCount;
            internal string ControlSet;
            internal bool CanRepair;
            internal string[] NonBootDrivers;
        }

        internal static bool ReadProtectionEnabled()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ProtectionPath))
            {
                object raw = k == null ? null : k.GetValue("Enabled");
                return raw is int && (int)raw == 1;
            }
        }

        internal static void SaveProtectionEnabled(bool enabled)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ProtectionPath))
                k.SetValue("Enabled", enabled ? 1 : 0, RegistryValueKind.DWord);
        }

        // A read-only watcher never changes boot values or guesses a backup.
        internal static bool CanWatch(State state)
        {
            return state != null && (state.Configured || state.HasBackup);
        }

        internal static string ProtectionIssue(State state, string error)
        {
            if (state == null) return "USB4 configuration cannot be verified: " + (error ?? "Unknown state.");
            if (state.Configured) return null;
            return "USB4 boot patch is not intact (" + state.BootCount + "/" + Drivers.Length +
                " drivers set to Boot). Changed: " + string.Join(", ", state.NonBootDrivers ?? new string[0]) +
                ". " + (state.CanRepair ? "Review and repair before restart." :
                state.HasBackup ? "Repair blocked; review the driver configuration and recovery guide." :
                "No saved backup; review Enable USB4 boot fix and save a backup before applying.");
        }

        internal static bool ShouldNotify(string previous, string current)
        {
            return !string.IsNullOrEmpty(current) && !string.Equals(previous, current, StringComparison.Ordinal);
        }

        private sealed class Snapshot
        {
            internal string ControlSet;
            internal int[] Starts;
        }

        private static string CurrentControlSet()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\Select"))
            {
                object active = k == null ? null : k.GetValue("Current");
                object next = k == null ? null : k.GetValue("Default");
                if (!(active is int) || !(next is int) || (int)active < 1 ||
                    (int)active > 999 || (int)active != (int)next)
                    throw new InvalidOperationException("The active and default Windows control sets do not match. No boot changes are allowed.");
                return "ControlSet" + ((int)active).ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        private static string DriverPath(string set, int index)
        {
            return @"SYSTEM\" + set + @"\Services\" + Drivers[index];
        }

        private static int ReadStart(RegistryKey k, string name)
        {
            if (k == null) throw new InvalidOperationException(name + " is not installed. No boot settings were changed.");
            object raw = k.GetValue("Start");
            object type = k.GetValue("Type");
            if (!(raw is int) || k.GetValueKind("Start") != RegistryValueKind.DWord ||
                !(type is int) || k.GetValueKind("Type") != RegistryValueKind.DWord ||
                ((int)type != 1 && (int)type != 2) ||
                (int)raw < 0 || (int)raw > 4)
                throw new InvalidOperationException(name + " has an unexpected driver configuration. No new boot changes are allowed.");
            return (int)raw;
        }

        private static int ReadDriver(string set, int index)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(DriverPath(set, index)))
                return ReadStart(k, Drivers[index]);
        }

        private static void WriteDriver(string set, int index, int expected, int target)
        {
            // Do not create a service, change its driver binary, or overwrite a concurrent edit.
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(DriverPath(set, index), true))
            {
                if (ReadStart(k, Drivers[index]) != expected)
                    throw new InvalidOperationException(Drivers[index] + " changed during the operation.");
                k.SetValue("Start", target, RegistryValueKind.DWord);
                k.Flush();
                if (ReadStart(k, Drivers[index]) != target)
                    throw new InvalidOperationException(Drivers[index] + " failed verification.");
            }
        }

        private static Snapshot Capture(string set)
        {
            var values = new int[Drivers.Length];
            for (int i = 0; i < values.Length; i++) values[i] = ReadDriver(set, i);
            return new Snapshot { ControlSet = set, Starts = values };
        }

        private static string Encode(Snapshot snapshot)
        {
            return snapshot.ControlSet + ":" + string.Join(",", snapshot.Starts);
        }

        private static Snapshot ReadBackup()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(BackupPath))
            {
                object raw = k == null ? null : k.GetValue(BackupValue);
                if (raw == null) return null;
                string encoded = raw as string;
                string[] parts = encoded == null ? new string[0] : encoded.Split(':');
                if (parts.Length != 2 || parts[0].Length != 13 ||
                    !parts[0].StartsWith("ControlSet", StringComparison.Ordinal))
                    throw new InvalidOperationException("The USB4 boot backup is invalid. No settings were changed.");
                int number;
                if (!int.TryParse(parts[0].Substring(10), out number) || number < 1 || number > 999 ||
                    parts[0] != "ControlSet" + number.ToString("D3", System.Globalization.CultureInfo.InvariantCulture))
                    throw new InvalidOperationException("The USB4 boot backup has an invalid control set.");
                string[] fields = parts[1].Split(',');
                if (fields.Length != Drivers.Length) throw new InvalidOperationException("The USB4 boot backup is incomplete.");
                int[] values = new int[Drivers.Length];
                for (int i = 0; i < values.Length; i++)
                    if (!int.TryParse(fields[i], out values[i]) || values[i] < 0 || values[i] > 3)
                        throw new InvalidOperationException("The USB4 boot backup contains an invalid startup value.");
                return new Snapshot { ControlSet = parts[0], Starts = values };
            }
        }

        internal static State ReadState()
        {
            string set = CurrentControlSet();
            Snapshot saved = ReadBackup();
            if (saved != null && saved.ControlSet != set)
                throw new InvalidOperationException("The saved USB4 backup refers to a different control set. Use the saved recovery file with expert help.");
            Snapshot live = Capture(set);
            var nonBoot = new List<string>();
            bool disabled = false;
            for (int i = 0; i < live.Starts.Length; i++)
            {
                if (live.Starts[i] == 4) disabled = true;
                if (live.Starts[i] != 0) nonBoot.Add(Drivers[i]);
            }
            if (disabled && saved == null)
                throw new InvalidOperationException("A USB driver is explicitly disabled. No changes are allowed.");
            return new State { Configured = nonBoot.Count == 0, HasBackup = saved != null,
                BootCount = Drivers.Length - nonBoot.Count, ControlSet = set, NonBootDrivers = nonBoot.ToArray(),
                CanRepair = saved != null && nonBoot.Count > 0 && !disabled };
        }

        private static void SaveBackup(Snapshot snapshot, string recoveryFile)
        {
            // An independently accessible recovery copy is required before changing boot settings.
            // Never overwrite an existing backup file.
            var reg = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
            reg.Append("; USB4 boot fix - original Start values for this Windows installation only.\r\n");
            reg.Append("; Do not restore while relying on USB4 to boot. Use the original installation/hive.\r\n\r\n");
            for (int i = 0; i < Drivers.Length; i++)
                reg.Append("[HKEY_LOCAL_MACHINE\\").Append(DriverPath(snapshot.ControlSet, i)).Append("]\r\n")
                    .Append("\"Start\"=dword:").Append(snapshot.Starts[i].ToString("x8")).Append("\r\n\r\n");
            using (var stream = new FileStream(recoveryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] preamble = Encoding.Unicode.GetPreamble();
                byte[] data = Encoding.Unicode.GetBytes(reg.ToString());
                stream.Write(preamble, 0, preamble.Length);
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(BackupPath))
            {
                if (k.GetValue(BackupValue) != null)
                    throw new InvalidOperationException("A USB4 backup already exists. Restore it first.");
                k.SetValue(BackupValue, Encode(snapshot), RegistryValueKind.String);
                k.Flush();
            }
        }

        // Testable transaction: all values are read before any write. If a change fails,
        // restore only values this operation attempted to change, preserving other edits.
        internal static bool ApplyChanges(int[] expected, int[] desired, Func<int, int> read, Action<int, int, int> write)
        {
            if (expected.Length != Drivers.Length || desired.Length != Drivers.Length)
                throw new ArgumentException("USB4 driver value count mismatch.");
            for (int i = 0; i < Drivers.Length; i++)
                if (read(i) != expected[i])
                    throw new InvalidOperationException(Drivers[i] + " changed since inspection. No values were written.");
            var changed = new System.Collections.Generic.List<int>();
            try
            {
                for (int i = 0; i < Drivers.Length; i++)
                {
                    if (expected[i] == desired[i]) continue;
                    changed.Add(i);
                    write(i, expected[i], desired[i]);
                    if (read(i) != desired[i]) throw new InvalidOperationException("USB4 boot setting verification failed.");
                }
                for (int i = 0; i < Drivers.Length; i++)
                    if (read(i) != desired[i]) throw new InvalidOperationException("USB4 boot settings changed during final verification.");
                return changed.Count > 0;
            }
            catch (Exception ex)
            {
                bool rollbackFailed = false;
                for (int j = changed.Count - 1; j >= 0; j--)
                {
                    int i = changed[j];
                    try
                    {
                        int actual = read(i);
                        if (actual == desired[i]) write(i, desired[i], expected[i]);
                        if (read(i) != expected[i]) rollbackFailed = true;
                    }
                    catch { rollbackFailed = true; }
                }
                throw new InvalidOperationException(rollbackFailed
                    ? "The USB4 operation failed and rollback was incomplete. Keep the saved backup and recovery file; do not restart until the settings are reviewed. " + ex.Message
                    : "The USB4 operation failed; attempted writes were rolled back. The saved backup is retained. " + ex.Message, ex);
            }
        }

        internal static bool Enable(string recoveryFile)
        {
            string set = CurrentControlSet();
            if (ReadBackup() != null) throw new InvalidOperationException("Restore the existing USB4 backup first.");
            Snapshot before = Capture(set);
            bool already = true;
            foreach (int value in before.Starts)
            {
                if (value == 4) throw new InvalidOperationException("A driver was explicitly disabled. Nothing was changed.");
                if (value != 0) already = false;
            }
            if (already) return false;
            SaveBackup(before, recoveryFile);
            if (CurrentControlSet() != set) throw new InvalidOperationException("The control set changed. The backup was retained; no drivers were changed.");
            return ApplyChanges(before.Starts, new int[Drivers.Length], i => ReadDriver(set, i),
                (i, old, target) => WriteDriver(set, i, old, target));
        }

        // A repair is explicit, never a timer action. A valid original backup
        // for the active/default control set is required; leave it unchanged.
        internal static int[] RepairTargets(int[] live, int[] saved, bool sameControlSet)
        {
            if (!sameControlSet || saved == null || saved.Length != Drivers.Length ||
                live == null || live.Length != Drivers.Length || saved.Any(v => v < 0 || v > 3))
                throw new InvalidOperationException("No valid original backup for this control set. No repair was attempted.");
            if (live.Any(v => v < 0 || v > 3))
                throw new InvalidOperationException("A USB driver is disabled or unexpected. No repair was attempted.");
            return new int[Drivers.Length];
        }

        internal static bool Repair()
        {
            string set = CurrentControlSet();
            Snapshot saved = ReadBackup();
            Snapshot live = Capture(set);
            int[] targets = RepairTargets(live.Starts, saved == null ? null : saved.Starts,
                saved != null && saved.ControlSet == set);
            if (CurrentControlSet() != set)
                throw new InvalidOperationException("The control set changed. No repair was attempted.");
            Snapshot stillSaved = ReadBackup();
            if (stillSaved == null || !string.Equals(Encode(stillSaved), Encode(saved), StringComparison.Ordinal))
                throw new InvalidOperationException("The original backup changed. No repair was attempted.");
            return ApplyChanges(live.Starts, targets, i => ReadDriver(set, i),
                (i, old, target) => WriteDriver(set, i, old, target));
        }

        // If a nonzero Start was changed by another program, leave it alone.
        internal static int[] RestoreTargets(int[] live, int[] saved, out int preserved)
        {
            if (live.Length != Drivers.Length || saved.Length != Drivers.Length)
                throw new ArgumentException("USB4 driver value count mismatch.");
            int[] targets = (int[])live.Clone();
            preserved = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                if (saved[i] == 0)
                {
                    if (live[i] != 0) preserved++;
                    continue; // already boot-start when backed up
                }
                if (live[i] == 0) targets[i] = saved[i];
                else if (live[i] != saved[i]) preserved++;
            }
            return targets;
        }

        internal static bool Restore(out int preserved)
        {
            string set = CurrentControlSet();
            Snapshot saved = ReadBackup();
            if (saved == null || saved.ControlSet != set)
                throw new InvalidOperationException("No valid backup for the current Windows control set. No defaults will be guessed.");
            Snapshot live = Capture(set);
            int[] targets = RestoreTargets(live.Starts, saved.Starts, out preserved);
            if (CurrentControlSet() != set) throw new InvalidOperationException("The control set changed. The backup was retained; no drivers were changed.");
            bool changed = ApplyChanges(live.Starts, targets, i => ReadDriver(set, i),
                (i, old, target) => WriteDriver(set, i, old, target));
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(BackupPath, true))
            {
                if (k == null || !string.Equals(k.GetValue(BackupValue) as string, Encode(saved), StringComparison.Ordinal))
                    throw new InvalidOperationException("The saved USB4 backup changed unexpectedly. Review the current settings before restarting.");
                k.DeleteValue(BackupValue);
                k.Flush();
            }
            return changed;
        }
    }

    // Independently implemented community NVIDIA Code 43 workaround.
    // Reference: https://egpu.io/nvidia-error43-fixer
    // Changes one undocumented driver DWORD only, on an explicitly selected
    // present NVIDIA display adapter. Does not install or redistribute a script.
    internal static class NvidiaCode43Manager
    {
        internal const string ValueName = "RM1774520";
        internal const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
        private const string ClassRoot = @"SYSTEM\CurrentControlSet\Control\Class\";
        private const string EnumRoot = @"SYSTEM\CurrentControlSet\Enum\";
        private const string BackupRoot = @"SOFTWARE\LegionGoAMDDriverToolkit\NvidiaCode43\";

        internal sealed class Adapter
        {
            internal string Id, Name, DriverKey, Version, Inf;
            internal int Error;
            public override string ToString()
            {
                return Name + " (Code " + Error + ")";
            }
        }

        internal sealed class State
        {
            internal int? Value, Original;
            internal bool HasBackup, BackupMatches;
        }

        internal static bool IsNvidiaDisplay(string id, string classGuid)
        {
            return string.Equals(classGuid, DisplayClass, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(id) &&
                Regex.IsMatch(id, @"^PCI\\VEN_10DE&DEV_[0-9A-F]{4}(?:&[A-Z0-9_]+)*\\[A-Z0-9&_]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static bool IsDisplayDriverKey(string key)
        {
            return key != null && Regex.IsMatch(key, "^" + Regex.Escape(DisplayClass) + @"\\[0-9]{4}$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static List<Adapter> Detect()
        {
            var result = new List<Adapter>();
            using (var search = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, ClassGuid, Present, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ClassGuid = '" + DisplayClass + "'"))
            using (var rows = search.Get())
            {
                foreach (ManagementObject row in rows)
                using (row)
                {
                    string id = row["PNPDeviceID"] as string;
                    if (!(row["Present"] is bool) || !(bool)row["Present"] ||
                        !IsNvidiaDisplay(id, row["ClassGuid"] as string) || row["ConfigManagerErrorCode"] == null) continue;
                    using (RegistryKey device = Registry.LocalMachine.OpenSubKey(EnumRoot + id))
                    {
                        if (device == null || !Same(device.GetValue("Service") as string, "nvlddmkm")) continue;
                        string driver = device.GetValue("Driver") as string;
                        if (!IsDisplayDriverKey(driver)) continue;
                        using (RegistryKey key = Registry.LocalMachine.OpenSubKey(ClassRoot + driver))
                        {
                            if (key == null) continue;
                            string version = key.GetValue("DriverVersion") as string;
                            string inf = key.GetValue("InfPath") as string;
                            if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(inf)) continue;
                            result.Add(new Adapter { Id = id, Name = row["Name"] as string ?? id,
                                Error = Convert.ToInt32(row["ConfigManagerErrorCode"]), DriverKey = driver,
                                Version = version, Inf = inf });
                        }
                    }
                }
            }
            return result;
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        internal static bool SameInstallation(Adapter a, Adapter b)
        {
            return a != null && b != null && Same(a.Id, b.Id) && Same(a.DriverKey, b.DriverKey) &&
                Same(a.Version, b.Version) && Same(a.Inf, b.Inf);
        }

        static Adapter Recheck(Adapter selected)
        {
            if (selected == null || !IsDisplayDriverKey(selected.DriverKey) || !IsNvidiaDisplay(selected.Id, DisplayClass))
                throw new InvalidOperationException("Invalid display adapter selection.");
            foreach (Adapter current in Detect())
                if (SameInstallation(selected, current)) return current;
            throw new InvalidOperationException("Adapter disconnected or its driver changed. Scan again.");
        }

        static string BackupPath(Adapter a)
        {
            if (!IsDisplayDriverKey(a.DriverKey)) throw new InvalidOperationException("Invalid display driver key.");
            return BackupRoot + a.DriverKey.Substring(a.DriverKey.Length - 4);
        }

        static RegistryKey OpenDriver(Adapter a, bool writable)
        {
            if (!IsDisplayDriverKey(a.DriverKey) || !IsNvidiaDisplay(a.Id, DisplayClass))
                throw new InvalidOperationException("Invalid display adapter selection.");
            using (RegistryKey dev = Registry.LocalMachine.OpenSubKey(EnumRoot + a.Id))
            {
                if (dev == null || !Same(dev.GetValue("Service") as string, "nvlddmkm") ||
                    !Same(dev.GetValue("Driver") as string, a.DriverKey))
                    throw new InvalidOperationException("Adapter driver mapping changed. Scan again.");
            }
            RegistryKey key = Registry.LocalMachine.OpenSubKey(ClassRoot + a.DriverKey, writable);
            if (key == null) throw new InvalidOperationException("Driver key is missing.");
            if (!Same(key.GetValue("DriverVersion") as string, a.Version) || !Same(key.GetValue("InfPath") as string, a.Inf))
            {
                key.Dispose();
                throw new InvalidOperationException("Driver changed. Scan again.");
            }
            return key;
        }

        static int? ReadValue(RegistryKey key)
        {
            object value = key.GetValue(ValueName);
            if (value == null) return null;
            if (!(value is int) || key.GetValueKind(ValueName) != RegistryValueKind.DWord)
                throw new InvalidOperationException(ValueName + " is not a DWORD; it was left unchanged.");
            return (int)value;
        }

        static State ReadState(Adapter a, RegistryKey driver)
        {
            var state = new State { Value = ReadValue(driver) };
            using (RegistryKey backup = Registry.LocalMachine.OpenSubKey(BackupPath(a)))
            {
                if (backup == null) return state;
                state.HasBackup = true;
                object kind = backup.GetValue("OriginalKind");
                object original = backup.GetValue("OriginalValue");
                state.BackupMatches = Same(backup.GetValue("Device") as string, a.Id) &&
                    Same(backup.GetValue("DriverVersion") as string, a.Version) &&
                    Same(backup.GetValue("InfPath") as string, a.Inf) &&
                    kind is int && ((int)kind == 0 || ((int)kind == 1 && original is int));
                if (state.BackupMatches && (int)kind == 1) state.Original = (int)original;
            }
            return state;
        }

        internal static State ReadState(Adapter selected)
        {
            Adapter a = Recheck(selected);
            using (RegistryKey key = OpenDriver(a, false)) return ReadState(a, key);
        }

        internal static bool CanApply(int error, State state)
        {
            return error == 43 && state != null && (state.Value == null || state.Value == 0) && !state.HasBackup;
        }

        internal static bool CanRestore(State state)
        {
            return state != null && state.HasBackup && state.BackupMatches;
        }

        // A later external edit must not be overwritten on restore.
        internal static int? RestoreTarget(int? current, int? original)
        {
            return current == 1 ? original : current;
        }

        static void SetValue(RegistryKey driver, int? expected, int? desired)
        {
            if (ReadValue(driver) != expected)
                throw new InvalidOperationException("Registry value changed during the operation. Scan again.");
            if (expected == desired) return;
            if (desired.HasValue) driver.SetValue(ValueName, desired.Value, RegistryValueKind.DWord);
            else driver.DeleteValue(ValueName, false);
            driver.Flush();
            if (ReadValue(driver) != desired) throw new InvalidOperationException("Registry verification failed. Backup retained.");
        }

        internal static bool Apply(Adapter selected)
        {
            Adapter a = Recheck(selected);
            using (RegistryKey driver = OpenDriver(a, true))
            {
                State state = ReadState(a, driver);
                if (!CanApply(a.Error, state))
                    throw new InvalidOperationException("Only a present NVIDIA adapter with Code 43 and no existing fix or backup is eligible.");
                // Persist original value before writing; if anything fails, keep backup
                // for explicit restore rather than guessing an original value.
                using (RegistryKey backup = Registry.LocalMachine.CreateSubKey(BackupPath(a)))
                {
                    if (backup.ValueCount != 0) throw new InvalidOperationException("An existing backup must not be overwritten.");
                    backup.SetValue("Device", a.Id, RegistryValueKind.String);
                    backup.SetValue("DriverVersion", a.Version, RegistryValueKind.String);
                    backup.SetValue("InfPath", a.Inf, RegistryValueKind.String);
                    if (state.Value.HasValue) backup.SetValue("OriginalValue", state.Value.Value, RegistryValueKind.DWord);
                    backup.SetValue("OriginalKind", state.Value.HasValue ? 1 : 0, RegistryValueKind.DWord);
                    backup.Flush();
                }
                SetValue(driver, state.Value, 1);
                return true;
            }
        }

        internal static bool Restore(Adapter selected)
        {
            Adapter a = Recheck(selected);
            using (RegistryKey driver = OpenDriver(a, true))
            {
                State state = ReadState(a, driver);
                if (!CanRestore(state)) throw new InvalidOperationException("No matching original registry backup. No changes were made.");
                int? target = RestoreTarget(state.Value, state.Original);
                SetValue(driver, state.Value, target);
                Registry.LocalMachine.DeleteSubKey(BackupPath(a), true);
                return target != state.Value;
            }
        }
    }

    // Eco is a configuration-only choice; it is never passed to firmware.
    // Interface reference: LENOVO_GAMEZONE_DATA and LENOVO_OTHER_METHOD,
    // https://github.com/hhd-dev/hwinfo/blob/master/devices/legion_go/readme.md
    // https://github.com/jonmail/Legion-go-wmi/blob/main/legion-go-wmi.c
    internal enum LegionThermalMode { Quiet = 1, Balanced = 2, Performance = 3, Custom = 255, Eco = 256 }

    internal sealed class PowerLimits : IEquatable<PowerLimits>
    {
        internal readonly int Spl, Sppt, Fppt;
        internal const uint SplId = 0x0102FF00, SpptId = 0x0101FF00, FpptId = 0x0103FF00;
        internal PowerLimits(int spl, int sppt, int fppt)
        {
            if (spl < 5 || spl > 35 || sppt < spl || sppt > 45 || fppt < sppt || fppt > 45)
                throw new InvalidOperationException("Unrecognized Lenovo custom power limits: " + spl + "/" + sppt + "/" + fppt + " W.");
            Spl = spl; Sppt = sppt; Fppt = fppt;
        }
        internal static PowerLimits Fixed(int watts)
        {
            if (watts < 5 || watts > 35) throw new ArgumentOutOfRangeException("watts");
            return new PowerLimits(watts, watts, watts);
        }
        public bool Equals(PowerLimits other)
        {
            return other != null && Spl == other.Spl && Sppt == other.Sppt && Fppt == other.Fppt;
        }
        public override bool Equals(object obj) { return Equals(obj as PowerLimits); }
        public override int GetHashCode() { return (Spl * 397 ^ Sppt) * 397 ^ Fppt; }
        public override string ToString()
        {
            return Spl == Sppt && Sppt == Fppt ? Spl + " W" : Spl + "/" + Sppt + "/" + Fppt + " W";
        }
        // Keep SPL <= SPPT <= FPPT throughout both decreasing and increasing transitions.
        internal IEnumerable<KeyValuePair<uint, int>> WritesTo(PowerLimits target)
        {
            if (Spl > target.Spl) yield return new KeyValuePair<uint, int>(SplId, target.Spl);
            if (Sppt > target.Sppt) yield return new KeyValuePair<uint, int>(SpptId, target.Sppt);
            if (Fppt > target.Fppt) yield return new KeyValuePair<uint, int>(FpptId, target.Fppt);
            if (Fppt < target.Fppt) yield return new KeyValuePair<uint, int>(FpptId, target.Fppt);
            if (Sppt < target.Sppt) yield return new KeyValuePair<uint, int>(SpptId, target.Sppt);
            if (Spl < target.Spl) yield return new KeyValuePair<uint, int>(SplId, target.Spl);
        }
    }

    internal sealed class ThermalState : IEquatable<ThermalState>
    {
        internal readonly LegionThermalMode Mode;
        internal readonly PowerLimits Limits;
        internal ThermalState(LegionThermalMode mode, PowerLimits limits = null)
        {
            if (!LegionPowerManager.IsFirmwareMode((int)mode) ||
                ((mode == LegionThermalMode.Custom) != (limits != null)))
                throw new ArgumentException("Custom firmware mode requires actual power limits.");
            Mode = mode; Limits = limits;
        }
        internal static ThermalState ForProfile(LegionThermalMode mode, int watts)
        {
            if (mode == LegionThermalMode.Eco) return new ThermalState(LegionThermalMode.Custom, PowerLimits.Fixed(12));
            if (mode == LegionThermalMode.Custom) return new ThermalState(mode, PowerLimits.Fixed(watts));
            return new ThermalState(mode);
        }
        public bool Equals(ThermalState other)
        {
            return other != null && Mode == other.Mode && object.Equals(Limits, other.Limits);
        }
        public override bool Equals(object obj) { return Equals(obj as ThermalState); }
        public override int GetHashCode() { return (int)Mode * 397 ^ (Limits == null ? 0 : Limits.GetHashCode()); }
        public override string ToString() { return Mode == LegionThermalMode.Custom ? "Custom " + Limits : Mode.ToString(); }
    }

    internal static class LegionPowerManager
    {
        internal static bool IsPreset(int mode) { return mode >= 1 && mode <= 3; }
        internal static bool IsFirmwareMode(int mode)
        {
            return IsPreset(mode) || mode == (int)LegionThermalMode.Custom;
        }
        internal static bool IsProfile(int mode, bool battery)
        {
            return IsFirmwareMode(mode) || (battery && mode == (int)LegionThermalMode.Eco);
        }
        internal static string ModeName(LegionThermalMode mode)
        {
            return mode == LegionThermalMode.Eco ? "Eco (12 W)" : mode.ToString();
        }
        // Go 1 uses a conservative ceiling for all sources; Go 2 supports 35 W
        // in Legion Space. Direct writes are verified; never raise these ceilings.
        internal static int MaxCustomWatts(string model)
        {
            return !string.IsNullOrEmpty(model) && Regex.IsMatch(model.Trim(), @"^(83N0|83N1)[A-Z0-9]*$", RegexOptions.IgnoreCase)
                ? 35 : 25;
        }
        internal static int DeviceCustomWatts()
        {
            try { return MaxCustomWatts(RequireSupportedDevice()); }
            catch { return 25; }
        }

        internal static bool IsSupportedDevice(string manufacturer, string model)
        {
            return string.Equals(manufacturer, "LENOVO", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(model) && Regex.IsMatch(model.Trim(), @"^(83E1|83N0|83N1)[A-Z0-9]*$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static string RequireSupportedDevice()
        {
            using (var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                string manufacturer = bios == null ? null : bios.GetValue("SystemManufacturer") as string;
                string model = bios == null ? null : bios.GetValue("SystemProductName") as string;
                if (!IsSupportedDevice(manufacturer, model))
                    throw new InvalidOperationException("Automatic power mode is limited to detected Legion Go 1 and Go 2 models (83E1, 83N0, 83N1).");
                return model;
            }
        }

        static T WithGameZone<T>(Func<ManagementObject, T> action)
        {
            return WithActive("LENOVO_GAMEZONE_DATA", action);
        }

        static T WithActive<T>(string className, Func<ManagementObject, T> action)
        {
            RequireSupportedDevice();
            using (var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM " + className))
            using (var rows = search.Get())
            {
                ManagementObject active = null;
                try
                {
                    foreach (ManagementObject row in rows)
                    {
                        if (!(row["Active"] is bool) || !(bool)row["Active"]) { row.Dispose(); continue; }
                        if (active != null)
                        {
                            row.Dispose();
                            throw new InvalidOperationException("Multiple active Lenovo WMI instances. No mode was changed.");
                        }
                        active = row;
                    }
                    if (active == null) throw new InvalidOperationException("Lenovo WMI interface is unavailable: " + className);
                    return action(active);
                }
                finally { if (active != null) active.Dispose(); }
            }
        }

        static LegionThermalMode ReadFrom(ManagementObject device)
        {
            using (var result = device.InvokeMethod("GetSmartFanMode", null, null))
            {
                if (result == null || result["Data"] == null)
                    throw new InvalidOperationException("Lenovo did not report a thermal mode.");
                int mode = Convert.ToInt32(result["Data"]);
                if (!IsFirmwareMode(mode))
                    throw new InvalidOperationException("Unknown Lenovo thermal mode (" + mode + "). Select a supported thermal mode in Legion Space first.");
                return (LegionThermalMode)mode;
            }
        }

        internal static LegionThermalMode ReadMode()
        {
            return WithGameZone(ReadFrom);
        }

        internal static void ChangeMode(LegionThermalMode expected, LegionThermalMode target)
        {
            if (!IsFirmwareMode((int)expected) || !IsFirmwareMode((int)target))
                throw new InvalidOperationException("Unsupported thermal mode.");
            WithGameZone(delegate(ManagementObject device)
            {
                if (ReadFrom(device) != expected)
                    throw new InvalidOperationException("Thermal mode changed externally; no write was attempted.");
                if (expected == target) return true;
                using (var args = device.GetMethodParameters("SetSmartFanMode"))
                {
                    if (args == null) throw new InvalidOperationException("Lenovo thermal mode setter is unavailable.");
                    args["Data"] = (uint)target;
                    using (var output = device.InvokeMethod("SetSmartFanMode", args, null))
                    {
                        // Different BIOS versions report different method results;
                        // authoritative verification is the actual mode readback.
                    }
                }
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    if (ReadFrom(device) == target) return true;
                    Thread.Sleep(250);
                }
                throw new InvalidOperationException("Lenovo did not confirm the requested thermal mode. Monitoring paused.");
            });
        }
        static int ReadFeature(ManagementObject device, uint id)
        {
            using (var args = device.GetMethodParameters("GetFeatureValue"))
            {
                if (args == null) throw new InvalidOperationException("Lenovo GetFeatureValue is unavailable.");
                args["IDs"] = id;
                using (var result = device.InvokeMethod("GetFeatureValue", args, null))
                {
                    if (result == null || result["value"] == null)
                        throw new InvalidOperationException("Lenovo did not return a power limit.");
                    return Convert.ToInt32(result["value"]);
                }
            }
        }

        static PowerLimits ReadLimits(ManagementObject device)
        {
            return new PowerLimits(ReadFeature(device, PowerLimits.SplId),
                ReadFeature(device, PowerLimits.SpptId), ReadFeature(device, PowerLimits.FpptId));
        }

        internal static ThermalState ReadState()
        {
            LegionThermalMode mode = ReadMode();
            if (mode != LegionThermalMode.Custom) return new ThermalState(mode);
            PowerLimits limits = WithActive("LENOVO_OTHER_METHOD", ReadLimits);
            if (ReadMode() != mode)
                throw new InvalidOperationException("Thermal mode changed while reading custom power limits.");
            return new ThermalState(mode, limits);
        }

        static void SetFeature(ManagementObject device, uint id, int value)
        {
            using (var args = device.GetMethodParameters("SetFeatureValue"))
            {
                if (args == null) throw new InvalidOperationException("Lenovo SetFeatureValue is unavailable.");
                args["IDs"] = id;
                args["value"] = (uint)value;
                using (var result = device.InvokeMethod("SetFeatureValue", args, null)) { }
            }
        }

        internal static void ChangeState(ThermalState expected, ThermalState target)
        {
            string model = RequireSupportedDevice();
            if (!ReadState().Equals(expected))
                throw new InvalidOperationException("Thermal mode or power limits changed externally; no write attempted.");
            if (expected.Equals(target)) return;
            if (target.Mode != LegionThermalMode.Custom)
            {
                ChangeMode(expected.Mode, target.Mode);
                return;
            }
            if (target.Limits.Spl > MaxCustomWatts(model))
                throw new InvalidOperationException("Custom SPL exceeds the supported model limit. Select a lower TDP.");
            // Check that the independent feature interface exposes both methods
            // before switching to Custom, whose initial limits may be high.
            WithActive("LENOVO_OTHER_METHOD", delegate(ManagementObject device)
            {
                using (var get = device.GetMethodParameters("GetFeatureValue"))
                using (var set = device.GetMethodParameters("SetFeatureValue"))
                {
                    if (get == null || set == null)
                        throw new InvalidOperationException("Custom power-limit WMI methods are unavailable.");
                }
                return true;
            });
            bool attempted = false;
            try
            {
                if (expected.Mode != LegionThermalMode.Custom)
                {
                    attempted = true;
                    ChangeMode(expected.Mode, LegionThermalMode.Custom);
                    Thread.Sleep(800); // allow the firmware's default profile to settle
                }
                ThermalState current = ReadState();
                if (current.Mode != LegionThermalMode.Custom ||
                    (expected.Mode == LegionThermalMode.Custom && !current.Equals(expected)))
                    throw new InvalidOperationException("Custom mode or limits changed externally.");
                WithActive("LENOVO_OTHER_METHOD", delegate(ManagementObject device)
                {
                    if (ReadMode() != LegionThermalMode.Custom || !ReadLimits(device).Equals(current.Limits))
                        throw new InvalidOperationException("Custom limits changed before writing.");
                    foreach (var write in current.Limits.WritesTo(target.Limits))
                    {
                        if (ReadMode() != LegionThermalMode.Custom)
                            throw new InvalidOperationException("Custom mode changed externally while applying limits.");
                        attempted = true;
                        SetFeature(device, write.Key, write.Value);
                        Thread.Sleep(150);
                    }
                    return true;
                });
                // Require two consecutive exact readbacks, spaced apart.
                // Never keep writing a limit that firmware refuses.
                int confirmed = 0;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    Thread.Sleep(400);
                    ThermalState observed = ReadState();
                    if (observed.Mode != LegionThermalMode.Custom)
                        throw new InvalidOperationException("Custom mode changed externally.");
                    confirmed = observed.Equals(target) ? confirmed + 1 : 0;
                    if (confirmed >= 2) return;
                }
                throw new InvalidOperationException("Lenovo did not retain the requested SPL/SPPT/FPPT (" + target.Limits + ").");
            }
            catch (Exception ex)
            {
                string fallback = "";
                if (attempted)
                {
                    try
                    {
                        if (ReadMode() == LegionThermalMode.Custom)
                        {
                            LegionThermalMode safe = expected.Mode == LegionThermalMode.Custom
                                ? LegionThermalMode.Quiet : expected.Mode;
                            ChangeMode(LegionThermalMode.Custom, safe);
                            fallback = " Returned to " + safe + ".";
                        }
                        else fallback = " External mode preserved.";
                    }
                    catch (Exception rollback)
                    {
                        fallback = " Fallback failed: " + rollback.Message + ". Select Quiet or Balanced manually.";
                    }
                }
                throw new InvalidOperationException(ex.Message + fallback, ex);
            }
        }
    }

    internal sealed class GamePowerSettings
    {
        private const string SettingsPath = @"Software\LegionGoAMDDriverToolkit\AutomaticPowerMode";
        internal LegionThermalMode Idle = LegionThermalMode.Quiet;
        internal LegionThermalMode PluggedIn = LegionThermalMode.Balanced;
        internal LegionThermalMode Gaming = LegionThermalMode.Performance;
        internal bool DetectSteam = true;
        internal bool ResumeOnLaunch;
        internal bool CustomApproved;
        internal int IdleWatts = 12, PluggedInWatts = 20, GamingWatts = 25;
        internal bool UsesCustom
        {
            get { return !LegionPowerManager.IsPreset((int)Idle) || !LegionPowerManager.IsPreset((int)PluggedIn) || !LegionPowerManager.IsPreset((int)Gaming); }
        }
        internal readonly List<string> Games = new List<string>();

        internal static string ExePath(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) ||
                    !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)) return null;
                return Path.GetFullPath(path);
            }
            catch { return null; }
        }

        internal static GamePowerSettings Load()
        {
            var s = new GamePowerSettings();
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(SettingsPath))
            {
                if (k == null) return s;
                object idle = k.GetValue("IdleMode"), gaming = k.GetValue("GamingMode"), steam = k.GetValue("DetectSteam");
                object pluggedIn = k.GetValue("PluggedInMode");
                bool modern = object.Equals(k.GetValue("PowerProfileSchema"), 2);
                if (pluggedIn is int && LegionPowerManager.IsProfile((int)pluggedIn, false)) s.PluggedIn = (LegionThermalMode)(int)pluggedIn;
                if (idle is int && LegionPowerManager.IsProfile((int)idle, true))
                    s.Idle = !modern && (int)idle == 255 ? LegionThermalMode.Eco : (LegionThermalMode)(int)idle;
                s.ResumeOnLaunch = DecodeResumeOnLaunch(k.GetValue("ResumeOnLaunch"));
                if (gaming is int && LegionPowerManager.IsProfile((int)gaming, false)) s.Gaming = (LegionThermalMode)(int)gaming;
                s.IdleWatts = DecodeWatts(k.GetValue("IdleWatts"), 12);
                s.PluggedInWatts = DecodeWatts(k.GetValue("PluggedInWatts"), 20);
                s.GamingWatts = DecodeWatts(k.GetValue("GamingWatts"), 25);
                s.CustomApproved = modern && DecodeResumeOnLaunch(k.GetValue("CustomApproved"));
                if (steam is int) s.DetectSteam = (int)steam != 0;
                foreach (string item in k.GetValue("Games") as string[] ?? new string[0])
                {
                    string path = ExePath(item);
                    if (path != null && !s.Games.Contains(path, StringComparer.OrdinalIgnoreCase)) s.Games.Add(path);
                }
            }
            return s;
        }

        internal static int DecodeWatts(object value, int fallback)
        {
            return value is int && (int)value >= 5 && (int)value <= 35 ? (int)value : fallback;
        }

        internal static bool DecodeResumeOnLaunch(object raw)
        {
            return raw is int && (int)raw == 1;
        }

        // Store separately so editing profiles never changes the monitoring preference.
        internal void SetResumeOnLaunch(bool enabled)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(SettingsPath))
                k.SetValue("ResumeOnLaunch", enabled ? 1 : 0, RegistryValueKind.DWord);
            ResumeOnLaunch = enabled;
        }

        internal void Save()
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(SettingsPath))
            {
                k.SetValue("IdleMode", (int)Idle, RegistryValueKind.DWord);
                k.SetValue("PluggedInMode", (int)PluggedIn, RegistryValueKind.DWord);
                k.SetValue("GamingMode", (int)Gaming, RegistryValueKind.DWord);
                k.SetValue("PowerProfileSchema", 2, RegistryValueKind.DWord);
                k.SetValue("IdleWatts", IdleWatts, RegistryValueKind.DWord);
                k.SetValue("PluggedInWatts", PluggedInWatts, RegistryValueKind.DWord);
                k.SetValue("GamingWatts", GamingWatts, RegistryValueKind.DWord);
                k.SetValue("CustomApproved", CustomApproved ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("DetectSteam", DetectSteam ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("Games", Games.ToArray(), RegistryValueKind.MultiString);
            }
        }
    }

    internal static class GameProcessDetector
    {
        internal static string[] ParseSteamLibraries(string text)
        {
            // Modern Steam libraryfolders.vdf lists each library's "path".
            var paths = new List<string>();
            foreach (Match m in Regex.Matches(text ?? "", @"""path""\s+""((?:[^""\\]|\\.)*)""", RegexOptions.IgnoreCase))
                paths.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            return paths.ToArray();
        }

        internal static string[] SteamGameRoots()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (string key in new[] { @"SOFTWARE\Valve\Steam", @"SOFTWARE\WOW6432Node\Valve\Steam" })
            try
            {
                using (RegistryKey k = hive.OpenSubKey(key))
                {
                    if (k == null) continue;
                    foreach (string value in new[] { "SteamPath", "InstallPath" })
                    {
                        string dir = k.GetValue(value) as string;
                        if (!string.IsNullOrWhiteSpace(dir) && Path.IsPathRooted(dir)) paths.Add(Path.GetFullPath(dir));
                    }
                }
            }
            catch { }
            var libraries = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            foreach (string steam in paths)
            {
                try
                {
                    string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                    if (!File.Exists(vdf) || new FileInfo(vdf).Length > 4 * 1024 * 1024) continue;
                    foreach (string dir in ParseSteamLibraries(File.ReadAllText(vdf)))
                        if (Path.IsPathRooted(dir)) libraries.Add(Path.GetFullPath(dir));
                }
                catch { }
            }
            return libraries.Select(d => Path.Combine(d, @"steamapps\common")).Where(Directory.Exists).ToArray();
        }

        internal static bool IsBlockedApplication(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path ?? "");
            return Regex.IsMatch(name, @"^(explorer|dwm|chrome|msedge|msedgewebview2|firefox|opera|opera_gx|brave|vivaldi|steam|steamwebhelper|epicgameslauncher|epicwebhelper|eadesktop|ealauncher|eabackgroundservice|origin|upc|uplay|ubisoftconnect|galaxyclient|galaxyclientservice|gamingapp|xbox|gamebar|gamebarftserver|discord|teams|ms-teams|obs64|obs32|vlc|mpv|wmplayer|legionspace|legiongo2-installer|legionspacedaemon|taskmgr|searchhost|startmenuexperiencehost|shellexperiencehost|runtimebroker|applicationframehost|settings|systemsettings|lockapp|rundll32|setup|installer|unins\d*|crashreportclient|crashpad_handler|unitycrashhandler64|easyanticheat.*|battleye.*)$", RegexOptions.IgnoreCase);
        }

        internal static bool IsInside(string path, string root, bool needsGameFolder)
        {
            string prefix = root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            return !needsGameFolder || path.Substring(prefix.Length).IndexOf(Path.DirectorySeparatorChar) >= 0;
        }

        internal static bool IsGame(string path, bool hasWindow, IEnumerable<string> explicitGames, IEnumerable<string> steamRoots)
        {
            return IsGame(path, hasWindow, explicitGames, steamRoots, new string[0]);
        }

        internal static bool IsGame(string path, bool hasWindow, IEnumerable<string> explicitGames, IEnumerable<string> libraryRoots, IEnumerable<string> titleDirs)
        {
            path = GamePowerSettings.ExePath(path);
            if (path == null) return false;
            if (explicitGames.Contains(path, StringComparer.OrdinalIgnoreCase)) return true;
            if (!hasWindow || IsBlockedApplication(path)) return false;
            return libraryRoots.Any(root => IsInside(path, root, true)) ||
                titleDirs.Any(root => IsInside(path, root, false));
        }

        internal static bool EligibleFullscreenProcess(string path)
        {
            path = GamePowerSettings.ExePath(path);
            if (path == null || IsBlockedApplication(path)) return false;
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return !string.IsNullOrEmpty(windows) && !IsInside(path, windows, false);
        }

        // Only use per-title install directories and dedicated game containers.
        private static void AddDirectory(HashSet<string> paths, string value)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                string dir = Path.GetFullPath(value.Trim().Trim('"')).TrimEnd('\\', '/');
                if (!Path.IsPathRooted(value.Trim().Trim('"')) || dir.Length <= 3 || !Directory.Exists(dir)) return;
                foreach (string forbidden in new[] {
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
                {
                    if (!string.IsNullOrEmpty(forbidden) &&
                        string.Equals(dir, forbidden.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return;
                }
                paths.Add(dir);
            }
            catch { }
        }

        internal static string[] GameLibraryRoots()
        {
            var paths = new HashSet<string>(SteamGameRoots(), StringComparer.OrdinalIgnoreCase);
            foreach (string folder in new[] {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                if (string.IsNullOrEmpty(folder)) continue;
                AddDirectory(paths, Path.Combine(folder, "EA Games"));
                AddDirectory(paths, Path.Combine(folder, "Origin Games"));
            }
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                    if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                        AddDirectory(paths, Path.Combine(drive.RootDirectory.FullName, "XboxGames"));
            }
            catch { }
            return paths.ToArray();
        }

        internal static string EpicInstallDirectory(string json)
        {
            try
            {
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object value;
                if (data.TryGetValue("bIsIncompleteInstall", out value) && value is bool && (bool)value) return null;
                if (data.TryGetValue("bIsApplication", out value) && value is bool && !(bool)value) return null;
                if (!data.TryGetValue("LaunchExecutable", out value) || string.IsNullOrWhiteSpace(value as string)) return null;
                return data.TryGetValue("InstallLocation", out value) ? value as string : null;
            }
            catch { return null; }
        }

        internal static string[] GameTitleDirectories()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(manifests))
                    foreach (string file in Directory.GetFiles(manifests, "*.item"))
                        try { if (new FileInfo(file).Length <= 4 * 1024 * 1024) AddDirectory(paths, EpicInstallDirectory(File.ReadAllText(file))); }
                        catch { }
            }
            catch { }
            foreach (RegistryKey hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            foreach (string prefix in new[] { @"SOFTWARE\", @"SOFTWARE\WOW6432Node\" })
            {
                foreach (string key in new[] { @"Ubisoft\Launcher\Installs", @"GOG.com\Games", @"EA Games", @"Electronic Arts\EA Games" })
                try
                {
                    using (RegistryKey parent = hive.OpenSubKey(prefix + key))
                    {
                        if (parent == null) continue;
                        foreach (string name in parent.GetSubKeyNames())
                        using (RegistryKey game = parent.OpenSubKey(name))
                        {
                            if (game == null) continue;
                            foreach (string value in new[] { "InstallDir", "Install Dir", "InstallLocation", "path" })
                                AddDirectory(paths, game.GetValue(value) as string);
                        }
                    }
                }
                catch { }
                // EA/Origin custom installs can also be represented by an uninstall
                // entry. Require the EA game installer metadata, not just publisher.
                try
                {
                    using (RegistryKey parent = hive.OpenSubKey(prefix + @"Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (parent == null) continue;
                        foreach (string name in parent.GetSubKeyNames())
                        using (RegistryKey game = parent.OpenSubKey(name))
                        {
                            if (game == null) continue;
                            string publisher = game.GetValue("Publisher") as string;
                            string dir = game.GetValue("InstallLocation") as string;
                            if (string.IsNullOrEmpty(publisher) || string.IsNullOrWhiteSpace(dir)) continue;
                            if (publisher.IndexOf("Electronic Arts", StringComparison.OrdinalIgnoreCase) < 0 &&
                                !string.Equals(publisher, "EA", StringComparison.OrdinalIgnoreCase)) continue;
                            if (File.Exists(Path.Combine(dir.Trim().Trim('"'), @"__Installer\installerdata.xml"))) AddDirectory(paths, dir);
                        }
                    }
                }
                catch { }
            }
            return paths.ToArray();
        }

        // A process can disappear or deny inspection between enumeration and
        // reading its module. MainModule may be null; this is not a monitor failure.
        internal static string TryReadProcessPath(Func<ProcessModule> readModule)
        {
            try
            {
                ProcessModule module = readModule();
                return module == null ? null : module.FileName;
            }
            catch (System.ComponentModel.Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (SecurityException) { return null; }
            catch (NullReferenceException) { return null; } // runtime process metadata race
        }

        // Scan only this interactive Windows session; never execute or inject
        // into detected processes. Paths are a heuristic, not a game database.
        internal static string FindRunningGame(GamePowerSettings settings, string[] roots, string[] titleDirs)
        {
            int session;
            using (Process self = Process.GetCurrentProcess()) session = self.SessionId;
            Process[] processes = Process.GetProcesses();
            try
            {
                foreach (Process p in processes)
                {
                    string path;
                    bool hasWindow;
                    try
                    {
                        if (p.SessionId != session) continue;
                        path = TryReadProcessPath(() => p.MainModule);
                        if (string.IsNullOrEmpty(path)) continue;
                        hasWindow = p.MainWindowHandle != IntPtr.Zero;
                    }
                    catch (System.ComponentModel.Win32Exception) { continue; }
                    catch (InvalidOperationException) { continue; }
                    catch (NotSupportedException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    catch (SecurityException) { continue; }
                    catch (NullReferenceException) { continue; } // process may exit while its window/module is inspected

                    if (IsGame(path, hasWindow, settings.Games, roots, titleDirs))
                        return Path.GetFileNameWithoutExtension(path) +
                            (settings.Games.Contains(path, StringComparer.OrdinalIgnoreCase) ? " [manual]" : " [library]");
                }
                return null;
            }
            finally { foreach (Process p in processes) p.Dispose(); }
        }
    }

    // Fullscreen and borderless detection using read-only Win32 window geometry.
    // This detects monitor coverage, not whether a process is actually a game.
    internal static class FullscreenWindowDetector
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal Rect(int left, int top, int right, int bottom)
            { Left = left; Top = top; Right = right; Bottom = bottom; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            internal int Size;
            internal Rect Monitor, Work;
            internal uint Flags;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect bounds);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        internal static bool CoversMonitor(Rect window, Rect screen, bool hasCaption)
        {
            // A maximized conventional window must not count, even with auto-hide taskbar.
            if (hasCaption || screen.Right <= screen.Left || screen.Bottom <= screen.Top ||
                window.Right <= window.Left || window.Bottom <= window.Top) return false;
            const int tolerance = 8;
            return Math.Abs((long)window.Left - screen.Left) <= tolerance &&
                Math.Abs((long)window.Top - screen.Top) <= tolerance &&
                Math.Abs((long)window.Right - screen.Right) <= tolerance &&
                Math.Abs((long)window.Bottom - screen.Bottom) <= tolerance;
        }

        internal static int ForegroundFullscreenPid()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window)) return 0;
            uint pid;
            if (GetWindowThreadProcessId(window, out pid) == 0 || pid == 0 || pid > int.MaxValue) return 0;
            Rect bounds;
            if (!GetWindowRect(window, out bounds)) return 0;
            IntPtr monitor = MonitorFromWindow(window, 2); // nearest monitor
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return 0;
            const int wsCaption = 0x00C00000;
            bool hasCaption = (GetWindowLong(window, -16) & wsCaption) == wsCaption;
            return CoversMonitor(bounds, info.Monitor, hasCaption) ? (int)pid : 0;
        }
    }

    // Latch the first eligible fullscreen process until that process exits.
    // No repeated-sample confirmation delay; keep the start time to avoid PID reuse.
    internal sealed class FullscreenGameLatch
    {
        internal int ActivePid { get; private set; }
        internal long ActiveStart { get; private set; }

        internal bool Observe(int pid, long start)
        {
            if (pid <= 0 || start <= 0)
            {
                ActivePid = 0; ActiveStart = 0; return false;
            }
            ActivePid = pid; ActiveStart = start;
            return true;
        }

        internal bool Matches(int pid, long start)
        {
            return ActivePid != 0 && pid == ActivePid && start == ActiveStart;
        }
    }

    internal sealed class AutomaticGameDetector
    {
        private readonly GamePowerSettings settings;
        private readonly FullscreenGameLatch latch = new FullscreenGameLatch();
        private string[] roots = new string[0], titles = new string[0];
        private DateTime refresh = DateTime.MinValue;
        private readonly int session;
        internal string Status { get { return settings.DetectSteam ? "Auto detection ready" : "Manual only"; } }

        internal AutomaticGameDetector(GamePowerSettings settings)
        {
            this.settings = settings;
            using (Process self = Process.GetCurrentProcess()) session = self.SessionId;
        }

        internal string FindGame()
        {
            if (settings.DetectSteam && DateTime.UtcNow >= refresh)
            {
                roots = GameProcessDetector.GameLibraryRoots();
                titles = GameProcessDetector.GameTitleDirectories();
                refresh = DateTime.UtcNow.AddMinutes(2);
            }
            string known = GameProcessDetector.FindRunningGame(settings, roots, titles);
            if (!settings.DetectSteam) return known;
            if (latch.ActivePid != 0)
            {
                try
                {
                    using (Process p = Process.GetProcessById(latch.ActivePid))
                        if (p.SessionId == session && !p.HasExited && latch.Matches(p.Id, p.StartTime.Ticks))
                            return known ?? p.ProcessName + " [fullscreen]";
                }
                catch { }
                latch.Observe(0, 0);
            }
            if (known != null) { latch.Observe(0, 0); return known; }
            try
            {
                int pid = FullscreenWindowDetector.ForegroundFullscreenPid();
                if (pid > 0)
                    using (Process p = Process.GetProcessById(pid))
                    {
                        if (p.SessionId == session && GameProcessDetector.EligibleFullscreenProcess(GameProcessDetector.TryReadProcessPath(() => p.MainModule)))
                        {
                            long start = p.StartTime.Ticks;
                            if (latch.Observe(pid, start))
                            {
                                return p.ProcessName + " [fullscreen]";
                            }
                            return null;
                        }
                    }
            }
            catch { }
            latch.Observe(0, 0);
            return null;
        }
    }

    // Opt-in sign-in task for the elevated Control Center. Never schedule an
    // executable in a user-writable download/temporary directory at high privilege.
    internal static class PowerStartupManager
    {
        internal const string Argument = "--power-monitor";
        private const string Description = "Legion Go Control Center: user-enabled Automatic Power Mode at sign-in";
        private const string TaskNamespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        private static string CurrentSid { get { return WindowsIdentity.GetCurrent().User.Value; } }
        private static string TaskName { get { return "LegionGoControlCenter-PowerMode-" + CurrentSid; } }
        private static string ProgramFiles { get { return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); } }

        internal sealed class State
        {
            internal bool Present, Enabled;
            internal string Path;
            internal int? LastResult;
        }

        internal static bool IsProgramFilesPath(string path, string programFiles)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(programFiles) ||
                    !System.IO.Path.IsPathRooted(path) || !string.Equals(System.IO.Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
                string canonical = System.IO.Path.GetFullPath(path);
                string root = System.IO.Path.GetFullPath(programFiles).TrimEnd('\\', '/');
                return GameProcessDetector.IsInside(canonical, root, true);
            }
            catch { return false; }
        }

        internal static bool TrustedOwner(string sid)
        {
            return sid == "S-1-5-18" || sid == "S-1-5-32-544" ||
                sid == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
        }

        internal static bool CanModify(FileSystemRights rights)
        {
            const FileSystemRights modify = FileSystemRights.Write | FileSystemRights.Delete |
                FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
            return (rights & modify) != 0 || ((int)rights & 0x50000000) != 0;
        }

        private static void CheckAcl(string path, bool directory, bool ancestorOnly)
        {
            FileSystemSecurity acl = directory
                ? (FileSystemSecurity)Directory.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access)
                : File.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access);
            string owner = acl.GetOwner(typeof(SecurityIdentifier)).Value;
            if (!TrustedOwner(owner)) throw new InvalidOperationException("Startup requires an administrator- or SYSTEM-owned installation: " + path);
            // Reject permissive or unfamiliar write grants instead of trying to
            // infer membership in arbitrary local/domain groups.
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (rule.AccessControlType == AccessControlType.Allow &&
                    (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0 &&
                    (ancestorOnly ? (rule.FileSystemRights & (FileSystemRights.DeleteSubdirectoriesAndFiles |
                        FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) != 0 ||
                        ((int)rule.FileSystemRights & 0x50000000) != 0 : CanModify(rule.FileSystemRights)) &&
                    !TrustedOwner(rule.IdentityReference.Value))
                    throw new InvalidOperationException("Startup is not allowed from a location writable by non-administrators: " + path);
        }

        private static void ValidateProtectedExecutable(string path)
        {
            if (!IsProgramFilesPath(path, ProgramFiles) || !File.Exists(path))
                throw new InvalidOperationException("To use Windows startup, close the app and copy the executable to a protected subfolder, for example:\n" +
                    System.IO.Path.Combine(ProgramFiles, @"Legion Go Control Center\LegionGo2-Installer.exe") +
                    "\nThen launch it from there. Downloads, Desktop and USB folders are not suitable for an elevated sign-in task.");
            path = System.IO.Path.GetFullPath(path);
            if (new DriveInfo(System.IO.Path.GetPathRoot(path)).DriveType != DriveType.Fixed)
                throw new InvalidOperationException("Startup requires a fixed local drive.");
            string root = System.IO.Path.GetFullPath(ProgramFiles).TrimEnd('\\', '/');
            bool checkPermissions = true;
            for (string part = path; !string.IsNullOrEmpty(part); part = System.IO.Path.GetDirectoryName(part))
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Startup cannot use a symbolic link or junction: " + part);
                CheckAcl(part, !string.Equals(part, path, StringComparison.OrdinalIgnoreCase), !checkPermissions);
                if (string.Equals(part.TrimEnd('\\', '/'), root, StringComparison.OrdinalIgnoreCase)) checkPermissions = false;
                if (string.Equals(part, System.IO.Path.GetPathRoot(part), StringComparison.OrdinalIgnoreCase)) break;
            }
        }

        internal static string TaskXml(string path, string sid)
        {
            string p = SecurityElement.Escape(path), user = SecurityElement.Escape(sid);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" +
                "<Task version=\"1.2\" xmlns=\"" + TaskNamespace + "\">" +
                "<RegistrationInfo><Description>" + Description + "</Description></RegistrationInfo>" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"InteractiveUser\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType>" +
                "<RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate>" +
                "<Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>" +
                "<Actions Context=\"InteractiveUser\"><Exec><Command>" + p + "</Command><Arguments>" + Argument +
                "</Arguments><WorkingDirectory>" + SecurityElement.Escape(System.IO.Path.GetDirectoryName(path)) +
                "</WorkingDirectory></Exec></Actions></Task>";
        }

        private static bool SameUser(string value, string sid)
        {
            if (string.Equals(value, sid, StringComparison.OrdinalIgnoreCase)) return true;
            try { return ((SecurityIdentifier)new NTAccount(value).Translate(typeof(SecurityIdentifier))).Value == sid; }
            catch { return false; }
        }

        // Refuse to overwrite or delete a task with unexpected actions or ownership.
        internal static string VerifiedTaskPath(string xml, string sid, string programFiles)
        {
            var doc = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                doc.Load(reader);
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", TaskNamespace);
            Func<string, string> val = delegate(string xpath) {
                XmlNode n = doc.SelectSingleNode(xpath, ns); return n == null ? "" : n.InnerText;
            };
            string path = val("/t:Task/t:Actions/t:Exec/t:Command");
            if (val("/t:Task/t:RegistrationInfo/t:Description") != Description ||
                doc.SelectNodes("/t:Task/t:Actions/*", ns).Count != 1 ||
                doc.SelectNodes("/t:Task/t:Triggers/*", ns).Count != 1 ||
                doc.SelectNodes("/t:Task/t:Principals/*", ns).Count != 1 ||
                !SameUser(val("/t:Task/t:Principals/t:Principal/t:UserId"), sid) ||
                !SameUser(val("/t:Task/t:Triggers/t:LogonTrigger/t:UserId"), sid) ||
                val("/t:Task/t:Principals/t:Principal/t:LogonType") != "InteractiveToken" ||
                val("/t:Task/t:Triggers/t:LogonTrigger/t:Enabled") == "false" ||
                val("/t:Task/t:Principals/t:Principal/t:RunLevel") != "HighestAvailable" ||
                val("/t:Task/t:Actions/t:Exec/t:Arguments") != Argument ||
                !IsProgramFilesPath(path, programFiles) ||
                !string.Equals(val("/t:Task/t:Actions/t:Exec/t:WorkingDirectory"), System.IO.Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("An unexpected startup task already exists. Review it in Windows Task Scheduler before making changes.");
            return System.IO.Path.GetFullPath(path);
        }

        // Task Scheduler's COM interface avoids a temporary task XML file,
        // external scripts and command-line quoting ambiguities.
        private static object Invoke(object target, string name, BindingFlags flags, params object[] arguments)
        {
            return target.GetType().InvokeMember(name, flags, null, target, arguments);
        }
        private static object Call(object target, string name, params object[] arguments)
        { return Invoke(target, name, BindingFlags.InvokeMethod | BindingFlags.OptionalParamBinding, arguments); }
        private static object Get(object target, string name)
        { return Invoke(target, name, BindingFlags.GetProperty); }
        private static void Release(object obj)
        { if (obj != null && Marshal.IsComObject(obj)) Marshal.FinalReleaseComObject(obj); }

        private static T InTaskFolder<T>(Func<object, T> action)
        {
            object service = null, folder = null;
            try
            {
                service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
                Call(service, "Connect", Type.Missing, Type.Missing, Type.Missing, Type.Missing);
                folder = Call(service, "GetFolder", @"\");
                return action(folder);
            }
            finally { Release(folder); Release(service); }
        }

        private static object FindTask(object folder)
        {
            try { return Call(folder, "GetTask", TaskName); }
            catch (Exception ex)
            {
                Exception cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                var com = cause as COMException;
                if (com != null && (uint)com.ErrorCode == 0x80070002) return null;
                if (cause is FileNotFoundException) return null;
                throw;
            }
        }

        private static State Read(object folder)
        {
            object task = FindTask(folder);
            if (task == null) return new State();
            try
            {
                var state = new State
                {
                    Present = true,
                    Enabled = Convert.ToBoolean(Get(task, "Enabled")),
                    Path = VerifiedTaskPath((string)Get(task, "Xml"), CurrentSid, ProgramFiles)
                };
                try { state.LastResult = Convert.ToInt32(Get(task, "LastTaskResult")); }
                catch { } // Optional diagnostic; configuration verification is authoritative.
                return state;
            }
            finally { Release(task); }
        }

        internal static State ReadState() { return InTaskFolder<State>(Read); }

        internal static bool TargetsPath(string path, State state)
        {
            return state != null && state.Present &&
                string.Equals(System.IO.Path.GetFullPath(path), state.Path, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsConfiguredFor(string path, State state)
        {
            return TargetsPath(path, state) && state.Enabled;
        }

        // Retarget only a verified existing task and only when its exact old path
        // matches what the user confirmed. Never silently migrate an elevated task.
        internal static bool CanRetarget(string path, State before, string confirmedPreviousPath)
        {
            return before == null || !before.Present || TargetsPath(path, before) ||
                (!string.IsNullOrEmpty(confirmedPreviousPath) &&
                string.Equals(before.Path, confirmedPreviousPath, StringComparison.OrdinalIgnoreCase));
        }

        internal static bool CanStartMonitoring(string path, State state)
        {
            if (!IsConfiguredFor(path, state)) return false;
            ValidateProtectedExecutable(path);
            return true;
        }

        internal static State SetEnabled(string path, bool enable, string confirmedPreviousPath = null)
        {
            if (enable) ValidateProtectedExecutable(path);
            return InTaskFolder(delegate(object folder)
            {
                State before = Read(folder);
                if (!enable)
                {
                    if (before.Present) Call(folder, "DeleteTask", TaskName, 0);
                    State after = Read(folder);
                    if (after.Present) throw new InvalidOperationException("The startup task could not be removed.");
                    return after;
                }
                if (!CanRetarget(path, before, confirmedPreviousPath))
                    throw new InvalidOperationException("The startup task points to a different executable. Confirm the previous path before changing it.");
                object task = null;
                try
                {
                    // TASK_CREATE (2), only replace our verified task if it already exists.
                    task = Call(folder, "RegisterTask", TaskName, TaskXml(path, CurrentSid),
                        (before.Present ? 6 : 2) | 16, CurrentSid, null, 3, "O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)"); // interactive token; no stored credentials or non-admin write access
                }
                finally { Release(task); }
                State result = Read(folder);
                if (!IsConfiguredFor(path, result)) throw new InvalidOperationException("The new startup task did not verify.");
                return result;
            });
        }
    }

    internal sealed class GamePowerPolicy
    {
        internal const int PollIntervalMs = 1000;
        internal const int ReturnDelaySeconds = 12;
        private readonly ThermalState idle, pluggedIn, gaming;
        private bool sawGame;
        private TimeSpan lastGame;
        internal GamePowerPolicy(LegionThermalMode idleMode, LegionThermalMode pluggedInMode, LegionThermalMode gamingMode)
            : this(new GamePowerSettings { Idle = idleMode, PluggedIn = pluggedInMode, Gaming = gamingMode }) { }

        internal GamePowerPolicy(GamePowerSettings s)
        {
            if (!LegionPowerManager.IsProfile((int)s.Idle, true) ||
                !LegionPowerManager.IsProfile((int)s.PluggedIn, false) ||
                !LegionPowerManager.IsProfile((int)s.Gaming, false))
                throw new ArgumentException("Eco is available only for battery desktop.");
            idle = ThermalState.ForProfile(s.Idle, s.IdleWatts);
            pluggedIn = ThermalState.ForProfile(s.PluggedIn, s.PluggedInWatts);
            gaming = ThermalState.ForProfile(s.Gaming, s.GamingWatts);
        }

        internal ThermalState TargetState(bool gameRunning, TimeSpan elapsed, PowerLineStatus source)
        {
            if (gameRunning) { sawGame = true; lastGame = elapsed; }
            ThermalState target = gameRunning || (sawGame && elapsed - lastGame < TimeSpan.FromSeconds(ReturnDelaySeconds)) ? gaming
                : source == PowerLineStatus.Online ? pluggedIn : idle;
            if (source == PowerLineStatus.Unknown && target.Mode == LegionThermalMode.Custom)
                return new ThermalState(LegionThermalMode.Quiet);
            return target;
        }

        internal LegionThermalMode Target(bool gameRunning, TimeSpan elapsed, PowerLineStatus source)
        {
            return TargetState(gameRunning, elapsed, source).Mode;
        }

        internal static bool KeepResumeAfterStop(bool forUpdate, bool rememberedActive, bool restored)
        {
            return forUpdate && rememberedActive && restored;
        }

        internal static bool CanRestore(ThermalState observed, ThermalState lastApplied, bool manualOverride)
        {
            return !manualOverride && observed.Equals(lastApplied);
        }
    }

    // One session owns only thermal mode transitions it can confirm. User changes
    // take priority; on clean stop restore the original mode when still ours.
    internal sealed class GamePowerSession
    {
        internal readonly ThermalState InitialState;
        internal ThermalState ExpectedState { get; private set; }
        internal ThermalState ObservedState { get; private set; }
        internal LegionThermalMode Original { get { return InitialState.Mode; } }
        internal LegionThermalMode Expected { get { return ExpectedState.Mode; } }
        internal bool Paused { get; private set; }
        internal string PauseReason { get; private set; }
        internal string PauseDiagnostic { get; private set; }
        internal string Game { get; private set; }
        internal LegionThermalMode LastObserved { get { return ObservedState.Mode; } }
        private bool manualOverride;
        private readonly GamePowerPolicy policy;
        private readonly Func<ThermalState> readState;
        private readonly Action<ThermalState, ThermalState> changeState;
        private readonly Func<string> detectGame;
        private readonly Func<TimeSpan> elapsed;
        private readonly Func<PowerLineStatus> readPowerLine;
        // An unknown reading does not undo a previously confirmed source.
        private PowerLineStatus lastKnownSource = PowerLineStatus.Unknown;
        internal string PowerSourceInfo { get; private set; }

        private readonly AutomaticGameDetector automatic;
        internal string DetectionInfo { get { return automatic == null ? "" : automatic.Status; } }

        static Func<TimeSpan> MakeClock()
        {
            Stopwatch clock = Stopwatch.StartNew();
            return delegate { return clock.Elapsed; };
        }

        static PowerLineStatus ReadPowerLine()
        {
            try { return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus; }
            catch { return PowerLineStatus.Unknown; }
        }

        internal GamePowerSession(GamePowerSettings s) : this(new GamePowerPolicy(s),
            LegionPowerManager.ReadState, LegionPowerManager.ChangeState, null, MakeClock(), ReadPowerLine)
        {
            automatic = new AutomaticGameDetector(s);
            detectGame = automatic.FindGame;
        }

        // Testable without touching hardware or the registry.
        internal GamePowerSession(LegionThermalMode idle, LegionThermalMode pluggedIn, LegionThermalMode gaming,
            Func<LegionThermalMode> read, Action<LegionThermalMode, LegionThermalMode> write,
            Func<string> detector, Func<TimeSpan> clock, Func<PowerLineStatus> powerLine)
            : this(new GamePowerPolicy(idle, pluggedIn, gaming), () => new ThermalState(read()),
                  (a, b) => write(a.Mode, b.Mode), detector, clock, powerLine) { }

        internal GamePowerSession(GamePowerPolicy powerPolicy,
            Func<ThermalState> read, Action<ThermalState, ThermalState> write,
            Func<string> detector, Func<TimeSpan> clock, Func<PowerLineStatus> powerLine)
        {
            policy = powerPolicy;
            readState = read; changeState = write; detectGame = detector; elapsed = clock; readPowerLine = powerLine;
            InitialState = ExpectedState = ObservedState = readState();
        }

        internal void Tick()
        {
            if (Paused) return;
            string stage = "Reading Windows power source";
            try
            {
                PowerLineStatus sample = readPowerLine();
                bool known = sample == PowerLineStatus.Online || sample == PowerLineStatus.Offline;
                bool sourceChanged = known && lastKnownSource != PowerLineStatus.Unknown && sample != lastKnownSource;
                if (known) lastKnownSource = sample;
                PowerSourceInfo = lastKnownSource == PowerLineStatus.Online ? "Plugged in"
                    : lastKnownSource == PowerLineStatus.Offline ? "Battery" : "Power unknown (battery preset)";
                if (!known && lastKnownSource != PowerLineStatus.Unknown) PowerSourceInfo += " (last known)";

                stage = "Reading Lenovo thermal mode";
                ObservedState = readState();
                if (!ObservedState.Equals(ExpectedState) && !sourceChanged)
                {
                    manualOverride = true;
                    Pause("External change: expected " + ExpectedState + ", observed " + ObservedState + ". Review Legion Space; monitoring paused.");
                    return;
                }
                stage = "Detecting running games";
                Game = detectGame();
                stage = "Selecting thermal preset";
                ThermalState target = policy.TargetState(Game != null, elapsed(), lastKnownSource);
                if (!ObservedState.Equals(ExpectedState))
                {
                    // A confirmed AC/DC transition can reset Custom limits.
                    // Accept the exact desired state, or an observed wattage change
                    // within the same Custom firmware mode, only on that transition.
                    if (!ObservedState.Equals(target) &&
                        !(sourceChanged && ObservedState.Mode == LegionThermalMode.Custom &&
                          ExpectedState.Mode == LegionThermalMode.Custom))
                    {
                        manualOverride = true;
                        Pause("External mode change during power-source transition. Monitoring paused.");
                        return;
                    }
                    ExpectedState = ObservedState;
                }
                if (!target.Equals(ExpectedState))
                {
                    stage = "Applying and verifying Lenovo thermal mode";
                    changeState(ExpectedState, target);
                    ExpectedState = ObservedState = target;
                }
            }
            catch (Exception ex)
            {
                PauseDiagnostic = ex.ToString();
                Pause(stage + ": " + ex.GetType().Name + " - " + ex.Message);
            }
        }

        private void Pause(string reason)
        {
            Paused = true;
            PauseReason = reason;
        }

        internal string Stop()
        {
            bool restored;
            return Stop(out restored);
        }

        internal string Stop(out bool restored)
        {
            restored = false;
            ThermalState current = readState();
            if (!GamePowerPolicy.CanRestore(current, ExpectedState, manualOverride))
                return "Stopped. External mode preserved: " + current + ".";
            if (!current.Equals(InitialState)) changeState(current, InitialState);
            restored = true;
            return "Stopped. Original mode restored: " + InitialState + ".";
        }
    }
}
