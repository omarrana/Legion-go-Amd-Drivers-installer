using System;
using System.Drawing;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LegionGoDisplayFix
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (Array.Exists(args, a => a == "--self-test"))
                return AdapterMatcher.SelfTest() ? 0 : 1;
            bool first;
            using (var mutex = new Mutex(true, @"Local\LegionGoEGPUDisplayFix.v1", out first))
            {
                if (!first) return 0;
                bool always = Array.Exists(args, a =>
                    string.Equals(a, "--always", StringComparison.OrdinalIgnoreCase));
                using (var context = new OverlayContext(always))
                    Application.Run(context);
                mutex.ReleaseMutex();
            }
            return 0;
        }
    }

    internal static class AdapterMatcher
    {
        internal static bool IsRadeonRx(string name, string hardwareId)
        {
            return !string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(hardwareId)
                && hardwareId.IndexOf("VEN_1002", StringComparison.OrdinalIgnoreCase) >= 0
                && name.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool SelfTest()
        {
            return IsRadeonRx("AMD Radeon RX 9070 XT", @"PCI\VEN_1002&DEV_7550")
                && IsRadeonRx("AMD Radeon RX 7800 XT", @"PCI\VEN_1002&DEV_747E")
                && !IsRadeonRx("AMD Radeon 890M", @"PCI\VEN_1002&DEV_150E")
                && !IsRadeonRx("NVIDIA GeForce RTX 5080", @"PCI\VEN_10DE&DEV_2C02")
                && !IsRadeonRx(null, null)
                && !IsRadeonRx("AMD Radeon RX 9070 XT", @"PCI\VEN_10DE&DEV_2C02");
        }
    }

    // Only the tested window parameters are used. No hooks or game injection.
    internal sealed class OverlayForm : Form
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, uint flags);

        internal OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Opacity = 0.01;
            Size = new Size(1, 1);
            Location = new Point(10, 10);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        internal void KeepOnTop()
        {
            // HWND_TOPMOST; SWP_NOACTIVATE | SWP_SHOWWINDOW
            SetWindowPos(Handle, new IntPtr(-1), 10, 10, 1, 1, 0x0050);
        }
    }

    internal sealed class OverlayContext : ApplicationContext
    {
        private readonly bool always;
        private readonly OverlayForm overlay;
        private readonly System.Windows.Forms.Timer displayTimer;
        private readonly System.Threading.Timer deviceTimer;
        private volatile bool detected;
        private int scanning;
        private volatile bool stopping;

        internal OverlayContext(bool always)
        {
            this.always = always;
            overlay = new OverlayForm();
            displayTimer = new System.Windows.Forms.Timer();
            displayTimer.Interval = 100;
            displayTimer.Tick += UpdateOverlay;
            displayTimer.Start();

            // Device detection is asynchronous so it cannot block the display timer.
            // RX-branded AMD adapters are treated as the eGPU on a Legion Go.
            if (!always)
                deviceTimer = new System.Threading.Timer(Scan, null, 0, 5000);
        }

        private void UpdateOverlay(object sender, EventArgs e)
        {
            if (always || detected)
            {
                if (!overlay.Visible) overlay.Show();
                overlay.KeepOnTop();
            }
            else if (overlay.Visible)
                overlay.Hide();
        }

        private void Scan(object state)
        {
            if (stopping || Interlocked.Exchange(ref scanning, 1) != 0) return;
            try
            {
                bool found = false;
                using (var search = new ManagementObjectSearcher(
                    "SELECT Name, PNPDeviceID, ConfigManagerErrorCode FROM Win32_VideoController"))
                using (var devices = search.Get())
                {
                    foreach (ManagementObject adapter in devices)
                    {
                        using (adapter)
                        {
                            string name = Convert.ToString(adapter["Name"]);
                            string id = Convert.ToString(adapter["PNPDeviceID"]);
                            object error = adapter["ConfigManagerErrorCode"];
                            if (error == null || Convert.ToUInt32(error) != 0) continue;
                            if (AdapterMatcher.IsRadeonRx(name, id))
                            {
                                found = true;
                                break;
                            }
                        }
                    }
                }
                detected = found;
            }
            catch (Exception)
            {
                // A failed WMI query is not proof of disconnection: preserve last result.
                // Always-on mode is available if automatic identification fails.
            }
            finally
            {
                Interlocked.Exchange(ref scanning, 0);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                stopping = true;
                if (deviceTimer != null) deviceTimer.Dispose();
                displayTimer.Stop();
                displayTimer.Dispose();
                overlay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
