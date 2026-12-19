using System;
using System.Collections.Generic;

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

        static void Main()
        {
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

            string digest = new string('a', 64);
            string nextTag = "v" + (AppUpdates.CurrentVersion.Major + 1) + ".0.0";
            string releaseUrl = AppUpdates.ReleasesPage + "/download/" + nextTag + "/" + AppUpdates.AssetName;
            string json = "{\"tag_name\":\"" + nextTag + "\",\"assets\":[{\"name\":\"" + AppUpdates.AssetName +
                "\",\"browser_download_url\":\"" + releaseUrl + "\",\"size\":12345,\"digest\":\"sha256:" + digest + "\"}]}";
            AppUpdate update = AppUpdates.Parse(json);
            Assert(update.CanDownload && update.Size == 12345 && update.Sha256 == digest, "Verified newer app asset should be downloadable.");
            Assert(!AppUpdates.Parse(json.Replace(digest, "invalid")).CanDownload, "Missing/invalid hash must fail closed.");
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
