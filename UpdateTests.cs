using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.CodeDom.Compiler;
using Microsoft.CSharp;
using System.Security.Cryptography;
using System.Linq;
using System.Security.AccessControl;
using System.Windows.Forms;

namespace LegionGo2Installer
{
    internal static class UpdateTests
    {
        static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static AmdRelease Amd(string release, params string[] stores)
        {
            var versions = new List<Version>();
            foreach (string version in stores) versions.Add(new Version(version));
            return new AmdRelease { Version = new Version(release), StoreVersions = versions };
        }

        static void TestLayout()
        {
            // Representative client areas (allowing room for caption/taskbar).
            Size[] screens = { new Size(1920, 1100), new Size(2560, 1490),
                new Size(1280, 720), new Size(800, 530), new Size(700, 420), new Size(1080, 1800) };
            Rectangle[] sections = { new Rectangle(24, 116, 233, 654),
                new Rectangle(276, 116, 1136, 654), new Rectangle(24, 786, 1388, 92) };
            Rectangle[] installCards = { new Rectangle(0, 96, 684, 194),
                new Rectangle(0, 306, 684, 218), new Rectangle(702, 96, 434, 428),
                new Rectangle(0, 540, 1136, 114) };
            foreach (Size screen in screens)
            {
                float scale = SurfaceGeometry.Scale(screen, 1440, 900);
                Rectangle canvas = SurfaceGeometry.Rect(new Rectangle(0, 0, 1440, 900), scale);
                Assert(canvas.Width <= screen.Width && canvas.Height <= screen.Height, "Dashboard must fit the current client area.");
                Assert(canvas.Width > 0 && canvas.Height > 0, "Dashboard must remain visible.");
                Rectangle page = SurfaceGeometry.Rect(new Rectangle(0, 0, 1136, 654), scale);
                AssertSeparated(sections, canvas, scale);
                AssertSeparated(installCards, page, scale);
                AssertSeparated(new[] { new Rectangle(0, 0, 540, 49), new Rectangle(588, 2, 258, 46), new Rectangle(858, 2, 278, 46), new Rectangle(0, 49, 1136, 31),
                    new Rectangle(0, 92, 1136, 300), new Rectangle(0, 406, 1136, 248) }, page, scale);
                AssertSeparated(new[] { new Rectangle(24, 10, 1088, 39), new Rectangle(24, 53, 1088, 32),
                    new Rectangle(24, 87, 1088, 32), new Rectangle(24, 123, 1088, 58),
                    new Rectangle(24, 185, 538, 54), new Rectangle(574, 185, 538, 54),
                    new Rectangle(24, 245, 1088, 43) },
                    SurfaceGeometry.Rect(new Rectangle(0, 0, 1136, 300), scale), scale);
                AssertSeparated(new[] { new Rectangle(24, 8, 752, 36), new Rectangle(794, 8, 318, 36), new Rectangle(24, 48, 1088, 35),
                    new Rectangle(24, 88, 538, 48), new Rectangle(574, 88, 538, 48),
                    new Rectangle(24, 142, 752, 40), new Rectangle(794, 142, 318, 40),
                    new Rectangle(24, 188, 1088, 52) },
                    SurfaceGeometry.Rect(new Rectangle(0, 0, 1136, 248), scale), scale);
                AssertSeparated(new[] { new Rectangle(0, 0, 540, 49), new Rectangle(588, 2, 258, 46),
                    new Rectangle(858, 2, 278, 46), new Rectangle(0, 49, 1136, 31),
                    new Rectangle(0, 92, 1136, 562) }, page, scale);
                AssertSeparated(new[] { new Rectangle(24, 12, 1088, 47), new Rectangle(24, 66, 1088, 63),
                    new Rectangle(24, 138, 1088, 34), new Rectangle(24, 180, 810, 56),
                    new Rectangle(850, 180, 262, 56), new Rectangle(24, 246, 1088, 59),
                    new Rectangle(24, 316, 1088, 49), new Rectangle(24, 378, 538, 60),
                    new Rectangle(574, 378, 538, 60), new Rectangle(24, 451, 1088, 91) },
                    SurfaceGeometry.Rect(new Rectangle(0, 0, 1136, 562), scale), scale);
                AssertSeparated(new[] { new Rectangle(0, 0, 1136, 49), new Rectangle(0, 49, 1136, 31),
                    new Rectangle(0, 92, 1136, 256), new Rectangle(0, 362, 1136, 292) }, page, scale);
                AssertSeparated(new[] { new Rectangle(24, 9, 1088, 38), new Rectangle(24, 49, 1088, 47),
                    new Rectangle(24, 98, 352, 28), new Rectangle(392, 98, 352, 28), new Rectangle(760, 98, 352, 28),
                    new Rectangle(24, 127, 352, 52), new Rectangle(392, 127, 352, 52), new Rectangle(760, 127, 352, 52),
                    new Rectangle(24, 188, 538, 54), new Rectangle(574, 188, 538, 54) },
                    SurfaceGeometry.Rect(new Rectangle(0, 0, 1136, 256), scale), scale);
                AssertSeparated(new[] { new Rectangle(24, 9, 1088, 35), new Rectangle(24, 47, 1088, 38),
                    new Rectangle(24, 87, 1088, 66), new Rectangle(24, 161, 538, 47),
                    new Rectangle(574, 161, 538, 47), new Rectangle(24, 214, 1088, 33),
                    new Rectangle(24, 251, 1088, 35) },
                    SurfaceGeometry.Rect(new Rectangle(0, 0, 1136, 292), scale), scale);
                Rectangle action = SurfaceGeometry.Rect(new Rectangle(1030, 14, 336, 64), scale);
                Assert(action.Width > 100 && action.Height > 20, "Primary button must remain accessible.");
                Console.WriteLine("Layout " + screen.Width + "x" + screen.Height + ": " +
                    canvas.Width + "x" + canvas.Height + ", action height " + action.Height);
            }
            float go2 = SurfaceGeometry.Scale(new Size(1920, 1100), 1440, 900);
            Assert(SurfaceGeometry.FontPixels(22, go2) >= 26, "Legion Go 2 text must be at least 26 design-scaled pixels.");
            Assert(SurfaceGeometry.Rect(new Rectangle(0, 0, 336, 64), go2).Height >= 75, "Legion Go 2 primary button must be touch sized.");
        }

        static void AssertSeparated(Rectangle[] rects, Rectangle parent, float scale)
        {
            for (int i = 0; i < rects.Length; i++)
            {
                Rectangle current = SurfaceGeometry.Rect(rects[i], scale);
                Assert(parent.Contains(current), "Section must fit its parent.");
                for (int j = 0; j < i; j++)
                    Assert(!current.IntersectsWith(SurfaceGeometry.Rect(rects[j], scale)), "Sections must not overlap.");
            }
        }

        static void AssertThrows(Action action, string message)
        {
            bool failed = false;
            try { action(); } catch { failed = true; }
            Assert(failed, message);
        }

        static string Hash(string path)
        {
            using (var file = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        }

        static void CompileFixture(string path, Version version, bool wait)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var compiler = new CSharpCodeProvider())
            {
                var parameters = new CompilerParameters {
                    GenerateExecutable = true,
                    OutputAssembly = path,
                    CompilerOptions = "/platform:x64"
                };
                string source = "[assembly: System.Reflection.AssemblyVersion(\"" + version + "\")] " +
                    "class Fixture { static void Main() { " + (wait ? "System.Threading.Thread.Sleep(12000);" : "") + " } }";
                var result = compiler.CompileAssemblyFromSource(parameters, source);
                Assert(!result.Errors.HasErrors, "Local updater test fixture must compile.");
            }
        }

