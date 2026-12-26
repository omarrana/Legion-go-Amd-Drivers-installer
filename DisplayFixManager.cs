using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Management;
using System.Text.RegularExpressions;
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

    // USB4 external Windows boot workaround from the supplied eGPU.io registry guide.
    // Only the six named, existing Windows driver Start values are eligible.
    internal static class Usb4BootFixManager
    {
        private const string BackupPath = @"SOFTWARE\LegionGoAMDDriverToolkit\Usb4BootFix";
        private const string BackupValue = "OriginalStartValues";
        internal static readonly string[] Drivers = {
            "UASPStor", "Usb4DeviceRouter", "Usb4HostRouter", "USBHUB3", "USBXHCI", "WpdUpFltr"
        };

        internal sealed class State
        {
            internal bool Configured;
            internal bool HasBackup;
            internal int BootCount;
            internal string ControlSet;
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
            int count = 0;
            foreach (int start in live.Starts)
            {
                if (start == 4 && saved == null)
                    throw new InvalidOperationException("A USB driver is explicitly disabled. No changes are allowed.");
                if (start == 0) count++;
            }
            return new State { Configured = count == Drivers.Length, HasBackup = saved != null,
                BootCount = count, ControlSet = set };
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
}
