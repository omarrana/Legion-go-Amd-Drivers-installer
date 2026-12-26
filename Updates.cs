using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LegionGo2Installer
{
    internal sealed class InstalledDriver
    {
        internal Version Version;
        internal string Provider;
        internal string Description;
        internal bool IsAmd { get { return Provider != null && (Provider.IndexOf("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) >= 0 || Provider.Equals("AMD", StringComparison.OrdinalIgnoreCase)); } }

        internal static InstalledDriver Read(bool go2)
        {
            // Present devices only; the signed-driver table alone may contain disconnected GPUs.
            var ids = new List<string>();
            using (var search = new ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass='Display' AND Present=True"))
            using (var devices = search.Get())
                foreach (ManagementObject device in devices)
                    using (device)
                    {
                        string id = Convert.ToString(device["PNPDeviceID"]);
                        string prefix = go2 ? @"PCI\VEN_1002&DEV_150E&SUBSYS_381C17AA&REV_C5" : @"PCI\VEN_1002&DEV_";
                        if (id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ids.Add(id);
                    }

            if (ids.Count != 1)
                return new InstalledDriver { Description = ids.Count == 0 ? "No matching present AMD GPU" : "Multiple matching GPUs; cannot select a driver" };

            using (var search = new ManagementObjectSearcher("SELECT DeviceID, DriverVersion, DriverProviderName FROM Win32_PnPSignedDriver WHERE DeviceClass='DISPLAY'"))
            using (var drivers = search.Get())
                foreach (ManagementObject driver in drivers)
                    using (driver)
                    {
                        if (!ids[0].Equals(Convert.ToString(driver["DeviceID"]), StringComparison.OrdinalIgnoreCase)) continue;
                        Version version;
                        if (!Version.TryParse(Convert.ToString(driver["DriverVersion"]), out version) || version.Revision < 0)
                            break;
                        return new InstalledDriver { Version = version, Provider = Convert.ToString(driver["DriverProviderName"]),
                            Description = version + " (" + Convert.ToString(driver["DriverProviderName"]) + ")" };
                    }
            return new InstalledDriver { Description = "No bound driver version detected" };
        }
    }

    internal sealed class DriverUpdate
    {
        internal InstalledDriver Installed;
        internal List<AmdRelease> Releases;
        internal string Status;
        internal Version MatchedRelease;
        internal bool Available;
        internal bool Potential;
        internal bool Current;

        internal static DriverUpdate Check(InstalledDriver installed)
        {
            List<AmdRelease> releases;
            try { releases = AmdReleases.Load(); }
            catch (Exception ex) { return new DriverUpdate { Installed = installed, Status = "AMD check failed: " + ex.Message }; }
            var result = new DriverUpdate { Installed = installed, Releases = releases };
            if (releases.Count == 0) { result.Status = "No AMD releases found."; return result; }
            if (installed.Version == null || !installed.IsAmd)
            {
                result.Status = "No AMD driver version to compare. A release can be downloaded.";
                return result;
            }

            // One Adrenalin release can publish several driver store versions. Only
            // an exact mapping to release notes is evidence of an installed release.
            try
            {
                releases[0].StoreVersions = ReadNotes(releases[0].Version);
                if (releases[0].StoreVersions.Contains(installed.Version))
                    return Compare(installed, releases);

                // Look for an exact match to an earlier release; don't compare the two
                // unrelated version schemes or guess based on a different GPU branch.
                Parallel.ForEach(releases.Skip(1), release =>
                {
                    try { release.StoreVersions = ReadNotes(release.Version); }
                    catch { /* Older notes are optional; unknown != up to date. */ }
                });
                return Compare(installed, releases);
            }
            catch (Exception ex)
            {
                result.Status = "Driver comparison unavailable: " + ex.Message;
                return result;
            }
        }

        internal static DriverUpdate Compare(InstalledDriver installed, List<AmdRelease> releases)
        {
            var result = new DriverUpdate { Installed = installed, Releases = releases };
            if (releases.Count == 0 || releases[0].StoreVersions == null || releases[0].StoreVersions.Count == 0)
            {
                result.Status = "Latest release notes unavailable; cannot compare.";
                return result;
            }
            AmdRelease match = releases.FirstOrDefault(r => r.StoreVersions != null && r.StoreVersions.Contains(installed.Version));
            if (match == null)
            {
                result.Potential = installed.Version != null && releases[0].StoreVersions.All(v => v > installed.Version);
                result.Status = result.Potential
                    ? "Possible update: newer driver-store versions listed; installed release not matched."
                    : "Installed driver does not match the recent release notes (OEM/other build possible).";
                return result;
            }
            result.MatchedRelease = match.Version;
            result.Current = match.Version == releases[0].Version;
            result.Available = match.Version < releases[0].Version;
            result.Status = result.Current ? "Installed driver matches the latest release notes."
                : "Newer Adrenalin release available. Handheld compatibility is not guaranteed.";
            return result;
        }

        internal static List<Version> ParseStoreVersions(string html)
        {
            string text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", " ", RegexOptions.None, TimeSpan.FromSeconds(3)));
            var versions = new List<Version>();
            foreach (Match m in Regex.Matches(text, @"Windows\s+Driver\s+Store\s+Version\s*:?\s*(\d+\.\d+\.\d+\.\d+)\b",
                RegexOptions.IgnoreCase, TimeSpan.FromSeconds(3)))
            {
                Version v;
                if (Version.TryParse(m.Groups[1].Value, out v) && !versions.Contains(v)) versions.Add(v);
            }
            return versions;
        }

        static List<Version> ReadNotes(Version version)
        {
            Uri url = new Uri("https://www.amd.com/en/resources/support-articles/release-notes/RN-RAD-WIN-" +
                version.ToString(3).Replace('.', '-') + ".html");
            List<Version> numbers = ParseStoreVersions(UpdateHttp.ReadText(url, false));
            if (numbers.Count == 0) throw new InvalidDataException("No Windows driver-store version in AMD release notes.");
            return numbers;
        }
    }

    internal static class UpdateHttp
    {
        internal static HttpWebResponse Get(Uri url, bool github)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect = false;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 30000;
            req.UserAgent = "LegionGoDriverInstaller/" + AppUpdates.CurrentVersion.ToString(3);
            if (github && url.Host == "api.github.com")
            {
                req.Accept = "application/vnd.github+json";
                req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            }
            return (HttpWebResponse)req.GetResponse();
        }

        internal static string ReadText(Uri url, bool github)
        {
            using (var response = Get(url, github))
            {
                if (response.StatusCode != HttpStatusCode.OK) throw new IOException("Unexpected HTTP " + (int)response.StatusCode);
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    var buffer = new char[8192];
                    var text = new StringBuilder();
                    int count;
                    while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (text.Length + count > 5 * 1024 * 1024) throw new InvalidDataException("Response too large.");
                        text.Append(buffer, 0, count);
                    }
                    return text.ToString();
                }
            }
        }
    }

    internal sealed class GitHubRelease
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public GitHubAsset[] assets { get; set; }
    }

    internal sealed class GitHubAsset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
        public long size { get; set; }
    }

    internal sealed class AppUpdate
    {
        internal Version Version;
        internal Uri Download;
        internal string Sha256;
        internal long Size;
        internal string Status;
        internal bool DnsLookupFailed;
        internal bool Available { get { return Version != null && Version > AppUpdates.CurrentVersion; } }
        internal bool CanDownload { get { return Available && Download != null && Sha256 != null; } }
    }

    internal static class AppUpdates
    {
        internal const string Repo = "omarrana/Legion-go-Amd-Drivers-installer";
        internal const string AssetName = "LegionGo2-Installer.exe";
        internal const string ReleasesPage = "https://github.com/" + Repo + "/releases";
        internal static readonly Version CurrentVersion = Assembly.GetExecutingAssembly().GetName().Version;
        const long MaximumBytes = 100L * 1024 * 1024;

        internal static AppUpdate Check()
        {
            try
            {
                string json = UpdateHttp.ReadText(new Uri("https://api.github.com/repos/" + Repo + "/releases/latest"), true);
                return Parse(json);
            }
            catch (WebException ex)
            {
                using (var response = ex.Response as HttpWebResponse)
                    if (response != null && response.StatusCode == HttpStatusCode.NotFound)
                        return new AppUpdate { Status = "No stable GitHub release found." };
                bool dns = ex.Status == WebExceptionStatus.NameResolutionFailure ||
                    ex.Status == WebExceptionStatus.ProxyNameResolutionFailure;
                return new AppUpdate { DnsLookupFailed = dns, Status = dns
                    ? "GitHub update server could not be resolved. Check your internet connection and select Check updates again."
                    : "GitHub check failed: " + ex.Message };
            }
            catch (Exception ex) { return new AppUpdate { Status = "GitHub check failed: " + ex.Message }; }
        }

        // Wi-Fi/DNS may not be ready immediately at Windows sign-in. Retry once
        // on a lookup failure only; do not retry an invalid or unverified release.
        internal static AppUpdate CheckWithDnsRetry(Func<AppUpdate> check, Action delay)
        {
            AppUpdate first = check();
            if (first == null || !first.DnsLookupFailed) return first;
            delay();
            return check();
        }

        internal static AppUpdate Parse(string json)
        {
            var release = new JavaScriptSerializer { MaxJsonLength = 5 * 1024 * 1024 }.Deserialize<GitHubRelease>(json);
            Version v;
            if (release == null || release.draft || release.prerelease ||
                !Regex.IsMatch(release.tag_name ?? "", @"^v\d+\.\d+\.\d+$") ||
                !Version.TryParse(release.tag_name.Substring(1) + ".0", out v))
                return new AppUpdate { Status = "No versioned stable release yet (requires vMAJOR.MINOR.PATCH)." };

            var result = new AppUpdate { Version = v };
            if (!result.Available)
            {
                result.Status = v == CurrentVersion ? "App is up to date." : "This app is newer than the latest published release.";
                return result;
            }

            string expected = ReleasesPage + "/download/" + release.tag_name + "/" + AssetName;
            GitHubAsset asset = (release.assets ?? new GitHubAsset[0]).FirstOrDefault(a => a != null &&
                a.name == AssetName && a.browser_download_url == expected &&
                a.size > 0 && a.size <= MaximumBytes &&
                Regex.IsMatch(a.digest ?? "", @"^sha256:[0-9a-fA-F]{64}$"));
            if (asset == null)
            {
                result.Status = "Update available; verified EXE not listed. See GitHub Releases.";
                return result;
            }
            result.Download = new Uri(expected);
            result.Sha256 = asset.digest.Substring(7);
            result.Size = asset.size;
            result.Status = "App update available.";
            return result;
        }

        internal static bool IsAssetRedirect(Uri url)
        {
            return url != null && url.IsAbsoluteUri && url.Scheme == "https" && url.Port == 443 &&
                url.UserInfo.Length == 0 && url.Fragment.Length == 0 &&
                (url.Host == "release-assets.githubusercontent.com" || url.Host == "objects.githubusercontent.com");
        }

        // A portable executable may be renamed by Windows while mapped into a process.
        // If the filesystem or security software denies the rename, stop; never force it.
        const string BackupSuffix = ".update-backup";
        internal const string AssemblyIdentity = "LegionGo2-Installer";

        static string BackupPath(string executable) { return executable + BackupSuffix; }

        static void RequireRegularFile(string path)
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new IOException("Application updates require regular local files.");
        }

        static void ValidateExecutableLocation(string executable)
        {
            if (!string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Application updates require a Windows executable.");
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (executable.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Save the application to a permanent folder before updating.");
            var drive = new DriveInfo(Path.GetPathRoot(executable));
            if (drive.DriveType != DriveType.Fixed || !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                throw new IOException("In-place updates require a local NTFS drive. Use the official release for manual replacement.");
            for (DirectoryInfo d = new DirectoryInfo(Path.GetDirectoryName(executable)); d != null; d = d.Parent)
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("In-place updates are not supported in redirected or linked folders.");
            RequireRegularFile(executable);
        }

        internal static string CreateStagingPath(string executable)
        {
            string target = Path.GetFullPath(executable);
            ValidateExecutableLocation(target);
            if (File.Exists(BackupPath(target)) || Directory.Exists(BackupPath(target)))
                throw new IOException("A previous update backup is still present. Check the Activity log and recover or remove it before updating again.");
            return target + ".update-" + Guid.NewGuid().ToString("N") + ".exe";
        }

        internal static void VerifyFile(string path, AppUpdate update, string expectedAssembly)
        {
            if (update == null || !update.CanDownload || update.Size <= 0 ||
                update.Size > MaximumBytes || !Regex.IsMatch(update.Sha256 ?? "", @"^[0-9a-fA-F]{64}$"))
                throw new InvalidDataException("Invalid GitHub release.");
            RequireRegularFile(path);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (file.Length != update.Size) throw new InvalidDataException("Update file size did not match GitHub.");
                string hash;
                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                if (!hash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Update SHA-256 verification failed.");
                var assembly = AssemblyName.GetAssemblyName(path);
                if (!string.Equals(assembly.Name, expectedAssembly, StringComparison.Ordinal) ||
                    assembly.Version != update.Version ||
                    assembly.ProcessorArchitecture != ProcessorArchitecture.Amd64)
                    throw new InvalidDataException("Update executable identity, architecture or version did not match the release.");
            }
        }

        // Documented Windows Attachment Manager interface. No security setting or trust decision is changed.
        [ComImport, Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAttachmentExecute
        {
            void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetClientGuid(ref Guid guid);
            void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void SetSource([MarshalAs(UnmanagedType.LPWStr)] string source);
            void SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string referrer);
            [PreserveSig] int CheckPolicy();
            void Prompt(IntPtr parent, int prompt, out int action);
            void Save();
            void Execute(IntPtr parent, [MarshalAs(UnmanagedType.LPWStr)] string verb, out IntPtr process);
            void SaveWithUI(IntPtr parent);
            void ClearClientState();
        }

        internal static void CheckDownloadedAttachment(AppUpdate update, string stage, IntPtr owner)
        {
            VerifyFile(stage, update, AssemblyIdentity);
            object service = null;
            try
            {
                service = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("4125DD96-E03A-4103-8F70-E0597D803B9C"), true));
                var attachment = (IAttachmentExecute)service;
                attachment.SetClientTitle("Legion Go Control Center update");
                attachment.SetLocalPath(stage);
                attachment.SetSource(update.Download.AbsoluteUri);
                attachment.SetReferrer(ReleasesPage);
                int policy = attachment.CheckPolicy();
                if (policy == 1) // S_FALSE: Windows requires a prompt.
                {
                    int action;
                    attachment.Prompt(owner, 1, out action); // ATTACHMENT_PROMPT_SAVE
                    if (action != 1) throw new OperationCanceledException("Windows attachment confirmation was cancelled.");
                }
                else if (policy != 0)
                    throw new IOException("Windows attachment policy blocked this update.");
                // Save may invoke security scanners, attach provenance, or quarantine the file.
                attachment.SaveWithUI(owner);
            }
            finally
            {
                if (service != null && Marshal.IsComObject(service)) Marshal.ReleaseComObject(service);
            }
            VerifyFile(stage, update, AssemblyIdentity);
        }

        internal static void MoveUpdateIntoPlace(string executable, string stage)
        {
            string target = Path.GetFullPath(executable);
            string candidate = Path.GetFullPath(stage);
            string backup = BackupPath(target);
            if (!string.Equals(Path.GetDirectoryName(target), Path.GetDirectoryName(candidate), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(target, candidate, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(backup, candidate, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Update staging must be a separate file beside the current application.");
            RequireRegularFile(target);
            RequireRegularFile(candidate);
            // File.Move does not overwrite existing files; a previous backup is never overwritten.
            File.Move(target, backup);
            try
            {
                File.Move(candidate, target);
            }
            catch (Exception ex)
            {
                try { File.Move(backup, target); }
                catch (Exception restore)
                {
                    throw new IOException("Update failed and the original could not be moved back. Previous file: " + backup,
                        new AggregateException(ex, restore));
                }
                throw;
            }
        }

        internal static void InstallInPlace(AppUpdate update, string executable, string stage)
        {
            string target = Path.GetFullPath(executable);
            ValidateExecutableLocation(target);
            var original = AssemblyName.GetAssemblyName(target);
            if (original.Name != AssemblyIdentity || original.Version != CurrentVersion)
                throw new InvalidDataException("The current executable no longer matches the running application.");
            VerifyFile(stage, update, AssemblyIdentity);
            MoveUpdateIntoPlace(target, stage);
        }

        internal static void RestartInstalled(AppUpdate update, string executable)
        {
            string target = Path.GetFullPath(executable);
            ValidateExecutableLocation(target);
            // Keep a read handle open while checking and launching so the candidate cannot be
            // overwritten or renamed between verification and the normal Windows shell launch.
            using (var readLock = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                VerifyFile(target, update, AssemblyIdentity);
                using (var process = Process.Start(new ProcessStartInfo(target) {
                    UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(target)
                })) { }
            }
        }

        internal static string CleanupPrevious(string executable)
        {
            string target = Path.GetFullPath(executable);
            string backup = BackupPath(target);
            if (!File.Exists(backup)) return null;
            try
            {
                ValidateExecutableLocation(target);
                RequireRegularFile(backup);
                var old = AssemblyName.GetAssemblyName(backup);
                if (old.Name != AssemblyIdentity || old.Version >= CurrentVersion)
                    return "An unrecognized update backup was left untouched: " + backup;
                // The old process might still be exiting after transferring the UI.
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    try { File.Delete(backup); return null; }
                    catch (IOException) { if (attempt == 11) throw; Thread.Sleep(250); }
                }
            }
            catch (Exception ex) { return "Previous update backup retained: " + backup + " (" + ex.Message + ")"; }
            return "Previous update backup retained: " + backup;
        }

        internal static void Download(AppUpdate update, string destination, Action<long, long> progress)
        {
            if (update == null || !update.CanDownload || update.Size <= 0 || update.Size > MaximumBytes)
                throw new InvalidDataException("Invalid GitHub release asset.");
            string expected = ReleasesPage + "/download/v" + update.Version.ToString(3) + "/" + AssetName;
            if (!update.CanDownload || update.Download.AbsoluteUri != expected)
                throw new InvalidDataException("Invalid GitHub release asset.");
            string path = Path.GetFullPath(destination);
            if (File.Exists(path)) throw new IOException("The destination already exists. Choose a new filename.");
            string temp = path + ".partial-" + Guid.NewGuid().ToString("N");
            bool ownsTemp = false;
            try
            {
                Uri current = update.Download;
                for (int hop = 0; hop < 6; hop++)
                {
                    using (var response = UpdateHttp.Get(current, true))
                    {
                        int code = (int)response.StatusCode;
                        if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                        {
                            string location = response.Headers[HttpResponseHeader.Location];
                            Uri next;
                            if (!Uri.TryCreate(current, location, out next) || !IsAssetRedirect(next))
                                throw new InvalidDataException("Unexpected GitHub download redirect.");
                            current = next;
                            continue;
                        }
                        if (response.StatusCode != HttpStatusCode.OK ||
                            (response.ContentLength >= 0 && response.ContentLength != update.Size))
                            throw new InvalidDataException("Unexpected asset response.");
                        long copied = 0;
                        using (Stream source = response.GetResponseStream())
                        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            ownsTemp = true;
                            var buffer = new byte[65536];
                            int n;
                            while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                copied += n;
                                if (copied > update.Size) throw new InvalidDataException("Asset exceeded expected size.");
                                output.Write(buffer, 0, n);
                                progress(copied, update.Size);
                            }
                        }
                        if (copied != update.Size) throw new InvalidDataException("Incomplete app download.");
                        string hash;
                        using (var sha = SHA256.Create())
                        using (var file = File.OpenRead(temp))
                            hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                        if (!hash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("GitHub asset SHA-256 verification failed.");
                        File.Move(temp, path);
                        return;
                    }
                }
                throw new InvalidDataException("Too many GitHub asset redirects.");
            }
            finally
            {
                if (ownsTemp && File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