        static void TestInPlaceUpdate()
        {
            string root = Path.Combine(Path.GetTempPath(), "LegionGoUpdateTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string target = Path.Combine(root, "LegionGo2-Installer.exe");
                string stage = Path.Combine(root, "update.exe");
                string backup = target + ".update-backup";
                string fixture = Path.Combine(root, "next", "LegionGo2-Installer.exe");
                Version next = new Version(AppUpdates.CurrentVersion.Major, AppUpdates.CurrentVersion.Minor,
                    AppUpdates.CurrentVersion.Build + 1, 0);
                CompileFixture(target, AppUpdates.CurrentVersion, true);
                CompileFixture(fixture, next, false);
                File.Copy(fixture, stage);
                var update = new AppUpdate {
                    Version = next,
                    Download = new Uri(AppUpdates.ReleasesPage + "/download/v" + next.ToString(3) + "/" + AppUpdates.AssetName),
                    Size = new FileInfo(stage).Length,
                    Sha256 = Hash(stage)
                };
                string oldHash = Hash(target);
                AppUpdates.VerifyFile(stage, update, AppUpdates.AssemblyIdentity);
                string good = update.Sha256;
                update.Sha256 = new string('0', 64);
                AssertThrows(() => AppUpdates.VerifyFile(stage, update, AppUpdates.AssemblyIdentity), "Wrong digest must fail.");
                update.Sha256 = good;
                AssertThrows(() => AppUpdates.VerifyFile(stage, update, "WrongAssembly"), "Wrong identity must fail.");
                update.Version = new Version(next.Major, next.Minor, next.Build + 1, 0);
                AssertThrows(() => AppUpdates.VerifyFile(stage, update, AppUpdates.AssemblyIdentity), "Wrong version must fail.");
                update.Version = next;

                // A pre-existing backup must never be overwritten.
                File.WriteAllText(backup, "unrelated");
                AssertThrows(() => AppUpdates.MoveUpdateIntoPlace(target, stage), "Existing backup must block replacement.");
                Assert(File.ReadAllText(backup) == "unrelated" && Hash(target) == oldHash && Hash(stage) == good,
                    "Collision must preserve all files.");
                File.Delete(backup);

                // On Windows a handle without delete sharing prevents rename. Roll back if staging is locked.
                using (var locked = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read))
                    AssertThrows(() => AppUpdates.MoveUpdateIntoPlace(target, stage), "Locked candidate must fail.");
                Assert(File.Exists(target) && Hash(target) == oldHash && !File.Exists(backup),
                    "Failed replacement must restore the original.");
                using (var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                    AssertThrows(() => AppUpdates.MoveUpdateIntoPlace(target, stage), "Locked original must fail safely.");
                Assert(Hash(target) == oldHash && Hash(stage) == good && !File.Exists(backup),
                    "Locked original must remain unchanged.");

                // Only a locally compiled harmless test fixture is launched; never execute downloaded test data.
                using (var old = Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, CreateNoWindow = true }))
                {
                    try
                    {
                        Assert(!old.HasExited, "Old fixture must be running.");
                        AppUpdates.MoveUpdateIntoPlace(target, stage);
                        Assert(Hash(target) == good && Hash(backup) == oldHash && !File.Exists(stage),
                            "Successful update must preserve the filename and exact previous version.");
                    }
                    finally
                    {
                        if (!old.HasExited) { old.Kill(); old.WaitForExit(); }
                    }
                }
                AppUpdates.VerifyFile(target, update, AppUpdates.AssemblyIdentity);
                File.Delete(backup);
                Console.WriteLine("In-place update digest, identity, version, collision, file-lock and live replacement tests passed.");
            }
            finally { Directory.Delete(root, true); }
        }

        static void TestUsb4BootFix()
        {
            // In-memory simulations only: never edit the CI runner's boot registry.
            Assert(Usb4BootFixManager.Drivers.SequenceEqual(new[] {
                "UASPStor", "Usb4DeviceRouter", "Usb4HostRouter", "USBHUB3", "USBXHCI", "WpdUpFltr"
            }), "USB4 allow-list must match the supplied fix exactly.");
            int[] original = { 3, 3, 3, 0, 1, 2 };
            int[] live = (int[])original.Clone();
            int[] boot = new int[6];
            int writes = 0;
            Action<int, int, int> write = delegate(int i, int expected, int target)
            {
                Assert(live[i] == expected, "No concurrent writes may be overwritten.");
                live[i] = target;
                writes++;
            };
            Assert(Usb4BootFixManager.ApplyChanges(original, boot, i => live[i], write), "Enable must change only nonzero values.");
            Assert(live.SequenceEqual(boot) && writes == 5, "All six drivers must be configured; existing Boot value unchanged.");
            int preserved;
            int[] restored = Usb4BootFixManager.RestoreTargets(live, original, out preserved);
            Assert(preserved == 0 && restored.SequenceEqual(original), "Restore must reproduce original mixed Start values.");
            Assert(Usb4BootFixManager.ApplyChanges(boot, restored, i => live[i], write), "Restore must apply saved values.");
            Assert(live.SequenceEqual(original), "Restore must return to the original values.");

            // One failure after a value was written must roll back prior and attempted changes.
            bool failOnce = true;
            Action<int, int, int> interrupted = delegate(int i, int expected, int target)
            {
                write(i, expected, target);
                if (i == 2 && failOnce) { failOnce = false; throw new IOException("Simulated failure."); }
            };
            AssertThrows(() => Usb4BootFixManager.ApplyChanges(original, boot, i => live[i], interrupted), "Interrupted enable must fail.");
            Assert(live.SequenceEqual(original), "All attempted writes must roll back after a partial failure.");
            live[4] = 2;
            int writesBefore = writes;
            AssertThrows(() => Usb4BootFixManager.ApplyChanges(original, boot, i => live[i], write), "Preflight must detect concurrent edits.");
            Assert(writes == writesBefore && live[4] == 2, "Preflight must not write any values.");

            live = (int[])boot.Clone();
            live[1] = 4;
            live[3] = 2;
            restored = Usb4BootFixManager.RestoreTargets(live, original, out preserved);
            Assert(restored[0] == 3 && restored[1] == 4 && restored[3] == 2 && preserved == 2,
                "Restore must preserve edits and values that were originally Boot.");
            Assert(!Usb4BootFixManager.ApplyChanges(boot, boot, i => boot[i],
                delegate { throw new Exception("No-op must not write."); }), "Already configured must be a no-op.");
            // Simulate Windows resetting two drivers while the original backup remains.
            live = new[] { 0, 3, 3, 0, 0, 0 };
            int[] savedBackup = (int[])original.Clone();
            int[] repair = Usb4BootFixManager.RepairTargets(live, savedBackup, true);
            Assert(repair.SequenceEqual(boot), "Repair targets only the six known boot values.");
            int[] resetSnapshot = (int[])live.Clone();
            writesBefore = writes;
            Assert(Usb4BootFixManager.ApplyChanges(resetSnapshot, repair, i => live[i], write), "Repair must reapply reset values.");
            Assert(live.SequenceEqual(boot) && writes == writesBefore + 2 && savedBackup.SequenceEqual(original),
                "Repair must preserve the backup and avoid unchanged writes.");
            AssertThrows(() => Usb4BootFixManager.RepairTargets(live, null, true), "No original backup means no repair.");
            AssertThrows(() => Usb4BootFixManager.RepairTargets(live, original, false), "Different control set must block repair.");
            AssertThrows(() => Usb4BootFixManager.RepairTargets(new[] { 0, 4, 3, 0, 0, 0 }, original, true),
                "Explicitly disabled driver must block repair.");
            AssertThrows(() => Usb4BootFixManager.RepairTargets(live, new[] { 0, 0, 0, 0, 0, 4 }, true),
                "Invalid original backup must block repair.");
            var intact = new Usb4BootFixManager.State { Configured = true, HasBackup = true, BootCount = 6 };
            var drift = new Usb4BootFixManager.State { HasBackup = true, CanRepair = true, BootCount = 4,
                NonBootDrivers = new[] { "Usb4DeviceRouter", "Usb4HostRouter" } };
            var manual = new Usb4BootFixManager.State { Configured = true, BootCount = 6 };
            var unconfigured = new Usb4BootFixManager.State { BootCount = 0 };
            Assert(Usb4BootFixManager.CanWatch(intact) && Usb4BootFixManager.CanWatch(drift) &&
                Usb4BootFixManager.CanWatch(manual) && !Usb4BootFixManager.CanWatch(unconfigured) &&
                !Usb4BootFixManager.CanWatch(null), "Watch only an existing configured patch or original backup.");
            Assert(Usb4BootFixManager.ProtectionIssue(intact, null) == null, "Healthy patch produces no alert.");
            string issue = Usb4BootFixManager.ProtectionIssue(drift, null);
            Assert(issue.Contains("4/6") && issue.Contains("Usb4DeviceRouter") && issue.Contains("repair"), "Reset alert identifies drivers and repair path.");
            Assert(Usb4BootFixManager.ProtectionIssue(null, "missing driver").Contains("missing driver"), "Unverified state must warn.");
            Assert(Usb4BootFixManager.ShouldNotify(null, issue) && !Usb4BootFixManager.ShouldNotify(issue, issue) &&
                !Usb4BootFixManager.ShouldNotify(issue, null) && Usb4BootFixManager.ShouldNotify(null, issue),
                "Notify once per observed reset, and again if it recurs after recovery.");
            Assert(Usb4BootFixManager.IsUpdateRestartEvent("Microsoft-Windows-WindowsUpdateClient", 21) &&
                Usb4BootFixManager.IsUpdateRestartEvent("WindowsUpdateClient", 22), "Windows Update restart-required events match.");
            Assert(!Usb4BootFixManager.IsUpdateRestartEvent("Microsoft-Windows-WindowsUpdateClient", 19) &&
                !Usb4BootFixManager.IsUpdateRestartEvent("OtherProvider", 21) &&
                !Usb4BootFixManager.IsUpdateRestartEvent(null, 21), "Irrelevant update events are ignored.");
            Assert(Usb4BootFixManager.ShouldCheckShutdown(true, 0) &&
                !Usb4BootFixManager.ShouldCheckShutdown(false, 0) &&
                !Usb4BootFixManager.ShouldCheckShutdown(true, 0x80000000u) &&
                !Usb4BootFixManager.ShouldCheckShutdown(true, 0x40000000u) &&
                !Usb4BootFixManager.ShouldCheckShutdown(true, 0x00000001u) &&
                !Usb4BootFixManager.ShouldCheckShutdown(true, 0x80000001u),
                "Check ordinary shutdown/restart only when opted in, never forced/maintenance/logoff.");
            Console.WriteLine("USB4 boot patch, explicit repair, backup preservation, update-event and shutdown filtering, notification deduplication and rollback tests passed (in-memory).");
        }

        static void TestNvidiaCode43()
        {
            // Pure selector, eligibility and restore tests; no real machine registry writes.
            string cls = NvidiaCode43Manager.DisplayClass;
            string id = @"PCI\VEN_10DE&DEV_2820&SUBSYS_000010DE&REV_A1\4&12345&0&0010";
            Assert(NvidiaCode43Manager.IsNvidiaDisplay(id, cls), "NVIDIA PCI display adapter must match.");
            Assert(!NvidiaCode43Manager.IsNvidiaDisplay(id.Replace("10DE", "1002"), cls), "AMD must not match.");
            Assert(!NvidiaCode43Manager.IsNvidiaDisplay(id, "{4d36e96c-e325-11ce-bfc1-08002be10318}"), "Audio class must not match.");
            Assert(!NvidiaCode43Manager.IsNvidiaDisplay(id + @"\Other", cls), "Unexpected device suffix must not match.");
            string key = cls + @"\0002";
            Assert(NvidiaCode43Manager.IsDisplayDriverKey(key), "Display class numbered driver key must match.");
            Assert(!NvidiaCode43Manager.IsDisplayDriverKey(key + @"\Extra"), "Nested driver key must not match.");
            Assert(!NvidiaCode43Manager.IsDisplayDriverKey(@"SYSTEM\Other\0002"), "Unrelated key must not match.");
            var a = new NvidiaCode43Manager.Adapter { Id = id, DriverKey = key, Version = "1.2.3.4", Inf = "oem2.inf" };
            var b = new NvidiaCode43Manager.Adapter { Id = id, DriverKey = key, Version = "1.2.3.4", Inf = "oem2.inf" };
            Assert(NvidiaCode43Manager.SameInstallation(a, b), "Same device and driver must match.");
            b.Version = "2.0.0.0";
            Assert(!NvidiaCode43Manager.SameInstallation(a, b), "Reinstalled driver must not match stale backup.");
            var state = new NvidiaCode43Manager.State();
            Assert(NvidiaCode43Manager.CanApply(43, state), "Missing value on Code 43 GPU is eligible.");
            Assert(!NvidiaCode43Manager.CanApply(0, state), "Healthy GPU must not be changed.");
            Assert(!NvidiaCode43Manager.CanApply(22, state), "Other errors must not be changed.");
            state.Value = 1;
            Assert(!NvidiaCode43Manager.CanApply(43, state), "Preexisting fix must not be changed.");
            Assert(!NvidiaCode43Manager.CanRestore(state), "No backup means no restore.");
            state.Value = 2;
            Assert(!NvidiaCode43Manager.CanApply(43, state), "Unexpected DWORD must not be overwritten.");
            state.Value = 0;
            Assert(NvidiaCode43Manager.CanApply(43, state), "DWORD zero is eligible.");
            state.HasBackup = true;
            Assert(!NvidiaCode43Manager.CanApply(43, state), "Backup must not be overwritten.");
            Assert(!NvidiaCode43Manager.CanRestore(state), "Stale backup must not restore.");
            state.BackupMatches = true;
            Assert(NvidiaCode43Manager.CanRestore(state), "Matching backup permits restore.");
            Assert(NvidiaCode43Manager.RestoreTarget(1, null) == null, "Restore must delete originally absent value.");
            Assert(NvidiaCode43Manager.RestoreTarget(1, 0) == 0, "Restore must reproduce original zero.");
            Assert(NvidiaCode43Manager.RestoreTarget(2, 0) == 2, "Later edit must be preserved.");
            Console.WriteLine("NVIDIA Code 43 device/key selection, eligibility and restore tests passed (in-memory).");
        }

        static void TestAutomaticPowerMode()
        {
            Assert(LegionPowerManager.IsSupportedDevice("LENOVO", "83E1"), "Go 1 must match.");
            Assert(LegionPowerManager.IsSupportedDevice("LENOVO", "83N0"), "Go 2 must match.");
            Assert(LegionPowerManager.IsSupportedDevice("Lenovo", "83N1"), "Go 2 variant must match.");
            Assert(!LegionPowerManager.IsSupportedDevice("Other", "83E1"), "Other manufacturers must not match.");
            Assert(!LegionPowerManager.IsSupportedDevice("LENOVO", "83L3"), "Unverified Go S mode switching is blocked.");
            Assert(!LegionPowerManager.IsPreset(255) && LegionPowerManager.IsFirmwareMode(255), "Custom is a distinct firmware mode.");
            Assert(!LegionPowerManager.IsFirmwareMode(256) && LegionPowerManager.IsProfile(256, true) &&
                !LegionPowerManager.IsProfile(256, false), "Eco is a battery-only configuration, never a firmware ID.");
            string library = @"D:\SteamLibrary\steamapps\common";
            string game = @"D:\SteamLibrary\steamapps\common\ExampleGame\Binaries\game.exe";
            string manual = @"E:\Games\Example\game.exe";
            Assert(GameProcessDetector.IsGame(game, true, new string[0], new[] { library }), "Steam window detected.");
            Assert(!GameProcessDetector.IsGame(game, false, new string[0], new[] { library }), "Background helper without window ignored.");
            Assert(!GameProcessDetector.IsGame(@"D:\SteamLibrary\steamapps\common-other\Game\game.exe", true, new string[0], new[] { library }), "Similar prefix rejected.");
            Assert(!GameProcessDetector.IsGame(@"D:\SteamLibrary\steam.exe", true, new string[0], new[] { library }), "Steam client ignored.");
            Assert(!GameProcessDetector.IsGame(@"D:\SteamLibrary\steamapps\common\game.exe", true, new string[0], new[] { library }), "Direct root exe ignored.");
            Assert(GameProcessDetector.IsGame(manual, false, new[] { manual }, new string[0]), "Explicit game path detected even while starting.");
            Assert(!GameProcessDetector.IsGame(@"C:\Other\game.exe", true, new[] { manual }, new string[0]), "Different executable with same filename ignored.");
            var libraries = GameProcessDetector.ParseSteamLibraries(@"""libraryfolders"" { ""0"" { ""path"" ""C:\\Program Files (x86)\\Steam"" } ""1"" { ""path"" ""D:\\SteamLibrary"" } }");
            Assert(libraries.SequenceEqual(new[] { @"C:\Program Files (x86)\Steam", @"D:\SteamLibrary" }), "Steam VDF paths unescape correctly.");

            string title = @"E:\EpicGames\Example";
            Assert(GameProcessDetector.IsGame(title + @"\game.exe", true, new string[0], new string[0], new[] { title }), "Game in manifest directory detected.");
            Assert(!GameProcessDetector.IsGame(title + @"-Other\game.exe", true, new string[0], new string[0], new[] { title }), "Title prefix collision rejected.");
            Assert(!GameProcessDetector.IsGame(title + @"\EpicGamesLauncher.exe", true, new string[0], new string[0], new[] { title }), "Launcher excluded.");
            Assert(GameProcessDetector.IsGame(@"D:\XboxGames\Game\Content\game.exe", true, new string[0], new[] { @"D:\XboxGames" }), "Xbox game container detected.");
            Assert(GameProcessDetector.EpicInstallDirectory(@"{""InstallLocation"":""D:\\Games\\Example"",""LaunchExecutable"":""game.exe"",""bIsApplication"":true}") == @"D:\Games\Example", "Epic metadata correctly parsed.");
            Assert(GameProcessDetector.EpicInstallDirectory(@"{""InstallLocation"":""D:\\Games\\Example"",""LaunchExecutable"":""game.exe"",""bIsIncompleteInstall"":true}") == null, "Incomplete install ignored.");
            Assert(GameProcessDetector.EpicInstallDirectory(@"invalid json") == null, "Malformed manifest ignored.");
            foreach (string app in new[] { "chrome", "msedge", "firefox", "steamwebhelper", "Discord", "obs64", "VLC", "LegionGo2-Installer" })
                Assert(GameProcessDetector.IsBlockedApplication(app + ".exe"), "Non-game application excluded: " + app);
            var monitor = new FullscreenWindowDetector.Rect(0, 0, 1920, 1200);
            Assert(FullscreenWindowDetector.CoversMonitor(monitor, monitor, false), "Borderless fullscreen detected.");
            Assert(!FullscreenWindowDetector.CoversMonitor(monitor, monitor, true), "Maximized conventional window ignored.");
            Assert(!FullscreenWindowDetector.CoversMonitor(new FullscreenWindowDetector.Rect(0, 0, 1920, 1160), monitor, false), "Taskbar/work area not fullscreen.");
            Assert(!FullscreenWindowDetector.CoversMonitor(new FullscreenWindowDetector.Rect(100, 100, 1800, 1100), monitor, false), "Windowed app ignored.");
            var external = new FullscreenWindowDetector.Rect(-2560, 0, 0, 1440);
            Assert(FullscreenWindowDetector.CoversMonitor(external, external, false), "External monitor coordinates supported.");
            var latch = new FullscreenGameLatch();
            Assert(latch.Observe(42, 100), "First valid fullscreen sample activates immediately.");
            Assert(latch.ActivePid == 42 && latch.Matches(42, 100), "Fullscreen process is tracked by PID and start time.");
            Assert(!latch.Matches(42, 101), "Reused PID must not match the previous process.");
            Assert(!latch.Observe(0, 0) && latch.ActivePid == 0, "Process exit clears detection.");
            Assert(!latch.Observe(42, 0), "Invalid process identity ignored.");
            Assert(latch.Observe(43, 102) && latch.Matches(43, 102), "New fullscreen process activates on first sample.");
            Assert(GamePowerPolicy.PollIntervalMs == 1000 && GamePowerPolicy.ReturnDelaySeconds == 12, "One-second polling, unchanged desktop cooldown.");
            Assert(GameProcessDetector.TryReadProcessPath(() => null) == null, "A process without MainModule must be skipped rather than crashing monitoring.");
            Assert(GameProcessDetector.TryReadProcessPath(() => { throw new System.ComponentModel.Win32Exception(5); }) == null, "Access denied must skip one process.");
            Assert(GameProcessDetector.TryReadProcessPath(() => { throw new InvalidOperationException("Exited"); }) == null, "Exited process must be skipped.");
            Assert(GameProcessDetector.TryReadProcessPath(() => { throw new NullReferenceException("Module race"); }) == null, "Runtime process metadata race must be skipped.");
            using (Process self = Process.GetCurrentProcess())
                Assert(!string.IsNullOrEmpty(GameProcessDetector.TryReadProcessPath(() => self.MainModule)), "A valid process remains detectable.");
            Assert(!GameProcessDetector.EligibleFullscreenProcess(null), "Missing fullscreen process metadata must not classify a game.");
            Assert(!GameProcessDetector.IsGame(null, true, new string[0], new string[0]), "Missing module paths are never treated as games.");


            LegionThermalMode live = LegionThermalMode.Balanced;
            string running = null;
            TimeSpan time = TimeSpan.Zero;
            int writes = 0;
            Action<LegionThermalMode, LegionThermalMode> change = delegate(LegionThermalMode expected, LegionThermalMode target)
            {
                Assert(live == expected, "No external changes may be overwritten.");
                live = target;
                writes++;
            };
            var session = new GamePowerSession(LegionThermalMode.Quiet, LegionThermalMode.Balanced, LegionThermalMode.Performance,
                () => live, change, () => running, () => time, () => PowerLineStatus.Offline);
            session.Tick();
            Assert(live == LegionThermalMode.Quiet && writes == 1, "Desktop begins in Quiet.");
            session.Tick();
            Assert(writes == 1, "No repeated writes.");
            running = "Tekken"; time = TimeSpan.FromSeconds(1); session.Tick();
            Assert(live == LegionThermalMode.Performance && writes == 2, "First detected game sample triggers Performance.");
            running = null; time = TimeSpan.FromSeconds(12); session.Tick();
            Assert(live == LegionThermalMode.Performance, "Cooldown preserves Performance.");
            running = "AnotherGame"; time = TimeSpan.FromSeconds(15); session.Tick();
            Assert(writes == 2, "A second game extends the cooldown.");
            running = null; time = TimeSpan.FromSeconds(27); session.Tick();
            Assert(live == LegionThermalMode.Quiet && writes == 3, "Cooldown ends in Quiet.");
            session.Stop();
            Assert(live == LegionThermalMode.Balanced && writes == 4, "Clean stop restores original mode.");
            session = new GamePowerSession(LegionThermalMode.Quiet, LegionThermalMode.Balanced, LegionThermalMode.Performance,
                () => live, change, () => running, () => time, () => PowerLineStatus.Offline);
            session.Tick();
            live = LegionThermalMode.Performance;
            int before = writes;
            session.Tick();
            Assert(session.Paused && writes == before, "External mode change pauses automation.");
            session.Stop();
            Assert(live == LegionThermalMode.Performance && writes == before, "External mode change preserved on stop.");
            var failing = new GamePowerSession(LegionThermalMode.Quiet, LegionThermalMode.Balanced, LegionThermalMode.Performance,
                () => live, (a, b) => { throw new IOException("Simulated WMI failure"); }, () => null, () => time, () => PowerLineStatus.Offline);
            failing.Tick();
            Assert(failing.Paused && live == LegionThermalMode.Performance, "WMI failure pauses without repeated writes.");
            Assert(failing.PauseReason.Contains("Applying and verifying Lenovo thermal mode") && failing.PauseReason.Contains("IOException") &&
                failing.PauseDiagnostic.Contains("Simulated WMI failure"), "Hardware error must contain the failing operation and diagnostic details.");
            var detectorFailure = new GamePowerSession(LegionThermalMode.Quiet, LegionThermalMode.Balanced, LegionThermalMode.Performance,
                () => live, change, () => { throw new NullReferenceException("Simulated detector failure"); }, () => time, () => PowerLineStatus.Offline);
            before = writes;
            detectorFailure.Tick();
            Assert(detectorFailure.Paused && writes == before && detectorFailure.PauseReason.Contains("Detecting running games") &&
                detectorFailure.PauseReason.Contains("NullReferenceException"), "Unexpected detector failure must pause safely with precise diagnostics.");

            TestPowerSourceSwitching();
            TestBatteryEcoAndResume();
            Console.WriteLine("Automatic Power Mode: device allow-list, game library/manual detection, Epic metadata, fullscreen geometry/immediate activation, cooldown, transitions, external override and restore tests passed (in-memory).");
        }

        static void TestPowerSourceSwitching()
        {
            var defaults = new GamePowerSettings();
            Assert(defaults.Idle == LegionThermalMode.Quiet && defaults.PluggedIn == LegionThermalMode.Balanced &&
                defaults.Gaming == LegionThermalMode.Performance, "Default battery, AC and gaming modes.");
            var custom = new GamePowerPolicy(LegionThermalMode.Balanced, LegionThermalMode.Performance, LegionThermalMode.Quiet);
            Assert(custom.Target(false, TimeSpan.Zero, PowerLineStatus.Online) == LegionThermalMode.Performance, "AC preset is configurable.");
            Assert(custom.Target(false, TimeSpan.Zero, PowerLineStatus.Offline) == LegionThermalMode.Balanced, "Battery preset is configurable.");
            Assert(custom.Target(true, TimeSpan.Zero, PowerLineStatus.Online) == LegionThermalMode.Quiet, "Gaming setting takes precedence even on AC.");
            AssertThrows(() => new GamePowerPolicy(LegionThermalMode.Quiet, LegionThermalMode.Eco, LegionThermalMode.Performance), "Reject Eco as an AC profile.");

            LegionThermalMode live = LegionThermalMode.Performance;
            PowerLineStatus source = PowerLineStatus.Unknown;
            string game = null;
            TimeSpan time = TimeSpan.Zero;
            int writes = 0;
            Action<LegionThermalMode, LegionThermalMode> change = (a, b) => { Assert(live == a, "No unverified mode write."); live = b; writes++; };
            var session = new GamePowerSession(defaults.Idle, defaults.PluggedIn, defaults.Gaming,
                () => live, change, () => game, () => time, () => source);
            session.Tick();
            Assert(live == LegionThermalMode.Quiet, "Unknown initial source uses battery preset.");
            source = PowerLineStatus.Online; session.Tick();
            Assert(live == LegionThermalMode.Balanced && session.PowerSourceInfo == "Plugged in", "Plugging in selects AC preset immediately.");
            int before = writes;
            source = PowerLineStatus.Unknown; session.Tick();
            Assert(live == LegionThermalMode.Balanced && writes == before, "Transient unknown keeps the last confirmed AC source.");
            source = PowerLineStatus.Offline; session.Tick();
            Assert(live == LegionThermalMode.Quiet && session.PowerSourceInfo == "Battery", "Unplugging selects battery preset immediately.");
            game = "Game"; time = TimeSpan.FromSeconds(1); session.Tick();
            Assert(live == LegionThermalMode.Performance, "Games activate gaming profile on battery.");
            before = writes;
            source = PowerLineStatus.Online; time = TimeSpan.FromSeconds(2); session.Tick();
            Assert(live == LegionThermalMode.Performance && writes == before, "Plugging in during gameplay keeps gaming preset.");
            source = PowerLineStatus.Offline; time = TimeSpan.FromSeconds(3); session.Tick();
            Assert(live == LegionThermalMode.Performance && writes == before, "Unplugging during gameplay keeps gaming preset.");
            game = null; source = PowerLineStatus.Online; time = TimeSpan.FromSeconds(5); session.Tick();
            Assert(live == LegionThermalMode.Performance, "Power-source changes preserve the game cooldown.");
            time = TimeSpan.FromSeconds(15); session.Tick();
            Assert(live == LegionThermalMode.Balanced, "After cooldown, return to the current AC desktop preset.");
            source = PowerLineStatus.Offline; live = LegionThermalMode.Quiet; before = writes; session.Tick();
            Assert(!session.Paused && session.Expected == LegionThermalMode.Quiet && writes == before, "Accept the exact desired preset if firmware already applied it during unplugging.");
            source = PowerLineStatus.Online; live = LegionThermalMode.Performance; session.Tick();
            Assert(session.Paused && writes == before && live == LegionThermalMode.Performance, "Preserve a conflicting external mode even during AC change.");
            session.Stop();
            Assert(live == LegionThermalMode.Performance && writes == before, "Restore must not overwrite an external override.");

            live = LegionThermalMode.Quiet; source = PowerLineStatus.Online;
            session = new GamePowerSession(defaults.Idle, defaults.PluggedIn, defaults.Gaming,
                () => live, change, () => game, () => time, () => source);
            session.Tick();
            Assert(live == LegionThermalMode.Balanced, "Monitoring starts with AC preset when already plugged in.");
            session.Stop();
            Assert(live == LegionThermalMode.Quiet, "Clean stop restores the initial mode.");
            Console.WriteLine("AC/battery power policy: defaults, configurable presets, unknown source, plug/unplug, gaming precedence, cooldown, firmware/external changes and restore tests passed.");
        }

        static void TestBatteryEcoAndResume()
        {
            var eco = LegionThermalMode.Eco;
            var custom = LegionThermalMode.Custom;
            var settings = new GamePowerSettings { Idle = eco, PluggedIn = custom, Gaming = custom,
                PluggedInWatts = 18, GamingWatts = 25 };
            var policy = new GamePowerPolicy(settings);
            Assert(LegionPowerManager.ModeName(eco) == "Eco (12 W)", "Eco label states fixed wattage.");
            Assert(!LegionPowerManager.IsFirmwareMode(4) && !LegionPowerManager.IsFirmwareMode(256), "Unrecognized IDs blocked.");
            Assert(policy.TargetState(false, TimeSpan.Zero, PowerLineStatus.Unknown).Mode == LegionThermalMode.Quiet,
                "Unknown initial power source must not select Eco.");
            Assert(policy.TargetState(false, TimeSpan.Zero, PowerLineStatus.Offline).Limits.Equals(PowerLimits.Fixed(12)), "Eco requests all three limits at 12 W.");
            Assert(policy.TargetState(false, TimeSpan.Zero, PowerLineStatus.Online).Limits.Equals(PowerLimits.Fixed(18)), "Plugged in has its own custom wattage.");
            AssertThrows(() => new GamePowerPolicy(eco, LegionThermalMode.Balanced, eco), "Eco cannot be a gaming profile.");
            AssertThrows(() => new GamePowerPolicy(eco, eco, LegionThermalMode.Performance), "Eco cannot be a plugged-in profile.");
            AssertThrows(() => PowerLimits.Fixed(36), "Wattage above UI range rejected.");
            AssertThrows(() => PowerLimits.Fixed(4), "Wattage below UI range rejected.");
            AssertThrows(() => new PowerLimits(20, 10, 30), "Unordered power limits rejected.");
            Assert(LegionPowerManager.MaxCustomWatts("83N0") == 35 && LegionPowerManager.MaxCustomWatts("83E1") == 25,
                "Model-specific custom limit.");
            Assert(GamePowerSettings.DecodeWatts(12, 20) == 12 && GamePowerSettings.DecodeWatts(65, 20) == 20,
                "Settings validate stored power limits.");
            var defaultLimits = new PowerLimits(35, 37, 45);
            Assert(defaultLimits.WritesTo(PowerLimits.Fixed(12)).Select(x => x.Key).SequenceEqual(
                new [] { PowerLimits.SplId, PowerLimits.SpptId, PowerLimits.FpptId }),
                "Lower sustained, slow, fast limits in safe order.");
            Assert(PowerLimits.Fixed(12).WritesTo(defaultLimits).Select(x => x.Key).SequenceEqual(
                new [] { PowerLimits.FpptId, PowerLimits.SpptId, PowerLimits.SplId }),
                "Raise fast, slow, sustained limits in safe order.");
            Assert(!PowerLimits.Fixed(12).WritesTo(PowerLimits.Fixed(12)).Any(), "No redundant writes.");

            ThermalState live = new ThermalState(LegionThermalMode.Quiet);
            PowerLineStatus source = PowerLineStatus.Offline;
            string game = null;
            TimeSpan time = TimeSpan.Zero;
            int writes = 0;
            Action<ThermalState, ThermalState> change = (a, b) =>
                { Assert(live.Equals(a), "Verify full state before switching."); live = b; writes++; };
            var session = new GamePowerSession(new GamePowerPolicy(settings),
                () => live, change, () => game, () => time, () => source);
            session.Tick();
            Assert(live.Limits.Equals(PowerLimits.Fixed(12)) && writes == 1, "Battery Eco actively applies 12 W.");
            session.Tick();
            Assert(writes == 1, "No repeated Custom writes.");
            source = PowerLineStatus.Online;
            live = new ThermalState(custom, defaultLimits);
            session.Tick();
            Assert(!session.Paused && live.Limits.Equals(PowerLimits.Fixed(18)) && writes == 2,
                "Plugging in resets firmware limits; switch to independently configured AC watts.");
            source = PowerLineStatus.Offline; session.Tick();
            Assert(live.Limits.Equals(PowerLimits.Fixed(12)) && writes == 3, "Unplugging returns to 12 W.");
            game = "Game"; time = TimeSpan.FromSeconds(1); session.Tick();
            Assert(live.Limits.Equals(PowerLimits.Fixed(25)) && writes == 4, "Gaming changes wattage even when Custom mode was already active.");
            game = null; time = TimeSpan.FromSeconds(12); session.Tick();
            Assert(live.Limits.Equals(PowerLimits.Fixed(25)) && writes == 4, "Eco honors the gaming cooldown.");
            time = TimeSpan.FromSeconds(13); session.Tick();
            Assert(live.Limits.Equals(PowerLimits.Fixed(12)) && writes == 5, "Game exit returns to Eco on battery.");
            bool restored;
            session.Stop(out restored);
            Assert(restored && live.Mode == LegionThermalMode.Quiet, "Clean stop restores the initial factory preset.");

            // Exit only can leave Custom active. Opening again uses actual limits.
            live = new ThermalState(custom, new PowerLimits(10, 15, 20));
            var original = live;
            settings.Idle = custom;
            settings.IdleWatts = 14;
            session = new GamePowerSession(new GamePowerPolicy(settings),
                () => live, change, () => game, () => time, () => source);
            session.Tick();
            Assert(!session.Paused && session.InitialState.Equals(original) && live.Limits.Equals(PowerLimits.Fixed(14)),
                "Battery Custom is independent of Eco; capture original triple.");
            session.Stop(out restored);
            Assert(restored && live.Equals(original), "Restore exact original Custom power limits.");

            session = new GamePowerSession(new GamePowerPolicy(settings),
                () => live, change, () => game, () => time, () => source);
            session.Tick();
            live = new ThermalState(custom, PowerLimits.Fixed(17));
            int before = writes;
            session.Tick();
            Assert(session.Paused && writes == before, "A wattage-only external override pauses automation.");
            session.Stop(out restored);
            Assert(!restored && live.Limits.Equals(PowerLimits.Fixed(17)) && writes == before, "External wattage override is preserved.");

            // A firmware failure must never mark the target as verified, nor retry.
            live = new ThermalState(LegionThermalMode.Quiet);
            var failure = new GamePowerSession(new GamePowerPolicy(settings),
                () => live, (a, b) => { throw new IOException("Firmware refused Custom watts"); },
                () => null, () => time, () => source);
            failure.Tick();
            Assert(failure.Paused && failure.ExpectedState.Mode == LegionThermalMode.Quiet,
                "Do not report Custom watts when applying fails.");

            Assert(!new GamePowerSettings().ResumeOnLaunch, "No automatic resume without prior consent.");
            Assert(!GamePowerSettings.DecodeResumeOnLaunch(null) && !GamePowerSettings.DecodeResumeOnLaunch(0) &&
                !GamePowerSettings.DecodeResumeOnLaunch(2) && !GamePowerSettings.DecodeResumeOnLaunch("1"),
                "Only an explicit DWORD value of one enables automatic resume.");
            Assert(GamePowerSettings.DecodeResumeOnLaunch(1), "Saved opt-in enables resume.");
            Assert(GamePowerPolicy.KeepResumeAfterStop(true, true, true), "Safe update preserves active monitoring preference.");
            Assert(!GamePowerPolicy.KeepResumeAfterStop(false, true, true), "Explicit stop clears preference.");
            Assert(!GamePowerPolicy.KeepResumeAfterStop(true, false, true), "Update never invents consent.");
            Assert(!GamePowerPolicy.KeepResumeAfterStop(true, true, false), "Update does not resume after external override or failed restore.");
            Console.WriteLine("Custom/Eco power policy: independent watts, firmware IDs and write ordering, AC resets, same-mode gaming transitions, exact restore, manual overrides and resume checks passed (in-memory).");
        }

        static void TestAppUpdateWhileMonitoring()
        {
            var current = AppUpdates.CurrentVersion;
            var update = new AppUpdate { Version = new Version(current.Major, current.Minor, current.Build + 1, 0) };
            Assert(MainForm.CanInvokeAppUpdate(false, false, false, false, update),
                "An idle or actively monitoring app allows updates.");
            Assert(MainForm.CanInvokeAppUpdate(false, false, true, true, update),
                "A normal monitor tick must not grey out the update button.");
            Assert(!MainForm.CanInvokeAppUpdate(false, false, true, false, update),
                "An explicit power start/stop operation remains a blocker.");
            Assert(!MainForm.CanInvokeAppUpdate(false, true, false, false, update),
                "A startup-task operation remains a blocker.");
            Assert(!MainForm.CanInvokeAppUpdate(true, false, true, true, update),
                "Other driver, display and download operations take precedence.");
            Assert(!MainForm.CanInvokeAppUpdate(false, false, false, false, null) &&
                !MainForm.CanInvokeAppUpdate(false, false, false, false, new AppUpdate()),
                "No newer version means no update button.");
            Console.WriteLine("Application update eligibility while power monitoring and during a hardware tick passed.");
        }

        static void TestPowerStartupAndTray()
        {
            const string root = @"C:\Program Files";
            const string path = @"C:\Program Files\Legion Go Control Center\LegionGo2-Installer.exe";
            const string sid = "S-1-5-21-1-2-3-1001";
            Assert(PowerStartupManager.IsProgramFilesPath(path, root), "Protected install path accepted.");
            Assert(!PowerStartupManager.IsProgramFilesPath(@"C:\Users\Omar\Downloads\LegionGo2-Installer.exe", root), "Download path rejected.");
            Assert(!PowerStartupManager.IsProgramFilesPath(@"C:\Program Files-other\Game\a.exe", root), "Similar path rejected.");
            Assert(!PowerStartupManager.IsProgramFilesPath(@"C:\Program Files\..\Users\a.exe", root), "Traversal rejected.");
            Assert(!PowerStartupManager.IsProgramFilesPath(@"C:\Program Files\LegionGo2-Installer.exe", root), "Require app subfolder.");
            Assert(PowerStartupManager.TrustedOwner("S-1-5-32-544") && PowerStartupManager.TrustedOwner("S-1-5-18"), "Admins and SYSTEM trusted.");
            Assert(!PowerStartupManager.TrustedOwner(sid), "Unprivileged owner rejected.");
            Assert(PowerStartupManager.CanModify(FileSystemRights.Write) && PowerStartupManager.CanModify(FileSystemRights.DeleteSubdirectoriesAndFiles), "Detect write and directory delete rights.");
            Assert(!PowerStartupManager.CanModify(FileSystemRights.ReadAndExecute), "Read-only access allowed.");
            string xml = PowerStartupManager.TaskXml(path, sid);
            Assert(PowerStartupManager.VerifiedTaskPath(xml, sid, root) == path, "Task definition round-trip.");
            const string oldPath = @"C:\Program Files\Old Portable\LegionGo2-Installer.exe";
            var portable = new PowerStartupManager.State { Present = true, Enabled = true, Path = oldPath };
            Assert(!PowerStartupManager.IsConfiguredFor(path, portable), "Old portable task must not be shown checked in the installed app.");
            Assert(PowerStartupManager.IsConfiguredFor(oldPath, portable), "Old portable task remains correctly displayed in that copy.");
            Assert(!PowerStartupManager.CanRetarget(path, portable, null), "No silent task migration.");
            Assert(!PowerStartupManager.CanRetarget(path, portable, path), "Wrong confirmed target cannot migrate a task.");
            Assert(PowerStartupManager.CanRetarget(path, portable, oldPath), "Exact confirmed previous path allows migration.");

            AssertThrows(() => PowerStartupManager.VerifiedTaskPath(xml.Replace("--power-monitor", "--unexpected"), sid, root), "Unexpected arguments rejected.");
            AssertThrows(() => PowerStartupManager.VerifiedTaskPath(xml.Replace("HighestAvailable", "LeastPrivilege"), sid, root), "Unexpected run level rejected.");
            AssertThrows(() => PowerStartupManager.VerifiedTaskPath(xml.Replace("LegionGo2-Installer.exe", "LegionGo2-Installer.cmd"), sid, root), "Unexpected executable rejected.");
            AssertThrows(() => PowerStartupManager.VerifiedTaskPath(xml.Replace(@"C:\Program Files\Legion Go Control Center", @"C:\Users\Public"), sid, root), "Unprotected task path rejected.");
            AssertThrows(() => PowerStartupManager.VerifiedTaskPath(xml.Replace("<Enabled>true</Enabled>", "<Enabled>false</Enabled>"), sid, root), "Disabled logon trigger rejected.");
            Assert(MainForm.ShouldKeepPowerInTray(CloseReason.UserClosing, true, false, false), "Window close hides during monitoring.");
            Assert(!MainForm.ShouldKeepPowerInTray(CloseReason.UserClosing, false, false, false), "No monitor means normal close.");
            Assert(!MainForm.ShouldKeepPowerInTray(CloseReason.UserClosing, true, true, false), "Explicit quit must restore and exit.");
            Assert(!MainForm.ShouldKeepPowerInTray(CloseReason.UserClosing, true, false, true), "Do not hide another elevated operation.");
            Assert(!MainForm.ShouldKeepPowerInTray(CloseReason.WindowsShutDown, true, false, false), "Shutdown must not be intercepted for tray.");
            Assert(MainForm.ShouldSkipPowerRestore(CloseReason.UserClosing, true, true),
                "Explicit Exit only skips firmware restoration.");
            Assert(!MainForm.ShouldSkipPowerRestore(CloseReason.UserClosing, true, false) &&
                !MainForm.ShouldSkipPowerRestore(CloseReason.UserClosing, false, true) &&
                !MainForm.ShouldSkipPowerRestore(CloseReason.ApplicationExitCall, true, true),
                "Ordinary close, Exit & restore and application exits cannot silently bypass restoration.");
            Console.WriteLine("Power startup: protected location, ACL policies, sign-in task definition, close-to-tray routing and explicit Exit only tests passed (in-memory).");
            // Read-only smoke test of Windows' Task Scheduler connection; no actual logon task is created in CI.
            var result = PowerStartupManager.ReadState();
            Console.WriteLine("Task Scheduler COM query succeeded; sign-in task present: " + result.Present);
        }

        // Runs only in the disposable Windows build VM after setup. Does not
        // execute the installed application or interact with Lenovo hardware.
        static void TestInstalledStartup(string executable)
        {
            Assert(!PowerStartupManager.ReadState().Present, "Expected no existing startup task in clean CI.");
            string oldPath = Path.Combine(Path.GetDirectoryName(executable), "CI-portable-copy.exe");
            try
            {
                File.Copy(executable, oldPath);
                var portable = PowerStartupManager.SetEnabled(oldPath, true);
                Assert(PowerStartupManager.CanStartMonitoring(oldPath, portable), "Portable fixture task verifies.");
                Assert(!PowerStartupManager.IsConfiguredFor(executable, portable), "Installed app must not show legacy task as checked.");
                AssertThrows(() => PowerStartupManager.SetEnabled(executable, true), "Cannot retarget without confirmation.");
                var installed = PowerStartupManager.SetEnabled(executable, true, oldPath);
                Assert(PowerStartupManager.CanStartMonitoring(executable, installed), "Actual installed EXE passes ACL and startup task validation.");
                Assert(PowerStartupManager.TargetsPath(executable, PowerStartupManager.ReadState()), "Actual Task Scheduler action points to installed EXE.");
                Console.WriteLine("Installed startup: real task registration, protected path, confirmed migration and verification passed.");
            }
            finally
            {
                PowerStartupManager.SetEnabled(executable, false);
                if (File.Exists(oldPath)) File.Delete(oldPath);
            }
            Assert(!PowerStartupManager.ReadState().Present, "Temporary startup test task removed.");
        }

        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--test-installed-startup")
            {
                TestInstalledStartup(args[1]);
                return;
            }
            TestLayout();
            TestUsb4BootFix();
            TestNvidiaCode43();
            TestAutomaticPowerMode();
            TestPowerStartupAndTray();
            TestAppUpdateWhileMonitoring();
            TestInPlaceUpdate();
            var stores = DriverUpdate.ParseStoreVersions(
                "<p>Windows Driver Store Version 32.0.32031.5009</p><p>Windows&nbsp;Driver Store Version: <b>32.0.21045.35002</b></p>" +
                "<p>Ryzen AI NPU Driver version 32.00.20102.4480</p>");
            Assert(stores.Count == 2, "Both graphics branches should be parsed, not the NPU version.");
            var latest = Amd("26.12.1", "32.0.32031.5009", "32.0.21045.35002");
            var earlier = Amd("26.11.1", "32.0.32015.16001", "32.0.21045.26001");
            var releases = new List<AmdRelease> { latest, earlier };

            var installed = new InstalledDriver { Version = new Version("32.0.21045.35002") };
            Assert(DriverUpdate.Compare(installed, releases).Current, "Latest second branch should be current.");
            installed.Version = new Version("32.0.32015.16001");
            Assert(DriverUpdate.Compare(installed, releases).Available, "Older exact match should find an update.");
            installed.Version = new Version("32.0.99999.0");
            Assert(!DriverUpdate.Compare(installed, releases).Available, "Unknown version must not claim an update.");
            installed.Version = new Version("31.0.0.0");
            Assert(DriverUpdate.Compare(installed, releases).Potential, "Older unmatched driver should be marked possible.");
            latest.StoreVersions.Clear();
            Assert(!DriverUpdate.Compare(installed, releases).Available, "Missing notes must not claim an update.");

            int dnsAttempts = 0, dnsDelays = 0;
            var dnsFailure = new AppUpdate { DnsLookupFailed = true, Status = "DNS failed" };
            var dnsRecovered = new AppUpdate { Version = AppUpdates.CurrentVersion, Status = "Current" };
            Assert(AppUpdates.CheckWithDnsRetry(() => ++dnsAttempts == 1 ? dnsFailure : dnsRecovered, () => dnsDelays++) == dnsRecovered &&
                dnsAttempts == 2 && dnsDelays == 1, "One retry recovers an initial DNS failure.");
            dnsAttempts = dnsDelays = 0;
            Assert(AppUpdates.CheckWithDnsRetry(() => { dnsAttempts++; return dnsFailure; }, () => dnsDelays++) == dnsFailure &&
                dnsAttempts == 2 && dnsDelays == 1, "Persistent DNS failure is bounded to two attempts.");
            dnsAttempts = dnsDelays = 0;
            Assert(AppUpdates.CheckWithDnsRetry(() => { dnsAttempts++; return dnsRecovered; }, () => dnsDelays++) == dnsRecovered &&
                dnsAttempts == 1 && dnsDelays == 0, "A successful result does not retry.");
            var otherFailure = new AppUpdate { Status = "Invalid release" };
            Assert(AppUpdates.CheckWithDnsRetry(() => otherFailure, () => { throw new Exception("Other failure must not retry"); }) == otherFailure,
                "Non-DNS failures are unchanged.");
            string digest = new string('a', 64);
            string nextTag = "v" + (AppUpdates.CurrentVersion.Major + 1) + ".0.0";
            string releaseUrl = AppUpdates.ReleasesPage + "/download/" + nextTag + "/" + AppUpdates.AssetName;
            string json = "{\"tag_name\":\"" + nextTag + "\",\"assets\":[{\"name\":\"" + AppUpdates.AssetName +
                "\",\"browser_download_url\":\"" + releaseUrl + "\",\"size\":12345,\"digest\":\"sha256:" + digest + "\"}]}";
            AppUpdate update = AppUpdates.Parse(json);
            Assert(update.CanDownload && update.Size == 12345 && update.Sha256 == digest, "Verified newer app asset should be downloadable.");
            Assert(!AppUpdates.Parse(json.Replace(digest, "invalid")).CanDownload, "Missing/invalid hash must fail closed.");
            var notifiedAppVersions = new HashSet<Version>();
            Assert(!MainForm.TryMarkAppUpdateNotified(null, notifiedAppVersions), "Missing results must not notify.");
            Assert(!MainForm.TryMarkAppUpdateNotified(new AppUpdate { Status = "Offline" }, notifiedAppVersions), "Failed checks must not notify.");
            Assert(!MainForm.TryMarkAppUpdateNotified(new AppUpdate { Version = AppUpdates.CurrentVersion }, notifiedAppVersions), "Current app must not notify.");
            Assert(!MainForm.TryMarkAppUpdateNotified(new AppUpdate { Version = new Version(0, 0, 0, 0) }, notifiedAppVersions), "Older releases must not notify.");
            Assert(!MainForm.TryMarkAppUpdateNotified(AppUpdates.Parse(json.Replace("{\"tag_name\"", "{\"prerelease\":true,\"tag_name\"")), notifiedAppVersions), "Prereleases must not notify.");
            Assert(MainForm.TryMarkAppUpdateNotified(update, notifiedAppVersions), "New stable version must notify once.");
            Assert(!MainForm.TryMarkAppUpdateNotified(AppUpdates.Parse(json), notifiedAppVersions), "Repeated checks for same version must not notify.");
            var later = new AppUpdate { Version = new Version(update.Version.Major + 1, 0, 0, 0) };
            Assert(!later.CanDownload && MainForm.TryMarkAppUpdateNotified(later, notifiedAppVersions), "A newer release without an asset must notify but cannot download.");
            Assert(!MainForm.TryMarkAppUpdateNotified(update, notifiedAppVersions), "Previously notified versions remain suppressed.");

            Assert(!AppUpdates.Parse(json.Replace("github.com", "example.com")).CanDownload, "Unexpected origin must fail closed.");
            Assert(!AppUpdates.Parse("{\"tag_name\":\"#z1extreme\"}").Available, "Legacy tag must not produce an update.");
            Assert(!AppUpdates.Parse("{\"tag_name\":\"v2.0.0\",\"prerelease\":true}").Available, "Prereleases must not be offered.");
            Assert(!AppUpdates.Parse("{\"tag_name\":\"v" + AppUpdates.CurrentVersion.ToString(3) + "\"}").Available, "Same app version must not produce an update.");
            Assert(!AppUpdates.IsAssetRedirect(new Uri("http://release-assets.githubusercontent.com/file")), "HTTP must be rejected.");
            Assert(!AppUpdates.IsAssetRedirect(new Uri("https://release-assets.githubusercontent.com.example.com/file")), "Spoofed domains must be rejected.");
            Assert(AppUpdates.IsAssetRedirect(new Uri("https://release-assets.githubusercontent.com/file?signature=example")), "GitHub CDN redirect should be allowed.");
            string page = "<article class='driver-download-details'><strong>Release Date</strong><p>2026-12-16</p>" +
                "<a href='https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-dec16.exe'>Download</a></article>";
            var parsed = AmdReleases.Parse(page, new Uri(AmdReleases.CurrentPage));
            Assert(parsed.Count == 1 && parsed[0].Version == new Version("26.12.1"), "AMD release HTML parsing.");
            Assert(!AmdReleases.IsDownloadUri(new Uri("https://drivers.amd.com.example.com/drivers/whql-amd-software-adrenalin-edition-26.12.1-win11-dec16.exe")), "Reject spoofed AMD domain.");
            Console.WriteLine("Update parser, comparison and URL validation tests passed.");
        }
    }
}
