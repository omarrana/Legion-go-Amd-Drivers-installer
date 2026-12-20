using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LegionGo2Installer
{
    internal sealed class AmdRelease
    {
        internal Version Version;
        internal string Date;
        internal Uri Download;
        internal Uri Referer;
        internal List<Version> StoreVersions;

        public override string ToString()
        {
            return Version + "  -  " + Date;
        }
    }

    internal static class AmdReleases
    {
        internal const string CurrentPage = "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-rx/radeon-rx-9000-series/amd-radeon-rx-9070-xt.html";
        internal const string PreviousPage = "https://www.amd.com/en/support/downloads/previous-drivers.html/graphics/radeon-rx/radeon-rx-9000-series/amd-radeon-rx-9070-xt.html";
        const long MaximumInstallerBytes = 5L * 1024 * 1024 * 1024;
        static readonly Regex Articles = new Regex(@"<article\b[^>]*\bdriver-download-details\b[^>]*>[\s\S]*?</article\s*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(5));
        static readonly Regex Links = new Regex(@"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(5));
        static readonly Regex Filename = new Regex(@"^(?:whql-)?amd-software-adrenalin-edition-(\d+\.\d+\.\d+)-win11-[a-z0-9]+\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        static readonly Regex DatePattern = new Regex(@"Release\s+Date\s*</strong>\s*<p>\s*(\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

        internal static bool IsDownloadUri(Uri uri)
        {
            return uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
                uri.Port == 443 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 &&
                uri.Fragment.Length == 0 &&
                uri.DnsSafeHost.Equals("drivers.amd.com", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath.StartsWith("/drivers/", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath.LastIndexOf('/') == "/drivers".Length &&
                Filename.IsMatch(Path.GetFileName(uri.AbsolutePath));
        }

        internal static List<AmdRelease> Parse(string html, Uri referer)
        {
            List<AmdRelease> releases = new List<AmdRelease>();
            foreach (Match article in Articles.Matches(html))
            {
                Match date = DatePattern.Match(article.Value);
                DateTime parsedDate;
                if (!date.Success || !DateTime.TryParseExact(date.Groups[1].Value, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out parsedDate))
                    continue;
                foreach (Match link in Links.Matches(article.Value))
                {
                    Uri url;
                    if (!Uri.TryCreate(WebUtility.HtmlDecode(link.Groups[1].Value), UriKind.Absolute, out url) ||
                        !IsDownloadUri(url)) continue;
                    Match name = Filename.Match(Path.GetFileName(url.AbsolutePath));
                    Version version;
                    if (!Version.TryParse(name.Groups[1].Value, out version)) continue;
                    releases.Add(new AmdRelease { Version = version, Date = date.Groups[1].Value,
                        Download = url, Referer = referer });
                }
            }
            return releases;
        }

        internal static List<AmdRelease> Load()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            List<AmdRelease> releases = new List<AmdRelease>();
            foreach (string page in new[] { CurrentPage, PreviousPage })
            {
                try
                {
                    Uri uri = new Uri(page);
                    using (HttpWebResponse response = Request(uri, null, false))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                            throw new IOException("AMD release page returned HTTP " + (int)response.StatusCode + ".");
                        using (Stream stream = response.GetResponseStream())
                        using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                        {
                            char[] buffer = new char[8192];
                            StringBuilder html = new StringBuilder();
                            int count;
                            while ((count = reader.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                if (html.Length + count > 5 * 1024 * 1024)
                                    throw new InvalidDataException("AMD release page is unexpectedly large.");
                                html.Append(buffer, 0, count);
                            }
                            List<AmdRelease> parsed = Parse(html.ToString(), uri);
                            if (parsed.Count == 0)
                                throw new InvalidDataException("No full Windows 11 installers found on an AMD release page. Its format may have changed.");
                            releases.AddRange(parsed);
                        }
                    }
                }
                catch
                {
                    if (page == CurrentPage) throw;
                    // The current page is enough for the newest release; older releases are optional.
                }
            }
            return releases.OrderByDescending(r => r.Version).GroupBy(r => r.Version)
                .Select(g => g.First()).Take(5).ToList();
        }

        static HttpWebResponse Request(Uri uri, Uri referer, bool download)
        {
            if (download ? !IsDownloadUri(uri) :
                (uri.AbsoluteUri != CurrentPage && uri.AbsoluteUri != PreviousPage))
                throw new InvalidDataException("Unexpected AMD URL: " + uri);
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect = false;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 60000;
            request.UserAgent = "AMDHandheldDriverInstaller/1.0";
            if (referer != null) request.Referer = referer.AbsoluteUri;
            return (HttpWebResponse)request.GetResponse();
        }

        internal static void Download(AmdRelease release, string destination, Action<long, long> progress, Action verifying)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            if (!IsDownloadUri(release.Download) ||
                (release.Referer.AbsoluteUri != CurrentPage && release.Referer.AbsoluteUri != PreviousPage))
                throw new InvalidDataException("The selected download is not from the approved AMD pages.");
            string path = Path.GetFullPath(destination);
            if (File.Exists(path)) throw new IOException("The destination already exists. Choose a new filename.");
            string temp = path + ".partial-" + Guid.NewGuid().ToString("N");
            bool ownsTemp = false;
            try
            {
                Uri current = release.Download;
                HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool complete = false;
                for (int hop = 0; hop < 6; hop++)
                {
                    if (!IsDownloadUri(current) ||
                        !Path.GetFileName(current.AbsolutePath).Equals(Path.GetFileName(release.Download.AbsolutePath), StringComparison.OrdinalIgnoreCase) ||
                        !visited.Add(current.AbsoluteUri))
                        throw new InvalidDataException("AMD download redirected to an unexpected location.");
                    using (HttpWebResponse response = Request(current, release.Referer, true))
                    {
                        int code = (int)response.StatusCode;
                        if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                        {
                            string location = response.Headers[HttpResponseHeader.Location];
                            if (String.IsNullOrEmpty(location))
                                throw new InvalidDataException("AMD download redirect has no destination.");
                            current = new Uri(current, location);
                            continue;
                        }
                        if (response.StatusCode != HttpStatusCode.OK ||
                            response.ContentType.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0)
                            throw new InvalidDataException("AMD did not return an installer file.");
                        long total = response.ContentLength;
                        if (total > MaximumInstallerBytes || total == 0)
                            throw new InvalidDataException("The download size is invalid.");
                        long copied = 0;
                        using (Stream source = response.GetResponseStream())
                        using (FileStream output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            ownsTemp = true;
                            byte[] buffer = new byte[1024 * 1024];
                            int count;
                            while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                copied = checked(copied + count);
                                if (copied > MaximumInstallerBytes || (total >= 0 && copied > total))
                                    throw new InvalidDataException("AMD download exceeded its expected size.");
                                output.Write(buffer, 0, count);
                                progress(copied, total);
                            }
                        }
                        if (copied == 0 || (total >= 0 && copied != total))
                            throw new InvalidDataException("AMD download was incomplete.");
                        complete = true;
                        break;
                    }
                }
                if (!complete) throw new InvalidDataException("Too many AMD download redirects.");
                VerifyAmdSignature(temp, verifying);
                File.Move(temp, path);
            }
            finally
            {
                if (ownsTemp && File.Exists(temp)) File.Delete(temp);
            }
        }

        internal static void VerifyAmdSignature(string path, Action verifying)
        {
            verifying();
            IntPtr file = IntPtr.Zero;
            try
            {
                WinTrustFile info = new WinTrustFile(path);
                file = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinTrustFile)));
                Marshal.StructureToPtr(info, file, false);
                WinTrustData data = new WinTrustData(file);
                Guid action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                int status = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                if (status != 0)
                    throw new InvalidDataException("Windows rejected the downloaded installer's signature (0x" + unchecked((uint)status).ToString("X8") + ").");
                using (X509Certificate signer = X509Certificate.CreateFromSignedFile(path))
                    if (signer.Subject.IndexOf("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new InvalidDataException("The downloaded installer is not signed by AMD.");
            }
            finally
            {
                if (file != IntPtr.Zero)
                {
                    Marshal.DestroyStructure(file, typeof(WinTrustFile));
                    Marshal.FreeHGlobal(file);
                }
            }
        }

        [DllImport("wintrust.dll", ExactSpelling = true, PreserveSig = true)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WinTrustData data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WinTrustFile
        {
            public uint Size;
            public string Path;
            public IntPtr File, Subject;
            public WinTrustFile(string path)
            {
                Size = (uint)Marshal.SizeOf(typeof(WinTrustFile));
                Path = path;
                File = Subject = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WinTrustData
        {
            public uint Size;
            public IntPtr Policy, Client;
            public uint Ui, Revocation, Union;
            public IntPtr File;
            public uint State;
            public IntPtr StateData;
            public string Url;
            public uint ProviderFlags, UiContext;
            public IntPtr SignatureSettings;
            public WinTrustData(IntPtr file)
            {
                Size = (uint)Marshal.SizeOf(typeof(WinTrustData));
                Policy = Client = IntPtr.Zero;
                Ui = 2; Revocation = 0; Union = 1; File = file;
                State = 0; StateData = IntPtr.Zero; Url = null;
                ProviderFlags = 0x10; UiContext = 0; SignatureSettings = IntPtr.Zero;
            }
        }
    }

    internal sealed class AmdReleasePicker : Form
    {
        readonly ComboBox releases = new ComboBox();
        readonly Label status = new Label();
        readonly Button download = new Button();
        readonly Button refresh = new Button();
        bool busy;
        internal string DownloadedFile { get; private set; }

        internal AmdReleasePicker(List<AmdRelease> cached = null)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "AMD driver releases";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(800, 390);
            MinimumSize = new Size(520, 285);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = UI.Bg;
            ForeColor = UI.Fg;

            var surface = new ScaledSurface(this, 800, 390);
            Panel root = surface.Canvas;
            surface.Label(root, "AMD driver releases", 24, 15, 752, 51, 35, UI.Fg, true);
            surface.Label(root, "Recent Windows 11 installers from AMD. Handheld compatibility may vary.",
                24, 69, 752, 57, 21, UI.Muted, false);
            Card content = surface.Box(root, 24, 135, 752, 161);
            surface.Label(content, "SELECT VERSION", 18, 9, 714, 34, 20, UI.Accent2, true);
            ScaledSurface.StyleCombo(releases);
            surface.Put(content, releases, 18, 50, 515, 57, 24, true);
            refresh.Text = "Refresh";
            refresh.BackColor = UI.Btn2;
            refresh.ForeColor = UI.Fg;
            refresh.FlatStyle = FlatStyle.Flat;
            refresh.FlatAppearance.BorderSize = 0;
            refresh.UseVisualStyleBackColor = false;
            refresh.Cursor = Cursors.Hand;
            surface.Put(content, refresh, 545, 50, 188, 57, 22, true);
            refresh.Click += async delegate { await LoadAsync(); };
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoEllipsis = true;
            status.ForeColor = UI.Fg;
            surface.Put(content, status, 18, 112, 715, 41, 20);
            download.Text = "Download";
            download.BackColor = UI.Accent;
            download.ForeColor = Color.White;
            download.FlatStyle = FlatStyle.Flat;
            download.FlatAppearance.BorderSize = 0;
            download.UseVisualStyleBackColor = false;
            download.Cursor = Cursors.Hand;
            surface.Put(root, download, 472, 314, 304, 60, 25, true);
            download.Click += async delegate { await DownloadAsync(); };
            surface.Label(root, "AMD signature verification enabled", 24, 315, 430, 59, 19, UI.Muted, false);
            surface.ApplyLayout();
            SetBusy(false);
            Load += delegate
            {
                Rectangle area = Screen.FromControl(Owner ?? this).WorkingArea;
                float scale = Owner == null ? 1f : Math.Max(0.65f, Math.Min(1.65f, Owner.ClientSize.Width / 1440f));
                scale = Math.Min(scale, Math.Min((area.Width - 48) / 800f, (area.Height - 90) / 390f));
                ClientSize = new Size((int)(800 * scale), (int)(390 * scale));
                surface.ApplyLayout();
            };
            Shown += async delegate
            {
                if (cached != null && cached.Count > 0) ShowReleases(cached);
                else await LoadAsync();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (busy) { e.Cancel = true; status.Text = "Please wait for the current operation to finish."; }
            };
        }

        void SetBusy(bool value)
        {
            busy = value;
            refresh.Enabled = !value;
            releases.Enabled = !value;
            download.Enabled = !value && releases.Items.Count > 0;
        }

        async Task LoadAsync()
        {
            SetBusy(true);
            releases.Items.Clear();
            status.Text = "Checking AMD's release pages...";
            try
            {
                List<AmdRelease> items = await Task.Run(() => AmdReleases.Load());
                ShowReleases(items);
            }
            catch (Exception error)
            {
                status.Text = "Could not load releases. Manual selection is still available.";
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { SetBusy(false); }
        }

        void ShowReleases(List<AmdRelease> items)
        {
            releases.Items.Clear();
            foreach (AmdRelease item in items) releases.Items.Add(item);
            if (releases.Items.Count > 0) releases.SelectedIndex = 0;
            status.Text = "Choose a version to download.";
            SetBusy(false);
        }

        async Task DownloadAsync()
        {
            AmdRelease release = releases.SelectedItem as AmdRelease;
            if (release == null) return;
            string target;
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Save AMD installer";
                dialog.InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                dialog.FileName = Path.GetFileName(release.Download.AbsolutePath);
                dialog.Filter = "AMD installer (*.exe)|*.exe";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                target = dialog.FileName;
            }
            SetBusy(true);
            status.Text = "Downloading AMD installer...";
            IProgress<string> progress = new Progress<string>(message => status.Text = message);
            try
            {
                await Task.Run(() => AmdReleases.Download(release, target,
                    (copied, total) => progress.Report(total > 0
                        ? String.Format("Downloading: {0:F0} / {1:F0} MiB", copied / 1048576.0, total / 1048576.0)
                        : String.Format("Downloading: {0:F0} MiB", copied / 1048576.0)),
                    () => progress.Report("Download complete. Verifying AMD signature...")));
                DownloadedFile = target;
                DialogResult = DialogResult.OK;
                busy = false;
                Close();
            }
            catch (Exception error)
            {
                status.Text = "Download failed. You can still select a file manually.";
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { SetBusy(false); }
        }
    }
}
