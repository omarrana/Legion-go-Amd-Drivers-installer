using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Timer = System.Windows.Forms.Timer;
using System.Windows.Forms;

namespace LegionGo2Installer
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            AppUpdate restart = null;
            string restartPath = null;
            using (Mutex m = new Mutex(true, "LegionGo2DriverInstaller.GUI", out created))
            {
                if (!created)
                {
                    // A sign-in trigger should not interrupt an already running instance.
                    if (!(args.Length == 1 && args[0] == PowerStartupManager.Argument))
                        MessageBox.Show("Control Center is already running. If the window is hidden, open it from the Windows system tray.",
                            "Legion Go Control Center", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);

                    bool admin = false;
                    try
                    {
                        admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
                    }
                    catch { }
                    if (!admin)
                    {
                        MessageBox.Show("This tool needs administrator rights. Right-click the exe and choose \"Run as administrator\".",
                            "Legion Go Control Center", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    using (var form = new MainForm(args.Length == 1 && args[0] == PowerStartupManager.Argument))
                    {
                        Application.Run(form);
                        restart = form.PendingAppRestart;
                        restartPath = form.PendingAppRestartPath;
                    }
                }
                finally { m.ReleaseMutex(); }
            }

            // Relaunch only after the old UI is closed and the single-instance mutex is released.
            if (restart != null)
            {
                try { AppUpdates.RestartInstalled(restart, restartPath); }
                catch (Exception ex)
                {
                    MessageBox.Show("The new version could not be opened. The previous application is retained in the .update-backup file. "
                        + "Check Windows Security if an alert appeared. Do not restore or run a quarantined file.\n\n" + ex.Message,
                        "Legion Go Control Center", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    static class UI
    {
        public static readonly Color Bg = Color.FromArgb(12, 14, 18);
        public static readonly Color Card = Color.FromArgb(24, 28, 35);
        public static readonly Color CardBorder = Color.FromArgb(53, 61, 70);
        public static readonly Color Console = Color.FromArgb(9, 12, 16);
        public static readonly Color Fg = Color.FromArgb(235, 235, 242);
        public static readonly Color Muted = Color.FromArgb(176, 187, 200);
        public static readonly Color Accent = Color.FromArgb(188, 35, 57);
        public static readonly Color AccentHover = Color.FromArgb(216, 49, 70);
        public static readonly Color Accent2 = Color.FromArgb(65, 217, 228);
        public static readonly Color Good = Color.FromArgb(61, 220, 132);
        public static readonly Color Warn = Color.FromArgb(255, 200, 87);
        public static readonly Color Bad = Color.FromArgb(255, 107, 107);
        public static readonly Color Btn2 = Color.FromArgb(39, 46, 56);
        public static readonly Color Btn2Hover = Color.FromArgb(59, 71, 84);

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            radius = Math.Max(1, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
            int d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // Rounded panel used for the "cards".
    class Card : Panel
    {
        public Color BorderColor = UI.CardBorder;
        public int Radius = 12;

        public Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color parentBg = Parent != null ? Parent.BackColor : Color.Black;
            e.Graphics.Clear(parentBg);
            if (Width < 4 || Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UI.Round(r, Radius))
            using (SolidBrush b = new SolidBrush(BackColor))
            using (Pen pen = new Pen(BorderColor))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
        }
    }

    // Small status pill shown in the header.
    class Chip : Control
    {
        Color tone = UI.Muted;

        public Chip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(130, 30);
            Font = new Font("Segoe UI Semibold", 9.5f);
        }

        public void SetState(string text, Color c)
        {
            Text = text;
            tone = c;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            if (Width < 4 || Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UI.Round(r, Height / 2 - 1))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(40, tone)))
            using (Pen pen = new Pen(Color.FromArgb(120, tone)))
            using (SolidBrush dot = new SolidBrush(tone))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
                int d = Math.Max(5, Height / 5);
                g.FillEllipse(dot, Height / 3, (Height - d) / 2, d, d);
            }
            int left = Math.Max(10, Height * 2 / 3);
            Rectangle tr = new Rectangle(left, 0, Math.Max(1, Width - left - 4), Height);
            TextRenderer.DrawText(g, Text, Font, tr, tone,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // Slim animated progress bar.
    class SlimProgress : Control
    {
        float shown;
        float target;
        float phase;
        bool busy;
        Color fillColor = UI.Accent;
        Timer timer;

        public SlimProgress()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 10;
            timer = new Timer();
            timer.Interval = 16;
            timer.Tick += delegate
            {
                bool changed = false;
                if (Math.Abs(shown - target) > 0.05f)
                {
                    shown += (target - shown) * 0.12f;
                    changed = true;
                }
                if (busy)
                {
                    phase += 0.012f;
                    if (phase > 1f) phase = 0f;
                    changed = true;
                }
                if (changed) Invalidate();
            };
            timer.Start();
        }

        public int Value
        {
            get { return (int)target; }
            set { target = Math.Max(0, Math.Min(100, value)); }
        }

        public bool Busy
        {
            get { return busy; }
            set { busy = value; Invalidate(); }
        }

        public Color FillColor
        {
            get { return fillColor; }
            set { fillColor = value; Invalidate(); }
        }

        public void Reset()
        {
            shown = 0;
            target = 0;
            phase = 0;
            busy = false;
            fillColor = UI.Accent;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && timer != null)
            {
                timer.Stop();
                timer.Dispose();
                timer = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            if (Width < 8 || Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            int rad = Height / 2;
            using (GraphicsPath tp = UI.Round(track, rad))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(44, 44, 56)))
            {
                g.FillPath(tb, tp);
            }

            int fw = (int)Math.Round((Width - 1) * (shown / 100f));
            if (fw < Height) fw = shown > 0.5f ? Height : 0;
            if (fw <= 0) return;

            Rectangle fr = new Rectangle(0, 0, Math.Min(fw, Width - 1), Height - 1);
            using (GraphicsPath fp = UI.Round(fr, rad))
            {
                Color c2 = fillColor == UI.Accent ? UI.Accent2 : fillColor;
                using (LinearGradientBrush lb = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(fr.Width, 2), Height), fillColor, c2, LinearGradientMode.Horizontal))
                {
                    g.FillPath(lb, fp);
                }
                if (busy)
                {
                    int band = Math.Max(40, fr.Width / 3);
                    int x = (int)(phase * (fr.Width + band)) - band;
                    GraphicsState st = g.Save();
                    g.SetClip(fp, CombineMode.Replace);
                    using (LinearGradientBrush sb = new LinearGradientBrush(
                        new Rectangle(x, 0, band, Height), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(110, 255, 255, 255),
                        LinearGradientMode.Horizontal))
                    {
                        ColorBlend cb = new ColorBlend(3);
                        cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(110, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                        cb.Positions = new float[] { 0f, 0.5f, 1f };
                        sb.InterpolationColors = cb;
                        g.FillRectangle(sb, new Rectangle(x, 0, band, Height));
                    }
                    g.Restore(st);
                }
            }
        }
    }

    // All coordinates are in design pixels, not WinForms logical/DPI units.
    // The entire surface is projected from the real client rectangle on resize.
    internal static class SurfaceGeometry
    {
        internal static float Scale(Size available, int width, int height)
        {
            return Math.Max(0.01f, Math.Min((float)available.Width / width, (float)available.Height / height));
        }

        internal static Rectangle Rect(Rectangle design, float scale)
        {
            return Rectangle.FromLTRB((int)Math.Round(design.Left * scale), (int)Math.Round(design.Top * scale),
                (int)Math.Round(design.Right * scale), (int)Math.Round(design.Bottom * scale));
        }

        internal static float FontPixels(float designSize, float scale)
        {
            return Math.Max(7f, (float)Math.Round(designSize * scale * 2f) / 2f);
        }
    }

    internal sealed class ScaledSurface
    {
        sealed class Item
        {
            internal Control Control;
            internal Rectangle Bounds;
            internal float FontSize;
            internal bool Bold;
            internal string Family;
        }

        readonly Form owner;
        readonly int width, height;
        readonly List<Item> items = new List<Item>();
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        internal readonly Panel Canvas;
        bool layingOut;

        internal ScaledSurface(Form form, int designWidth, int designHeight)
        {
            owner = form;
            width = designWidth;
            height = designHeight;
            Canvas = new Panel { BackColor = UI.Bg, AutoSize = false };
            owner.Controls.Add(Canvas);
            owner.ClientSizeChanged += delegate { ApplyLayout(); };
            owner.Disposed += delegate { foreach (Font font in fonts.Values) font.Dispose(); };
        }

        internal void Put(Control parent, Control control, int x, int y, int w, int h,
            float fontSize = 0, bool bold = false, string family = "Segoe UI")
        {
            control.Dock = DockStyle.None;
            control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            control.Margin = Padding.Empty;
            parent.Controls.Add(control);
            items.Add(new Item { Control = control, Bounds = new Rectangle(x, y, w, h), FontSize = fontSize, Bold = bold, Family = family });
        }

        internal Label Label(Control parent, string text, int x, int y, int w, int h, float size, Color color, bool bold)
        {
            Label label = new Label { Text = text, AutoSize = false, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            Put(parent, label, x, y, w, h, size, bold);
            return label;
        }

        internal Card Box(Control parent, int x, int y, int w, int h)
        {
            Card card = new Card { BackColor = UI.Card };
            Put(parent, card, x, y, w, h);
            return card;
        }

        internal Button Button(Control parent, string text, int x, int y, int w, int h, float size, bool primary)
        {
            Button button = new Button { Text = text, FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false, BackColor = primary ? UI.Accent : UI.Btn2,
                ForeColor = UI.Fg, Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = primary ? UI.AccentHover : UI.Btn2Hover;
            button.FlatAppearance.MouseDownBackColor = primary ? UI.AccentHover : UI.Btn2Hover;
            Put(parent, button, x, y, w, h, size, true);
            return button;
        }

        internal static void StyleCombo(ComboBox combo)
        {
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = UI.Console;
            combo.ForeColor = UI.Fg;
            combo.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using (SolidBrush brush = new SolidBrush(selected ? UI.Btn2Hover : UI.Console))
                    e.Graphics.FillRectangle(brush, e.Bounds);
                Rectangle text = Rectangle.Inflate(e.Bounds, -Math.Max(4, combo.Font.Height / 4), 0);
                TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font, text,
                    combo.Enabled ? UI.Fg : UI.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                e.DrawFocusRectangle();
            };
        }

        internal void ApplyLayout()
        {
            if (layingOut || owner.IsDisposed || owner.WindowState == FormWindowState.Minimized ||
                owner.ClientSize.Width < 1 || owner.ClientSize.Height < 1) return;
            layingOut = true;
            try
            {
                float scale = SurfaceGeometry.Scale(owner.ClientSize, width, height);
                Rectangle canvas = SurfaceGeometry.Rect(new Rectangle(0, 0, width, height), scale);
                Canvas.SuspendLayout();
                Canvas.Bounds = new Rectangle((owner.ClientSize.Width - canvas.Width) / 2,
                    (owner.ClientSize.Height - canvas.Height) / 2, canvas.Width, canvas.Height);
                foreach (Item item in items)
                {
                    Control control = item.Control;
                    if (item.FontSize > 0)
                    {
                        float pixels = SurfaceGeometry.FontPixels(item.FontSize, scale);
                        string key = item.Family + "|" + item.Bold + "|" + pixels;
                        Font font;
                        if (!fonts.TryGetValue(key, out font))
                        {
                            font = new Font(item.Family, pixels, item.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
                            fonts.Add(key, font);
                        }
                        if (!Object.ReferenceEquals(control.Font, font)) control.Font = font;
                    }
                    Rectangle bounds = SurfaceGeometry.Rect(item.Bounds, scale);
                    Card card = control as Card;
                    if (card != null) card.Radius = Math.Max(4, (int)Math.Round(13 * scale));
                    ComboBox combo = control as ComboBox;
                    if (combo != null)
                    {
                        combo.ItemHeight = Math.Max(combo.Font.Height, Math.Min(250, bounds.Height - (int)Math.Round(10 * scale)));
                        combo.DropDownWidth = bounds.Width;
                        bounds.Y += Math.Max(0, (bounds.Height - combo.PreferredHeight) / 2);
                        bounds.Height = combo.PreferredHeight;
                    }
                    TextBox input = control as TextBox;
                    if (input != null && !input.Multiline)
                    {
                        bounds.Y += Math.Max(0, (bounds.Height - input.PreferredHeight) / 2);
                        bounds.Height = input.PreferredHeight;
                    }
                    control.Bounds = bounds;
                }
            }
            finally
            {
                Canvas.ResumeLayout(false);
                layingOut = false;
            }
        }
    }

    class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")]
        static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeInfo);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool ShutdownBlockReasonCreate(IntPtr hwnd, string reason);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool ShutdownBlockReasonDestroy(IntPtr hwnd);

        enum Mode { Full, SoftwareOnly, PatchOnly, Revert }

        // ---- UI ----
        ScaledSurface dashboard;
        Panel pageHost;
        Panel[] pages;
        Button[] navButtons;
        Label lblInstalledSummary, lblCheckState, lblDriverRail, lblAppRail;
        ToolTip detailTips;
        Chip chip;
        TextBox txtPath;
        Button btnBrowse, btnReleases, btnRun, btnCancel, btnLog, btnDonate;
        Button btnCheckUpdates, btnDriverUpdate, btnAppUpdate;
        Button btnDisplayFixAuto, btnDisplayFixDisable, btnUsb4Enable, btnUsb4Restore, btnUsb4Recovery, btnUsb4Check;
        CheckBox chkUsb4Protection;
        readonly List<EventLogWatcher> usb4UpdateWatchers = new List<EventLogWatcher>();
        bool usb4ProtectionEnabled, settingUsb4Protection, usb4NotificationOpen;
        bool usb4UpdateCheckPending, usb4ShutdownBlocked;
        DateTime lastUsb4UpdateCheckUtc = DateTime.MinValue;
        string usb4ReadError, usb4ProtectionIssue;
        Label lblUsb4State, lblUsb4Result;
        Card amdFixCard, usb4FixCard, nvidiaFixCard;
        Button btnAmdUsbTab, btnNvidiaTab, btnNvidiaScan, btnNvidiaApply, btnNvidiaRestore;
        ComboBox cmbNvidiaAdapter;
        Label lblNvidiaState, lblNvidiaId, lblNvidiaResult;
        NvidiaCode43Manager.State nvidiaState;
        bool nvidiaView;
        Button btnPowerEnable, btnPowerStop, btnPowerAdd, btnPowerRemove;
        ComboBox cmbPowerIdle, cmbPowerPluggedIn, cmbPowerGaming;
        NumericUpDown wattsPowerIdle, wattsPowerPluggedIn, wattsPowerGaming;
        Label lblWattsIdle, lblWattsPluggedIn, lblWattsGaming;
        CheckBox chkSteamGames;
        ListBox lstPowerGames;
        Label lblPowerStatus, lblPowerNote;
        GamePowerSettings powerSettings;
        GamePowerSession powerSession;
        Timer powerTimer;
        bool powerBusy;
        // A running monitor must not disable updating. Its current hardware
        // tick can be awaited before any update-related restore.
        TaskCompletionSource<bool> powerTickFinished;
        CheckBox chkPowerStartup;
        PowerStartupManager.State powerStartup;
        bool powerStartupBusy, updatingStartupCheckbox;
        readonly bool startPowerAtSignIn;
        NotifyIcon powerTray;
        ContextMenuStrip powerTrayMenu;
        ToolStripMenuItem trayPowerStatus, trayStop, trayExit, trayExitOnly, trayAppUpdate, trayUsb4Protection;
        bool inPowerTray, trayHintShown, trayExitRequested, trayExitWithoutRestore;
        FormWindowState powerWindowState = FormWindowState.Maximized;


        Usb4BootFixManager.State usb4State;
        Label lblDisplayFixState, lblDisplayFixMpo, lblDisplayFixResult;
        DisplayFixManager.State displayFixState;
        bool displayFixBusy;
        Label lblDriverVersion, lblDriverUpdate, lblAppUpdate;
        DriverUpdate driverUpdate;
        readonly HashSet<string> notifiedDriverReleases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AppUpdate appUpdate;
        readonly HashSet<Version> notifiedAppVersions = new HashSet<Version>();
        internal AppUpdate PendingAppRestart { get; private set; }
        internal string PendingAppRestartPath { get; private set; }
        bool checkingUpdates, downloadingApp;
        int checkedDevice = -1;
        int driverGeneration;
        Label lblHint, lblModeInfo, lblStep, lblTime, lblDevHint, lblDevCap;
        RadioButton rbFull, rbSoft, rbPatch, rbRevert;
        CheckBox chkSoft, chkForce;
        ComboBox cmbDevice;
        SlimProgress bar;
        RichTextBox log;
        Timer clock;

        // ---- state ----
        Process proc;
        bool running;
        bool cancelled;
        bool sawError;
        bool sawDone;
        int progressValue;
        DateTime started;
        string tempDir;
        Mode runMode;

        static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"LegionGo2-ForceBind\last-run.log");

        public MainForm(bool startup = false)
        {
            startPowerAtSignIn = startup;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Legion Go Control Center  v" + AppUpdates.CurrentVersion.ToString(3);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = UI.Bg;
            ForeColor = UI.Fg;
            ClientSize = new Size(1220, 760);
            MinimumSize = new Size(700, 460);
            WindowState = FormWindowState.Maximized;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            WireEvents();
            AutoDetectInstaller();
            DetectDevice();
            UpdateUi();
            AppendLog("Ready. Pick the official AMD Adrenalin installer and press Install.", UI.Muted);
            if (AppendLogDeferred.Length > 0) AppendLog(AppendLogDeferred, UI.Muted);
            AppendLog("Everything the installer does is shown here. Full log: " + LogPath, UI.Muted);
            if (startPowerAtSignIn) WindowState = FormWindowState.Minimized;
        }

        // ------------------------------------------------------------ UI construction

        Image LoadBrandLogo()
        {
            // Clone the decoded bitmap before disposing its resource stream.
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ControlCenterLogo.png"))
                {
                    if (stream != null)
                    {
                        using (Image image = Image.FromStream(stream))
                            return new Bitmap(image);
                    }
                }
            }
            catch { }
            return Icon == null ? null : Icon.ToBitmap();
        }

        // A single, pixel-scaled canvas. Windows Forms autoscaling is disabled
        // because mixing font/DPI scaling with fixed table rows clipped controls.
        void BuildUi()
        {
            dashboard = new ScaledSurface(this, 1440, 900);
            Panel root = dashboard.Canvas;
            Panel stripe = new Panel { BackColor = UI.Accent };
            dashboard.Put(root, stripe, 0, 0, 1440, 6);
            PictureBox logo = new PictureBox
            {
                Image = LoadBrandLogo(),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = UI.Bg,
                AccessibleName = "Legion Go Control Center logo"
            };
            logo.Disposed += delegate { if (logo.Image != null) logo.Image.Dispose(); };
            dashboard.Put(root, logo, 23, 16, 86, 86);
            dashboard.Label(root, "LEGION GO CONTROL CENTER", 119, 17, 765, 52, 38, UI.Fg, true);
            dashboard.Label(root, "AMD DRIVERS  •  eGPU  •  DISPLAY", 121, 68, 750, 32, 22, UI.Accent2, true);
            dashboard.Label(root, "v" + AppUpdates.CurrentVersion.ToString(3), 1020, 30, 170, 50, 22, UI.Muted, false);
            chip = new Chip();
            chip.SetState("Ready", UI.Good);
            dashboard.Put(root, chip, 1196, 27, 216, 56, 20, true);

            Card rail = dashboard.Box(root, 24, 116, 233, 654);
            dashboard.Label(rail, "CONTROL CENTER", 19, 12, 198, 32, 20, UI.Muted, true);
            dashboard.Label(rail, "Unofficial community tool", 19, 44, 195, 25, 16, UI.Muted, false);
            navButtons = new Button[5];
            string[] names = { "Install", "Updates", "Activity", "eGPU fix", "Power mode" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Button b = dashboard.Button(rail, names[i], 15, 80 + i * 62, 203, 53, 23, false);
                b.Click += async delegate { SelectPage(index); if (index == 3) { if (nvidiaView) await ScanNvidiaAsync(); else await RefreshDisplayFixAsync(); } };
                navButtons[i] = b;
            }
            dashboard.Label(rail, "UPDATE STATUS", 19, 399, 198, 30, 18, UI.Muted, true);
            lblDriverRail = dashboard.Label(rail, "Driver: checking", 19, 437, 195, 58, 21, UI.Muted, true);
            lblAppRail = dashboard.Label(rail, "App: checking", 19, 503, 195, 58, 21, UI.Muted, true);
            // Keep optional support visible on every page, separate from installation actions.
            btnDonate = dashboard.Button(rail, "Buy me a coffee", 15, 573, 203, 61, 20, false);
            btnDonate.ForeColor = UI.Warn;
            btnDonate.FlatAppearance.BorderSize = 1;
            btnDonate.FlatAppearance.BorderColor = UI.Warn;
            btnDonate.AccessibleDescription = "Optional support: opens the author's PayPal page in your browser.";

            pageHost = new Panel { BackColor = UI.Bg };
            dashboard.Put(root, pageHost, 276, 116, 1136, 654);
            pages = new Panel[5];
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i] = new Panel { BackColor = UI.Bg, Visible = false };
                dashboard.Put(pageHost, pages[i], 0, 0, 1136, 654);
            }

            Panel install = pages[0];
            dashboard.Label(install, "Driver installation", 0, 0, 1136, 49, 37, UI.Fg, true);
            dashboard.Label(install, "Select your handheld, AMD package and installation mode.", 0, 49, 1136, 31, 22, UI.Muted, false);
            Card device = dashboard.Box(install, 0, 96, 684, 194);
            dashboard.Label(device, "Target device", 22, 12, 640, 37, 27, UI.Fg, true);
            lblDevCap = dashboard.Label(device, "Choose your device", 22, 51, 640, 34, 21, UI.Good, false);
            cmbDevice = new ComboBox();
            ScaledSurface.StyleCombo(cmbDevice);
            cmbDevice.Items.Add("Legion Go 2 (Z2 Extreme)");
            cmbDevice.Items.Add("Legion Go (Z1 / Z1 Extreme)");
            cmbDevice.Items.Add("Legion Go S (Z2 Go / Z1 Extreme)");
            cmbDevice.SelectedIndex = 0;
            dashboard.Put(device, cmbDevice, 22, 88, 640, 55, 24, true);
            lblDevHint = dashboard.Label(device, "", 22, 151, 640, 30, 20, UI.Muted, false);

            Card source = dashboard.Box(install, 0, 306, 684, 218);
            dashboard.Label(source, "AMD driver package", 22, 12, 640, 37, 27, UI.Fg, true);
            txtPath = new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = UI.Console, ForeColor = UI.Fg, AccessibleName = "AMD installer file" };
            dashboard.Put(source, txtPath, 22, 52, 640, 43, 21);
            btnBrowse = dashboard.Button(source, "Browse file", 22, 104, 309, 54, 22, false);
            btnReleases = dashboard.Button(source, "AMD releases", 343, 104, 319, 54, 22, false);
            lblHint = dashboard.Label(source, "", 22, 165, 640, 43, 18, UI.Muted, false);

            Card mode = dashboard.Box(install, 702, 96, 434, 428);
            dashboard.Label(mode, "Installation mode", 20, 12, 394, 37, 27, UI.Fg, true);
            rbFull = ModeChoice(mode, "Full install", 54);
            rbSoft = ModeChoice(mode, "AMD Software only", 112);
            rbPatch = ModeChoice(mode, "Patch existing driver", 170);
            rbRevert = ModeChoice(mode, "Revert patch", 228);
            rbFull.Checked = true;
            chkSoft = new CheckBox { Text = "Install AMD Software", AutoSize = false, ForeColor = UI.Fg, Cursor = Cursors.Hand };
            chkForce = new CheckBox { Text = "Force reinstall", AutoSize = false, ForeColor = UI.Fg, Cursor = Cursors.Hand };
            dashboard.Put(mode, chkSoft, 22, 286, 390, 40, 21);
            dashboard.Put(mode, chkForce, 22, 326, 390, 40, 21);
            dashboard.Label(mode, "Review the action before starting.", 22, 373, 390, 42, 19, UI.Muted, false);

            Card summary = dashboard.Box(install, 0, 540, 1136, 114);
            dashboard.Label(summary, "INSTALLED GRAPHICS DRIVER", 22, 9, 510, 28, 18, UI.Accent2, true);
            lblInstalledSummary = dashboard.Label(summary, "Checking installed driver...", 22, 41, 510, 64, 21, UI.Fg, false);
            dashboard.Label(summary, "SELECTED ACTION", 559, 9, 555, 28, 18, UI.Accent2, true);
            lblModeInfo = dashboard.Label(summary, "", 559, 39, 555, 66, 19, UI.Fg, false);

            Panel updates = pages[1];
            dashboard.Label(updates, "Driver & app updates", 0, 0, 810, 49, 37, UI.Fg, true);
            lblCheckState = dashboard.Label(updates, "Driver & app updates", 0, 49, 820, 32, 22, UI.Muted, false);
            btnCheckUpdates = dashboard.Button(updates, "Check updates", 842, 5, 294, 67, 24, true);
            Card graphics = dashboard.Box(updates, 0, 96, 1136, 304);
            dashboard.Label(graphics, "Graphics driver", 24, 14, 1088, 40, 29, UI.Fg, true);
            dashboard.Label(graphics, "INSTALLED", 24, 63, 524, 30, 19, UI.Accent2, true);
            lblDriverVersion = dashboard.Label(graphics, "Installed driver: waiting for check", 24, 99, 524, 120, 25, UI.Fg, false);
            dashboard.Label(graphics, "AVAILABLE FROM AMD", 572, 63, 540, 30, 19, UI.Accent2, true);
            lblDriverUpdate = dashboard.Label(graphics, "AMD release: waiting for check", 572, 99, 540, 120, 25, UI.Fg, false);
            dashboard.Label(graphics, "AMD release compatibility may vary.", 24, 230, 670, 55, 21, UI.Muted, false);
            btnDriverUpdate = dashboard.Button(graphics, "Download driver", 798, 230, 314, 55, 23, true);

            Card app = dashboard.Box(updates, 0, 416, 1136, 238);
            dashboard.Label(app, "Installer application", 24, 14, 1088, 40, 29, UI.Fg, true);
            lblAppUpdate = dashboard.Label(app, "App v" + AppUpdates.CurrentVersion.ToString(3) + " - waiting for check", 24, 63, 1088, 94, 25, UI.Fg, false);
            dashboard.Label(app, "Stable GitHub releases", 24, 164, 690, 55, 21, UI.Muted, false);
            btnAppUpdate = dashboard.Button(app, "Update && Restart", 798, 164, 314, 55, 23, true);

            Panel activity = pages[2];
            dashboard.Label(activity, "Activity log", 0, 0, 580, 72, 37, UI.Fg, true);
            btnLog = dashboard.Button(activity, "Open log", 872, 11, 264, 58, 23, false);
            Card console = dashboard.Box(activity, 0, 96, 1136, 558);
            console.BackColor = UI.Console;
            log = new RichTextBox { BackColor = UI.Console, ForeColor = UI.Fg, BorderStyle = BorderStyle.None, ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical, HideSelection = false, DetectUrls = false };
            dashboard.Put(console, log, 20, 18, 1096, 522, 21, false, "Consolas");

            Panel displayFix = pages[3];
            dashboard.Label(displayFix, "eGPU && USB4 fixes", 0, 0, 540, 49, 37, UI.Fg, true);
            btnAmdUsbTab = dashboard.Button(displayFix, "AMD / USB4", 588, 2, 258, 46, 22, true);
            btnNvidiaTab = dashboard.Button(displayFix, "NVIDIA Code 43", 858, 2, 278, 46, 22, false);
            dashboard.Label(displayFix, "Optional workarounds for display, GPU detection and external Windows boot.", 0, 49, 1136, 31, 22, UI.Muted, false);
            Card helper = amdFixCard = dashboard.Box(displayFix, 0, 92, 1136, 300);
            dashboard.Label(helper, "AMD eGPU internal display", 24, 10, 1088, 39, 29, UI.Fg, true);
            lblDisplayFixState = dashboard.Label(helper, "Status: open this view to check", 24, 53, 1088, 32, 22, UI.Accent2, true);
            lblDisplayFixMpo = dashboard.Label(helper, "MPO configuration: checking", 24, 87, 1088, 32, 21, UI.Accent2, true);
            dashboard.Label(helper, "Enable starts the automatic RX overlay and disables MPO. Disable removes the helper and restores MPO. Restart if MPO changes.", 24, 123, 1088, 58, 21, UI.Muted, false);
            btnDisplayFixAuto = dashboard.Button(helper, "Enable automatic", 24, 185, 538, 54, 22, true);
            btnDisplayFixDisable = dashboard.Button(helper, "Disable and restore", 574, 185, 538, 54, 22, false);
            lblDisplayFixResult = dashboard.Label(helper, "Experimental workaround; tested prototype on Go 2 + RX 9070 XT. No game injection.", 24, 245, 1088, 43, 19, UI.Muted, false);

            Card usb4 = usb4FixCard = dashboard.Box(displayFix, 0, 406, 1136, 248);
            dashboard.Label(usb4, "USB4 Windows boot fix", 24, 8, 752, 36, 29, UI.Fg, true);
            btnUsb4Check = dashboard.Button(usb4, "Check now", 794, 8, 318, 36, 21, false);
            lblUsb4State = dashboard.Label(usb4, "Status: checking Windows drivers", 24, 48, 1088, 35, 22, UI.Accent2, true);
            btnUsb4Enable = dashboard.Button(usb4, "Enable USB4 boot fix", 24, 88, 538, 48, 22, true);
            btnUsb4Restore = dashboard.Button(usb4, "Disable and restore", 574, 88, 538, 48, 22, false);
            chkUsb4Protection = new CheckBox { Text = "USB4 Boot Protection (check before restart)", ForeColor = UI.Fg, AutoSize = false };
            dashboard.Put(usb4, chkUsb4Protection, 24, 142, 752, 40, 21, true);
            btnUsb4Recovery = dashboard.Button(usb4, "Recovery guide", 794, 142, 318, 40, 21, false);
            lblUsb4Result = dashboard.Label(usb4, "Experimental boot workaround. Back up your data and have recovery media. Updates can reset the patch even during reboot.", 24, 188, 1088, 52, 19, UI.Muted, false);

            nvidiaFixCard = dashboard.Box(displayFix, 0, 92, 1136, 562);
            dashboard.Label(nvidiaFixCard, "NVIDIA eGPU Code 43 registry fix", 24, 12, 1088, 47, 29, UI.Fg, true);
            dashboard.Label(nvidiaFixCard, "Experimental community workaround. Select the external NVIDIA adapter reporting Code 43. The original driver value is backed up.", 24, 66, 1088, 63, 22, UI.Muted, false);
            dashboard.Label(nvidiaFixCard, "Connected NVIDIA display adapters", 24, 138, 1088, 34, 22, UI.Fg, true);
            cmbNvidiaAdapter = new ComboBox { AccessibleName = "Select NVIDIA external display adapter" };
            ScaledSurface.StyleCombo(cmbNvidiaAdapter);
            dashboard.Put(nvidiaFixCard, cmbNvidiaAdapter, 24, 180, 810, 56, 23, true);
            btnNvidiaScan = dashboard.Button(nvidiaFixCard, "Scan", 850, 180, 262, 56, 22, false);
            lblNvidiaId = dashboard.Label(nvidiaFixCard, "Scan to identify the adapter and driver.", 24, 246, 1088, 59, 20, UI.Muted, false);
            lblNvidiaState = dashboard.Label(nvidiaFixCard, "Status: not scanned", 24, 316, 1088, 49, 23, UI.Accent2, true);
            btnNvidiaApply = dashboard.Button(nvidiaFixCard, "Apply Code 43 fix", 24, 378, 538, 60, 23, true);
            btnNvidiaRestore = dashboard.Button(nvidiaFixCard, "Restore original value", 574, 378, 538, 60, 23, false);
            lblNvidiaResult = dashboard.Label(nvidiaFixCard, "The setting is not an official NVIDIA fix and may not resolve a hardware or driver fault. Restart Windows after changes.", 24, 451, 1088, 91, 22, UI.Muted, false);
            nvidiaFixCard.Visible = false;

            Panel power = pages[4];
            dashboard.Label(power, "Automatic Power Mode", 0, 0, 1136, 49, 37, UI.Fg, true);
            dashboard.Label(power, "Choose Custom to set TDP for each profile. Eco = 12 W on battery.", 0, 49, 1136, 31, 22, UI.Muted, false);
            Card auto = dashboard.Box(power, 0, 92, 1136, 256);
            dashboard.Label(auto, "Power profiles", 24, 9, 1088, 38, 29, UI.Fg, true);
            lblPowerStatus = dashboard.Label(auto, "Disabled. Enable automatic switching to start monitoring.", 24, 49, 1088, 47, 22, UI.Accent2, true);
            dashboard.Label(auto, "Battery / desktop", 24, 98, 352, 28, 21, UI.Muted, true);
            dashboard.Label(auto, "Plugged in / desktop", 392, 98, 352, 28, 21, UI.Muted, true);
            dashboard.Label(auto, "Gaming", 760, 98, 352, 28, 21, UI.Muted, true);
            cmbPowerIdle = new ComboBox { AccessibleName = "Battery desktop thermal mode" };
            cmbPowerPluggedIn = new ComboBox { AccessibleName = "Plugged in desktop thermal mode" };
            cmbPowerGaming = new ComboBox { AccessibleName = "Gaming thermal mode" };
            foreach (ComboBox combo in new[] { cmbPowerIdle, cmbPowerPluggedIn, cmbPowerGaming })
            {
                ScaledSurface.StyleCombo(combo);
                combo.Items.Add(LegionThermalMode.Quiet);
                combo.Items.Add(LegionThermalMode.Balanced);
                combo.Items.Add(LegionThermalMode.Performance);
                combo.Items.Add(LegionThermalMode.Custom);
                combo.FormattingEnabled = true;
                combo.Format += delegate(object sender, ListControlConvertEventArgs e)
                {
                    if (e.ListItem is LegionThermalMode)
                        e.Value = LegionPowerManager.ModeName((LegionThermalMode)e.ListItem);
                };
            }
            cmbPowerIdle.Items.Insert(1, LegionThermalMode.Eco);
            int maxCustomWatts = LegionPowerManager.DeviceCustomWatts();
            wattsPowerIdle = CreateWattsControl("Battery desktop custom watts", maxCustomWatts);
            wattsPowerPluggedIn = CreateWattsControl("Plugged in desktop custom watts", maxCustomWatts);
            wattsPowerGaming = CreateWattsControl("Gaming custom watts", maxCustomWatts);
            dashboard.Put(auto, cmbPowerIdle, 24, 127, 234, 52, 23, true);
            dashboard.Put(auto, cmbPowerPluggedIn, 392, 127, 234, 52, 23, true);
            dashboard.Put(auto, cmbPowerGaming, 760, 127, 234, 52, 23, true);
            dashboard.Put(auto, wattsPowerIdle, 266, 127, 80, 52, 23, true);
            dashboard.Put(auto, wattsPowerPluggedIn, 634, 127, 80, 52, 23, true);
            dashboard.Put(auto, wattsPowerGaming, 1002, 127, 80, 52, 23, true);
            lblWattsIdle = dashboard.Label(auto, "W", 350, 127, 26, 52, 21, UI.Muted, true);
            lblWattsPluggedIn = dashboard.Label(auto, "W", 718, 127, 26, 52, 21, UI.Muted, true);
            lblWattsGaming = dashboard.Label(auto, "W", 1086, 127, 26, 52, 21, UI.Muted, true);
            btnPowerEnable = dashboard.Button(auto, "Enable automatic switching", 24, 188, 538, 54, 22, true);
            btnPowerStop = dashboard.Button(auto, "Stop && restore", 574, 188, 538, 54, 22, false);
            Card games = dashboard.Box(power, 0, 362, 1136, 292);
            dashboard.Label(games, "Game detection", 24, 9, 1088, 35, 29, UI.Fg, true);
            chkSteamGames = new CheckBox { Text = "Automatic detection: game libraries + fullscreen", ForeColor = UI.Fg, AutoSize = false };
            dashboard.Put(games, chkSteamGames, 24, 47, 1088, 38, 22, true);
            lstPowerGames = new ListBox { BackColor = UI.Console, ForeColor = UI.Fg,
                HorizontalScrollbar = true, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle,
                AccessibleName = "Additional game executables" };
            dashboard.Put(games, lstPowerGames, 24, 87, 1088, 66, 20, false);
            btnPowerAdd = dashboard.Button(games, "Add game .exe (optional)", 24, 161, 538, 47, 22, false);
            btnPowerRemove = dashboard.Button(games, "Remove selected", 574, 161, 538, 47, 22, false);
            chkPowerStartup = new CheckBox { Text = "Start monitoring with Windows", ForeColor = UI.Fg, AutoSize = false, Enabled = false };
            dashboard.Put(games, chkPowerStartup, 24, 214, 1088, 33, 22, true);
            lblPowerNote = dashboard.Label(games, "Close or minimize to the tray; use Exit & restore from the tray to quit.", 24, 251, 1088, 35, 19, UI.Muted, false);
            try { powerSettings = GamePowerSettings.Load(); }
            catch { powerSettings = new GamePowerSettings(); }
            cmbPowerIdle.SelectedItem = powerSettings.Idle;
            cmbPowerPluggedIn.SelectedItem = powerSettings.PluggedIn;
            cmbPowerGaming.SelectedItem = powerSettings.Gaming;
            wattsPowerIdle.Value = Math.Min(maxCustomWatts, powerSettings.IdleWatts);
            wattsPowerPluggedIn.Value = Math.Min(maxCustomWatts, powerSettings.PluggedInWatts);
            wattsPowerGaming.Value = Math.Min(maxCustomWatts, powerSettings.GamingWatts);
            chkSteamGames.Checked = powerSettings.DetectSteam;
            foreach (string gamePath in powerSettings.Games) lstPowerGames.Items.Add(gamePath);

            Card footer = dashboard.Box(root, 24, 786, 1388, 92);
            lblStep = dashboard.Label(footer, "Waiting to start", 22, 7, 651, 36, 22, UI.Fg, true);
            lblTime = dashboard.Label(footer, "", 686, 7, 116, 36, 21, UI.Muted, false);
            lblTime.TextAlign = ContentAlignment.MiddleRight;
            bar = new SlimProgress { BackColor = UI.Card };
            dashboard.Put(footer, bar, 22, 54, 780, 15);
            btnCancel = dashboard.Button(footer, "Cancel", 830, 14, 188, 64, 23, false);
            btnRun = dashboard.Button(footer, "Install", 1030, 14, 336, 64, 27, true);
            SelectPage(0);
            BindTooltips();
            dashboard.ApplyLayout();
        }

        RadioButton ModeChoice(Control parent, string text, int y)
        {
            RadioButton radio = new RadioButton { Text = text, AutoSize = false, Appearance = Appearance.Button,
                FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleCenter, ForeColor = UI.Fg,
                UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
            radio.FlatAppearance.BorderSize = 1;
            radio.FlatAppearance.BorderColor = UI.CardBorder;
            radio.FlatAppearance.MouseOverBackColor = UI.Btn2Hover;
            radio.FlatAppearance.CheckedBackColor = UI.Accent;
            radio.BackColor = UI.Btn2;
            radio.CheckedChanged += delegate
            {
                radio.BackColor = radio.Checked ? UI.Accent : UI.Btn2;
                radio.FlatAppearance.BorderColor = radio.Checked ? UI.Accent : UI.CardBorder;
            };
            dashboard.Put(parent, radio, 20, y, 394, 50, 22, true);
            return radio;
        }

        void SelectPage(int selected)
        {
            if (pages == null || navButtons == null) return;
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = i == selected;
                bool active = i == selected;
                navButtons[i].BackColor = active ? UI.Accent : UI.Btn2;
                navButtons[i].FlatAppearance.MouseOverBackColor = active ? UI.AccentHover : UI.Btn2Hover;
                navButtons[i].FlatAppearance.MouseDownBackColor = active ? UI.AccentHover : UI.Btn2Hover;
                navButtons[i].AccessibleDescription = active ? "Selected view" : "Switch view";
            }
            pages[selected].BringToFront();
        }

        void BindTooltips()
        {
            detailTips = new ToolTip();
            detailTips.AutoPopDelay = 15000;
            detailTips.InitialDelay = 300;
            detailTips.ReshowDelay = 100;
            detailTips.SetToolTip(btnDonate, "Optional support via PayPal (opens your browser).");
            detailTips.SetToolTip(cmbPowerIdle, "Eco sets SPL, SPPT and FPPT to 12 W. Custom lets you choose the same limit for all three.");
            foreach (NumericUpDown field in new[] { wattsPowerIdle, wattsPowerPluggedIn, wattsPowerGaming })
                detailTips.SetToolTip(field, "Sustained, slow and fast Lenovo APU power limits in watts. Not total device consumption.");
            foreach (Label label in new[] { lblDevCap, lblDevHint, lblHint, lblModeInfo, lblDriverVersion,
                lblDriverUpdate, lblAppUpdate, lblInstalledSummary, lblStep, lblDisplayFixState, lblDisplayFixMpo, lblDisplayFixResult, lblUsb4State, lblUsb4Result, lblNvidiaState, lblNvidiaId, lblNvidiaResult, lblPowerStatus, lblPowerNote })
            {
                Label item = label;
                detailTips.SetToolTip(item, item.Text);
                item.TextChanged += delegate { detailTips.SetToolTip(item, item.Text); };
            }
            lblDriverVersion.TextChanged += delegate { lblInstalledSummary.Text = lblDriverVersion.Text; };
            lblHint.TextChanged += delegate { detailTips.SetToolTip(txtPath, txtPath.Text); };
            txtPath.TextChanged += delegate { detailTips.SetToolTip(txtPath, txtPath.Text); };
        }

        void UpdateDisplayFixControls()
        {
            if (btnDisplayFixAuto == null) return;
            bool available = !running && !downloadingApp && !displayFixBusy;
            bool known = displayFixState != null;
            // A leftover file or task must be cleaned up before re-enabling.
            bool configured = known && (displayFixState.Enabled || displayFixState.HelperPresent || displayFixState.CanRestoreMpo);
            btnDisplayFixAuto.Enabled = available && known && !configured;
            btnDisplayFixDisable.Enabled = available && known && configured;
            btnDisplayFixAuto.BackColor = btnDisplayFixAuto.Enabled ? UI.Accent : UI.CardBorder;
            btnDisplayFixDisable.BackColor = btnDisplayFixDisable.Enabled ? UI.Btn2 : UI.CardBorder;
            bool usb4Known = usb4State != null;
            btnUsb4Enable.Text = usb4Known && usb4State.HasBackup && !usb4State.Configured ? "Repair USB4 patch" : "Enable USB4 boot fix";
            btnUsb4Enable.Enabled = available && usb4Known && !usb4State.Configured && (!usb4State.HasBackup || usb4State.CanRepair);
            btnUsb4Restore.Enabled = available && usb4Known && usb4State.HasBackup;
            chkUsb4Protection.Enabled = available && (usb4ProtectionEnabled || Usb4BootFixManager.CanWatch(usb4State));
            btnUsb4Recovery.Enabled = btnUsb4Check.Enabled = available;
            btnUsb4Enable.BackColor = btnUsb4Enable.Enabled ? UI.Accent : UI.CardBorder;
            btnUsb4Restore.BackColor = btnUsb4Restore.Enabled ? UI.Btn2 : UI.CardBorder;
            var adapter = cmbNvidiaAdapter.SelectedItem as NvidiaCode43Manager.Adapter;
            btnNvidiaTab.Enabled = btnAmdUsbTab.Enabled = available;
            btnNvidiaTab.BackColor = nvidiaView ? UI.Accent : UI.Btn2;
            btnAmdUsbTab.BackColor = nvidiaView ? UI.Btn2 : UI.Accent;
            btnNvidiaScan.Enabled = available;
            cmbNvidiaAdapter.Enabled = available && cmbNvidiaAdapter.Items.Count > 0;
            btnNvidiaApply.Enabled = available && adapter != null && NvidiaCode43Manager.CanApply(adapter.Error, nvidiaState);
            btnNvidiaRestore.Enabled = available && adapter != null && NvidiaCode43Manager.CanRestore(nvidiaState);
            btnNvidiaApply.BackColor = btnNvidiaApply.Enabled ? UI.Accent : UI.CardBorder;
            btnNvidiaRestore.BackColor = btnNvidiaRestore.Enabled ? UI.Btn2 : UI.CardBorder;
        }

        void ShowDisplayFixState()
        {
            if (displayFixState == null)
            {
                lblDisplayFixState.Text = "Startup task status: unavailable";
                lblDisplayFixMpo.Text = "MPO configuration: unavailable";
                return;
            }
            bool needsCleanup = displayFixState.Enabled
                ? !displayFixState.HelperPresent || displayFixState.LegacyAlways
                : displayFixState.HelperPresent || displayFixState.CanRestoreMpo;
            lblDisplayFixState.Text = !displayFixState.Enabled
                ? (needsCleanup ? "Cleanup or MPO restoration pending; choose Disable and restore." : "Startup task: not configured")
                : !displayFixState.HelperPresent ? "Helper missing. Check security history and disable helper."
                : displayFixState.LegacyAlways ? "Previous always-on task: disable helper first."
                : "Startup task: configured (automatic RX detection)";
            lblDisplayFixState.ForeColor = needsCleanup ? UI.Warn : displayFixState.Enabled ? UI.Good : UI.Muted;
            lblDisplayFixMpo.Text = displayFixState.MpoDisabled
                ? "MPO registry: disabled (OverlayTestMode = 5; restart may be pending)"
                : "MPO registry: not disabled";
            lblDisplayFixMpo.ForeColor = displayFixState.MpoDisabled ? UI.Good : UI.Warn;
        }

        async Task RefreshDisplayFixAsync()
        {
            if (displayFixBusy) return;
            displayFixBusy = true;
            UpdateUi();
            RefreshUsb4State();
            try
            {
                displayFixState = await Task.Run(delegate { return DisplayFixManager.ReadState(); });
                ShowDisplayFixState();
            }
            catch (Exception ex)
            {
                displayFixState = null;
                ShowDisplayFixState();
                lblDisplayFixResult.Text = "Could not read configuration: " + ex.Message;
                lblDisplayFixResult.ForeColor = UI.Warn;
            }
            finally
            {
                displayFixBusy = false;
                UpdateUi();
            }
        }

        async Task EnableDisplayFixAsync()
        {
            if (displayFixBusy || running || downloadingApp) return;
            try
            {
                bool mpoAlreadyDisabled = DisplayFixManager.IsMpoDisabled();
                string prompt = "Install the embedded background helper and configure automatic Windows sign-in startup? "
                    + "The overlay activates only when a Radeon RX adapter is detected."
                    + (mpoAlreadyDisabled ? "" : "\n\nThis also changes the system-wide MPO registry setting. The previous value is saved, and Windows must be restarted.");
                if (MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                bool changed = false;
                await RunDisplayFixAsync(delegate
                {
                    changed = DisplayFixManager.Enable();
                    return changed ? "Fix enabled. Restart Windows to apply the MPO change."
                        : "Fix enabled. Disable other overlays and test fullscreen gaming.";
                });
                if (changed) PromptMpoRestart();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        async Task DisableDisplayFixAsync()
        {
            if (displayFixBusy || running || downloadingApp || !btnDisplayFixDisable.Enabled) return;
            string prompt = "Disable the eGPU display fix, remove the startup helper and restore MPO?\n\n"
                + "The saved MPO configuration will be restored. If no original setting was saved, the existing MPO disable override will be removed to return Windows to defaults. A restart is required if MPO changes.";
            if (MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool changed = false;
            await RunDisplayFixAsync(delegate
            {
                changed = DisplayFixManager.Disable();
                return changed ? "Fix disabled. MPO restored; restart Windows."
                    : "Fix disabled. No MPO registry change was needed.";
            });
            if (changed) PromptMpoRestart();
        }

        void PromptMpoRestart()
        {
            PromptRestart("MPO change");
        }

        void PromptRestart(string change)
        {
            if (IsDisposed || !Usb4CanRequestRestart()) return;
            if (MessageBox.Show(this, "Windows must restart to apply the " + change + ". Save any open work first.\n\nRestart now?",
                "Restart required", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!Usb4CanRequestRestart()) return;
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not request a restart. Please restart Windows manually.\n" + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        async Task RunDisplayFixAsync(Func<string> action)
        {
            if (displayFixBusy || running || downloadingApp) return;
            displayFixBusy = true;
            lblDisplayFixResult.Text = "Working...";
            lblDisplayFixResult.ForeColor = UI.Muted;
            UpdateUi();
            try
            {
                string message = await Task.Run(action);
                lblDisplayFixResult.Text = message;
                lblDisplayFixResult.ForeColor = UI.Good;
                AppendLog(message, UI.Good);
            }
            catch (Exception ex)
            {
                lblDisplayFixResult.Text = "Display fix: " + ex.Message;
                lblDisplayFixResult.ForeColor = UI.Bad;
                AppendLog(lblDisplayFixResult.Text, UI.Bad);
                MessageBox.Show(this, lblDisplayFixResult.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            // The .NET Framework compiler used by the project is C# 5:
            // await is not permitted inside a catch/finally block.
            try { displayFixState = await Task.Run(delegate { return DisplayFixManager.ReadState(); }); }
            catch { displayFixState = null; }
            finally
            {
                ShowDisplayFixState();
                displayFixBusy = false;
                UpdateUi();
            }
        }

        void RefreshUsb4State()
        {
            try
            {
                usb4State = Usb4BootFixManager.ReadState();
                usb4ReadError = null;
                lblUsb4State.Text = usb4State.Configured
                    ? (usb4State.HasBackup ? "Configured: 6/6 drivers set to Boot (backup saved)" : "Already configured: 6/6 drivers set to Boot (no saved backup)")
                    : (usb4State.HasBackup ? "Patch not intact: " + usb4State.BootCount + "/6, " +
                        (usb4State.CanRepair ? "repair available (original backup kept)" : "repair blocked; review driver settings") :
                        "Not configured: " + usb4State.BootCount + "/6 drivers set to Boot");
                lblUsb4State.ForeColor = usb4State.Configured ? UI.Good : usb4State.HasBackup ? UI.Warn : UI.Muted;
            }
            catch (Exception ex)
            {
                usb4State = null;
                usb4ReadError = ex.Message;
                lblUsb4State.Text = "Unavailable: " + ex.Message;
                lblUsb4State.ForeColor = UI.Warn;
            }
        }

        bool HasBackgroundMonitor { get { return powerSession != null || usb4ProtectionEnabled; } }

        void SetUsb4Protection(bool enabled)
        {
            Usb4BootFixManager.SaveProtectionEnabled(enabled);
            usb4ProtectionEnabled = enabled;
            settingUsb4Protection = true;
            try { chkUsb4Protection.Checked = enabled; }
            finally { settingUsb4Protection = false; }
            usb4ProtectionIssue = null;
            if (enabled)
            {
                StartUsb4UpdateWatch();
                EnsurePowerTray();
            }
            else
            {
                StopUsb4UpdateWatch();
                ClearUsb4ShutdownReason();
            }
            UpdateDisplayFixControls();
            RefreshPowerTray();
        }

        void LoadUsb4Protection()
        {
            try
            {
                if (!Usb4BootFixManager.ReadProtectionEnabled()) return;
                usb4ProtectionEnabled = true;
                settingUsb4Protection = true;
                try { chkUsb4Protection.Checked = true; }
                finally { settingUsb4Protection = false; }
                StartUsb4UpdateWatch();
                EnsurePowerTray();
                CheckUsb4Protection();
            }
            catch (Exception ex) { AppendLog("USB4 protection startup: " + ex.Message, UI.Warn); }
        }

        void ChangeUsb4Protection()
        {
            if (settingUsb4Protection) return;
            bool requested = chkUsb4Protection.Checked;
            RefreshUsb4State();
            if (requested && (!Usb4BootFixManager.CanWatch(usb4State) ||
                MessageBox.Show(this, "Check the six USB4 boot settings when Windows Update signals a restart and at ordinary shutdown or restart?\n\n"
                    + "No periodic polling or automatic boot changes. If a reset is detected, you can review and explicitly repair it. At shutdown, Windows may show a warning and let you cancel or continue. "
                    + "Closing or minimizing keeps the app in the tray. Exit from the tray to stop. Forced restarts and updates during reboot can bypass the check; keep recovery media available.",
                    "USB4 Boot Protection", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes))
                requested = false;
            try
            {
                SetUsb4Protection(requested);
                AppendLog(requested ? "USB4 Boot Protection enabled (event-driven check before restart; no polling)." :
                    "USB4 Boot Protection disabled.", UI.Muted);
                if (requested) CheckUsb4Protection();
            }
            catch (Exception ex)
            {
                settingUsb4Protection = true;
                try { chkUsb4Protection.Checked = usb4ProtectionEnabled; }
                finally { settingUsb4Protection = false; }
                MessageBox.Show(this, "Could not save USB4 protection preference: " + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateDisplayFixControls();
        }

        async Task OpenUsb4SettingsAsync()
        {
            RestoreFromPowerTray();
            SelectPage(3);
            await OpenNvidiaViewAsync(false);
        }

        // Event subscriptions are read-only and use the Windows event log rather
        // than a periodic timer, scheduled job, or Windows Update policy change.
        void StartUsb4UpdateWatch()
        {
            StopUsb4UpdateWatch();
            foreach (string channel in new[] { "System", "Microsoft-Windows-WindowsUpdateClient/Operational" })
            {
                EventLogWatcher watcher = null;
                try
                {
                    watcher = new EventLogWatcher(new EventLogQuery(channel, PathType.LogName, Usb4BootFixManager.UpdateRestartEventQuery));
                    watcher.EventRecordWritten += Usb4UpdateEvent;
                    usb4UpdateWatchers.Add(watcher);
                    watcher.Enabled = true;
                }
                catch (Exception ex)
                {
                    if (watcher != null) { usb4UpdateWatchers.Remove(watcher); try { watcher.Dispose(); } catch { } }
                    AppendLog("USB4: Windows Update events unavailable in " + channel + ": " + ex.Message, UI.Warn);
                }
            }
            if (usb4UpdateWatchers.Count == 0)
                AppendLog("USB4: update event subscription unavailable; manual and shutdown checks remain active.", UI.Warn);
        }

        void StopUsb4UpdateWatch()
        {
            usb4UpdateCheckPending = false;
            lastUsb4UpdateCheckUtc = DateTime.MinValue;
            foreach (EventLogWatcher watcher in usb4UpdateWatchers)
            {
                watcher.EventRecordWritten -= Usb4UpdateEvent;
                try { watcher.Dispose(); } catch { }
            }
            usb4UpdateWatchers.Clear();
        }

        void Usb4UpdateEvent(object sender, EventRecordWrittenEventArgs args)
        {
            string error = args.EventException == null ? null : args.EventException.Message;
            bool restartRequired = false;
            try
            {
                using (EventRecord record = args.EventRecord)
                    if (record != null) restartRequired = Usb4BootFixManager.IsUpdateRestartEvent(record.ProviderName, record.Id);
            }
            catch (Exception ex) { error = ex.Message; }
            if (!restartRequired && error == null) return;
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    if (!usb4ProtectionEnabled || IsDisposed || !usb4UpdateWatchers.Contains(sender as EventLogWatcher)) return;
                    if (error != null) AppendLog("USB4: Windows Update event subscription warning: " + error, UI.Warn);
                    if (restartRequired)
                    {
                        usb4UpdateCheckPending = true;
                        ProcessPendingUsb4UpdateCheck();
                    }
                }));
            }
            catch (InvalidOperationException) { } // Window is closing.
        }

        void ProcessPendingUsb4UpdateCheck()
        {
            if (!usb4UpdateCheckPending || !usb4ProtectionEnabled || usb4NotificationOpen || settingUsb4Protection ||
                displayFixBusy || running || downloadingApp || IsDisposed || !IsHandleCreated) return;
            usb4UpdateCheckPending = false;
            // Do not open a modal window inside UpdateUi or an event callback.
            BeginInvoke(new Action(delegate
            {
                if (!usb4ProtectionEnabled || IsDisposed) return;
                if (displayFixBusy || running || downloadingApp || usb4NotificationOpen)
                {
                    usb4UpdateCheckPending = true;
                    return;
                }
                bool newEvent = DateTime.UtcNow - lastUsb4UpdateCheckUtc > TimeSpan.FromSeconds(30);
                lastUsb4UpdateCheckUtc = DateTime.UtcNow;
                AppendLog("USB4: Windows Update requested a restart; checking boot settings.", UI.Muted);
                CheckUsb4Protection(newEvent);
            }));
        }

        void CheckUsb4StatusManually()
        {
            if (displayFixBusy || running || downloadingApp) return;
            RefreshUsb4State();
            UpdateDisplayFixControls();
            string issue = Usb4BootFixManager.ProtectionIssue(usb4State, usb4ReadError);
            usb4ProtectionIssue = usb4ProtectionEnabled ? issue : null;
            if (issue == null) ClearUsb4ShutdownReason();
            lblUsb4Result.Text = issue ?? "USB4 boot patch verified: all six Start values are set to Boot.";
            lblUsb4Result.ForeColor = issue == null ? UI.Good : UI.Warn;
            RefreshPowerTray();
        }

        void CheckUsb4Protection(bool forceWarning = false)
        {
            if (!usb4ProtectionEnabled || usb4NotificationOpen || settingUsb4Protection || displayFixBusy || running || downloadingApp || IsDisposed) return;
            RefreshUsb4State();
            UpdateDisplayFixControls();
            string issue = Usb4BootFixManager.ProtectionIssue(usb4State, usb4ReadError);
            bool notify = (forceWarning && issue != null) || Usb4BootFixManager.ShouldNotify(usb4ProtectionIssue, issue);
            usb4ProtectionIssue = issue;
            if (issue == null) ClearUsb4ShutdownReason();
            if (forceWarning)
            {
                lblUsb4Result.Text = issue ?? "Windows Update restart check: all six USB4 boot values verified.";
                lblUsb4Result.ForeColor = issue == null ? UI.Good : UI.Warn;
            }
            RefreshPowerTray();
            if (!notify) return;
            AppendLog("USB4 Boot Protection: " + issue, UI.Warn);
            if (Visible && !inPowerTray && Form.ActiveForm == this && WindowState != FormWindowState.Minimized)
            {
                usb4NotificationOpen = true;
                try
                {
                    if (MessageBox.Show(this, issue + "\n\nDo not rely on USB4 to boot until reviewed. Open USB4 settings?",
                    "USB4 Boot Protection", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button1) == DialogResult.Yes)
                {
                    // Show the existing card only; the user must explicitly repair.
                    SelectPage(3);
                    nvidiaView = false;
                    nvidiaFixCard.Visible = false;
                    amdFixCard.Visible = usb4FixCard.Visible = true;
                    UpdateDisplayFixControls();
                    }
                }
                finally { usb4NotificationOpen = false; ProcessPendingUsb4UpdateCheck(); }
            }
            else if (EnsurePowerTray())
                ShowTrayNotification("USB4 boot patch needs attention", "Review the USB4 settings before restarting Windows. Click to open Control Center.", ToolTipIcon.Warning);
        }

        void ClearUsb4ShutdownReason()
        {
            if (!usb4ShutdownBlocked) return;
            usb4ShutdownBlocked = false;
            if (IsHandleCreated) ShutdownBlockReasonDestroy(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_QUERYENDSESSION = 0x0011, WM_ENDSESSION = 0x0016;
            if (m.Msg == WM_QUERYENDSESSION &&
                Usb4BootFixManager.ShouldCheckShutdown(usb4ProtectionEnabled, unchecked((uint)m.LParam.ToInt64())))
            {
                // Respond promptly; no modal dialog, COM calls, waiting or
                // registry writes in the shutdown notification.
                try
                {
                    string issue;
                    if (displayFixBusy || running || downloadingApp)
                        issue = "Another operation is running; USB4 boot configuration cannot be verified.";
                    else
                    {
                        Usb4BootFixManager.State state = Usb4BootFixManager.ReadState();
                        issue = Usb4BootFixManager.ProtectionIssue(state, null);
                    }
                    if (issue == null) ClearUsb4ShutdownReason();
                    else if (WarnBeforeUsb4Shutdown(issue))
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    if (WarnBeforeUsb4Shutdown("USB4 boot configuration cannot be verified: " + ex.Message))
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
            }
            else if (m.Msg == WM_ENDSESSION && m.WParam == IntPtr.Zero)
                ClearUsb4ShutdownReason();
            base.WndProc(ref m);
        }

        bool WarnBeforeUsb4Shutdown(string issue)
        {
            // Windows owns the shutdown screen and allows the user to cancel
            // or continue. A hidden tray window alone may not be allowed to
            // block shutdown, so reveal the control center on a problem.
            try
            {
                usb4ProtectionIssue = issue;
                RestoreFromPowerTray();
                if (!displayFixBusy && !running && !downloadingApp)
                {
                    RefreshUsb4State();
                    UpdateDisplayFixControls();
                }
                SelectPage(3);
                nvidiaView = false;
                nvidiaFixCard.Visible = false;
                amdFixCard.Visible = usb4FixCard.Visible = true;
                lblUsb4Result.Text = "Before shutdown: " + issue;
                lblUsb4Result.ForeColor = UI.Warn;
                RefreshPowerTray();
                AppendLog("USB4 Boot Protection: shutdown warning. " + issue, UI.Warn);
                usb4ShutdownBlocked = ShutdownBlockReasonCreate(Handle,
                    "USB4 boot patch needs attention. Cancel shutdown to review and repair it.");
                return Visible; // best effort: Windows may still force shutdown
            }
            catch { return false; }
        }

        bool Usb4CanRequestRestart()
        {
            if (!usb4ProtectionEnabled) return true;
            RefreshUsb4State();
            UpdateDisplayFixControls();
            string issue = Usb4BootFixManager.ProtectionIssue(usb4State, usb4ReadError);
            usb4ProtectionIssue = issue;
            RefreshPowerTray();
            if (issue == null) { ClearUsb4ShutdownReason(); return true; }
            AppendLog("USB4 Boot Protection: app restart request cancelled. " + issue, UI.Warn);
            MessageBox.Show(this, issue + "\n\nControl Center will not request a Windows restart while the patch cannot be verified. "
                + "Review USB4 settings or recovery options first. This cannot guarantee next-boot configuration or prevent a forced Windows restart.",
                "USB4 Boot Protection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        const string Usb4RecoveryGuide = "USB4 WINDOWS BOOT RECOVERY\r\n\r\n"
            + "1. Back up your data, keep the BitLocker recovery key (if enabled), recovery media, and original USB4 .reg backup separate from the external SSD.\r\n"
            + "2. If USB4 boot fails after an update, turn off the device. If supported by the enclosure, try booting the SAME Windows SSD via a USB 3.x-only data cable/port or adapter. Otherwise, reinstall the SSD internally only if you can do so safely.\r\n"
            + "3. Once the same Windows installation starts, open eGPU fix > USB4 Windows boot fix. Use Repair USB4 patch if an original app backup exists; otherwise review Enable USB4 boot fix and save the original settings. Verify 6/6 drivers and follow the restart prompt.\r\n"
            + "4. If the SSD still cannot boot, use Windows recovery media to back up data and consider uninstalling the recent update or getting help with offline repair of the correct SYSTEM hive. Never import the original .reg backup into a different Windows installation; restoring original values can break USB4 boot.\r\n"
            + "5. Protection checks run on Windows Update restart events and ordinary shutdown/restart only while Control Center is running. Windows updates can reset boot values after shutdown, before the app can start. Do not disable updates, lock registry permissions, or assume this is a guaranteed permanent fix.\r\n\r\n"
            + "Microsoft Windows boot troubleshooting: https://learn.microsoft.com/troubleshoot/windows-client/performance/windows-boot-issues-troubleshooting\r\n"
            + "Project: https://github.com/omarrana/Legion-go-Amd-Drivers-installer";

        void SaveUsb4RecoveryGuide()
        {
            if (MessageBox.Show(this, Usb4RecoveryGuide + "\n\nSave a copy for access if this Windows installation cannot boot?",
                "USB4 recovery guide", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1) != DialogResult.Yes) return;
            using (var dialog = new SaveFileDialog { Title = "Save guide to a separate accessible drive",
                Filter = "Text file (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true,
                FileName = "LegionGo-USB4-Recovery.txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(dialog.FileName, Usb4RecoveryGuide, Encoding.UTF8); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        async Task RunUsb4FixAsync(bool enable)
        {
            if (displayFixBusy || running || downloadingApp || usb4State == null ||
                (enable ? !btnUsb4Enable.Enabled : !btnUsb4Restore.Enabled)) return;
            bool repair = enable && usb4State.HasBackup;
            string prompt = repair
                ? "Repair the USB4 boot patch for this running Windows installation?\n\n"
                  + "The six existing driver Start values will be verified and reset to Boot where necessary. The original backup will not be replaced. "
                  + "This is a boot-critical workaround; have recovery media and your BitLocker recovery key (if enabled) available. Proceed only after reviewing the changed configuration."
                : enable
                ? "Configure USB4 boot for this running Windows installation?\n\n"
                  + "Six existing USB/USB4 driver Start values will be set to Boot. This is a community workaround, not a guaranteed Windows boot fix. "
                  + "Boot settings are sensitive and Windows may fail to start. Back up your data, have Windows recovery media and your BitLocker recovery key (if enabled). "
                  + "Save the recovery file on a different accessible drive before proceeding."
                : "Restore the exact saved USB4 boot settings?\n\n"
                  + "WARNING: If Windows currently boots from an external USB4 SSD, restoring the original values may make it unbootable. "
                  + "Move the SSD back to an internal slot and boot that Windows installation first. Continue only if this installation does not rely on USB4 to boot. Have recovery media available.";
            if (MessageBox.Show(this, prompt, "USB4 Windows boot fix", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            string recoveryPath = null;
            if (enable && !repair)
            {
                using (var dialog = new SaveFileDialog {
                    Title = "Save original USB4 boot settings to a separate accessible drive",
                    Filter = "Registry recovery backup (*.reg)|*.reg",
                    DefaultExt = "reg",
                    FileName = "LegionGo-USB4-Boot-Backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".reg",
                    AddExtension = true
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    recoveryPath = dialog.FileName;
                }
            }

            displayFixBusy = true;
            lblUsb4Result.Text = "Working...";
            lblUsb4Result.ForeColor = UI.Muted;
            UpdateUi();
            bool changed = false;
            int preserved = 0;
            bool succeeded = false;
            try
            {
                changed = await Task.Run(delegate
                {
                    return repair ? Usb4BootFixManager.Repair() :
                        enable ? Usb4BootFixManager.Enable(recoveryPath) : Usb4BootFixManager.Restore(out preserved);
                });
                succeeded = true;
                string result = repair
                    ? (changed ? "USB4 boot patch repaired. Original backup retained. Restart required." : "All six values were already set to Boot; backup retained.")
                    : enable
                    ? (changed ? "USB4 boot values configured. Restart required. Backup saved." : "All six values were already set to Boot.")
                    : (changed ? "USB4 values restored. Restart required." : "No boot value changes were needed.");
                if (preserved > 0) result += " External edits preserved: " + preserved + ".";
                lblUsb4Result.Text = result;
                lblUsb4Result.ForeColor = UI.Good;
                AppendLog(result, UI.Good);
                if (enable && !repair && changed) AppendLog("USB4 recovery file: " + recoveryPath, UI.Muted);
                if (!enable && usb4ProtectionEnabled)
                {
                    // Intentional restore is not a reset. Stop the optional watcher.
                    try { SetUsb4Protection(false); }
                    catch (Exception ex)
                    {
                        usb4ProtectionEnabled = false;
                        StopUsb4UpdateWatch();
                        ClearUsb4ShutdownReason();
                        settingUsb4Protection = true;
                        try { chkUsb4Protection.Checked = false; }
                        finally { settingUsb4Protection = false; }
                        usb4ProtectionIssue = null;
                        AppendLog("USB4 settings restored, but the protection preference could not be saved: " + ex.Message +
                            ". Disable protection at the next launch.", UI.Warn);
                    }
                }
            }
            catch (Exception ex)
            {
                lblUsb4Result.Text = "USB4 boot fix: " + ex.Message;
                lblUsb4Result.ForeColor = UI.Bad;
                AppendLog(lblUsb4Result.Text, UI.Bad);
                MessageBox.Show(this, lblUsb4Result.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                RefreshUsb4State();
                displayFixBusy = false;
                UpdateUi();
            }
            if (usb4ProtectionEnabled) CheckUsb4Protection();
            if (succeeded && changed) PromptRestart("USB4 boot settings");
        }

        async Task OpenNvidiaViewAsync(bool show)
        {
            if (displayFixBusy || running || downloadingApp) return;
            nvidiaView = show;
            amdFixCard.Visible = usb4FixCard.Visible = !show;
            nvidiaFixCard.Visible = show;
            if (show) nvidiaFixCard.BringToFront();
            UpdateUi();
            if (show) await ScanNvidiaAsync();
            else await RefreshDisplayFixAsync();
        }

        async Task ScanNvidiaAsync()
        {
            if (displayFixBusy || running || downloadingApp) return;
            displayFixBusy = true;
            nvidiaState = null;
            lblNvidiaState.Text = "Scanning connected NVIDIA adapters...";
            lblNvidiaState.ForeColor = UI.Muted;
            UpdateUi();
            try
            {
                var old = cmbNvidiaAdapter.SelectedItem as NvidiaCode43Manager.Adapter;
                var found = await Task.Run(delegate { return NvidiaCode43Manager.Detect(); });
                cmbNvidiaAdapter.Items.Clear();
                int selected = -1;
                foreach (var adapter in found)
                {
                    int i = cmbNvidiaAdapter.Items.Add(adapter);
                    if (NvidiaCode43Manager.SameInstallation(old, adapter)) selected = i;
                }
                // Automatically select only when exactly one GPU is available.
                if (selected < 0 && found.Count == 1) selected = 0;
                cmbNvidiaAdapter.SelectedIndex = selected;
                await ReadNvidiaSelectionAsync();
            }
            catch (Exception ex)
            {
                cmbNvidiaAdapter.Items.Clear();
                nvidiaState = null;
                lblNvidiaState.Text = "Scan failed: " + ex.Message;
                lblNvidiaState.ForeColor = UI.Bad;
            }
            finally { displayFixBusy = false; UpdateUi(); }
        }

        async Task ReadNvidiaSelectionAsync()
        {
            nvidiaState = null;
            var a = cmbNvidiaAdapter.SelectedItem as NvidiaCode43Manager.Adapter;
            lblNvidiaId.Text = a == null ? "Choose an external NVIDIA adapter from the list." :
                a.Id + " | Driver " + a.Version;
            if (a == null)
            {
                lblNvidiaState.Text = cmbNvidiaAdapter.Items.Count == 0 ? "No connected NVIDIA GPU with an installed NVIDIA driver." : "Select your external GPU.";
                lblNvidiaState.ForeColor = UI.Muted;
                return;
            }
            try
            {
                nvidiaState = await Task.Run(delegate { return NvidiaCode43Manager.ReadState(a); });
                var state = nvidiaState;
                string status = state.Value == 1
                    ? (state.HasBackup ? "Registry fix applied" : "Registry fix already present (no app backup)")
                    : "Registry fix not applied";
                if (state.HasBackup && !state.BackupMatches) status = "Backup belongs to a different driver installation";
                else if (state.HasBackup && state.Value != 1) status = "Saved backup available";
                else if (state.Value.HasValue && state.Value != 0 && state.Value != 1) status = "Unexpected registry value; left unchanged";
                lblNvidiaState.Text = "Device Code " + a.Error + " | " + status;
                lblNvidiaState.ForeColor = a.Error == 0 ? UI.Good : UI.Warn;
            }
            catch (Exception ex)
            {
                nvidiaState = null;
                lblNvidiaState.Text = "Unavailable: " + ex.Message;
                lblNvidiaState.ForeColor = UI.Warn;
            }
        }

        async Task RunNvidiaFixAsync(bool apply)
        {
            if (displayFixBusy || running || downloadingApp ||
                (apply ? !btnNvidiaApply.Enabled : !btnNvidiaRestore.Enabled)) return;
            var a = cmbNvidiaAdapter.SelectedItem as NvidiaCode43Manager.Adapter;
            if (a == null) return;
            string prompt = a.Name + "\n" + a.Id + "\n\n" + (apply
                ? "Confirm this is your external NVIDIA GPU. Set the undocumented driver value RM1774520 to DWORD 1? The original value will be backed up. This experimental workaround is not guaranteed to fix Code 43."
                : "Restore the original saved NVIDIA driver value? If another program changed it, that later edit will be preserved.")
                + "\n\nSave your work. Windows will need a restart if the setting changes.";
            if (MessageBox.Show(this, prompt, "NVIDIA eGPU Code 43", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            displayFixBusy = true;
            UpdateUi();
            bool changed = false;
            try
            {
                changed = await Task.Run(delegate { return apply ? NvidiaCode43Manager.Apply(a) : NvidiaCode43Manager.Restore(a); });
                lblNvidiaResult.Text = changed ? (apply ? "Registry fix applied. Restart and check Device Manager." : "Original value restored. Restart Windows.") : "No registry change needed; later edits preserved.";
                lblNvidiaResult.ForeColor = UI.Good;
                AppendLog(lblNvidiaResult.Text, UI.Good);
            }
            catch (Exception ex)
            {
                lblNvidiaResult.Text = "NVIDIA fix: " + ex.Message;
                lblNvidiaResult.ForeColor = UI.Bad;
                AppendLog(lblNvidiaResult.Text, UI.Bad);
                MessageBox.Show(this, lblNvidiaResult.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { displayFixBusy = false; UpdateUi(); }
            await ScanNvidiaAsync();
            if (changed) PromptRestart("NVIDIA Code 43 registry change");
        }

        static NumericUpDown CreateWattsControl(string name, int maximum)
        {
            return new NumericUpDown { AccessibleName = name, Minimum = 5, Maximum = maximum,
                DecimalPlaces = 0, Increment = 1, Value = 12, TextAlign = HorizontalAlignment.Center,
                AutoSize = false, BackColor = UI.Console, ForeColor = UI.Fg, BorderStyle = BorderStyle.FixedSingle };
        }

        static bool CustomSelected(ComboBox combo)
        {
            return combo.SelectedItem is LegionThermalMode && (LegionThermalMode)combo.SelectedItem == LegionThermalMode.Custom;
        }

        void UpdatePowerControls()
        {
            if (btnPowerEnable == null) return;
            bool available = !powerBusy && !powerStartupBusy && !running && !downloadingApp && !displayFixBusy;
            bool config = available && powerSession == null;
            btnPowerEnable.Enabled = config && (chkSteamGames.Checked || lstPowerGames.Items.Count != 0);
            btnPowerStop.Enabled = available && powerSession != null;
            cmbPowerIdle.Enabled = cmbPowerPluggedIn.Enabled = cmbPowerGaming.Enabled = chkSteamGames.Enabled = lstPowerGames.Enabled = config;
            wattsPowerIdle.Enabled = config && CustomSelected(cmbPowerIdle);
            wattsPowerPluggedIn.Enabled = config && CustomSelected(cmbPowerPluggedIn);
            wattsPowerGaming.Enabled = config && CustomSelected(cmbPowerGaming);
            // Disabled values belong to the saved Custom choice, not factory presets.
            wattsPowerIdle.Visible = CustomSelected(cmbPowerIdle);
            wattsPowerPluggedIn.Visible = CustomSelected(cmbPowerPluggedIn);
            wattsPowerGaming.Visible = CustomSelected(cmbPowerGaming);
            lblWattsIdle.Visible = CustomSelected(cmbPowerIdle);
            lblWattsPluggedIn.Visible = CustomSelected(cmbPowerPluggedIn);
            lblWattsGaming.Visible = CustomSelected(cmbPowerGaming);
            btnPowerAdd.Enabled = config;
            btnPowerRemove.Enabled = config && lstPowerGames.SelectedIndex >= 0;
            btnPowerEnable.BackColor = btnPowerEnable.Enabled ? UI.Accent : UI.CardBorder;
            btnPowerStop.BackColor = btnPowerStop.Enabled ? UI.Btn2 : UI.CardBorder;
            RefreshPowerTray();
            RefreshPowerStartupControl();
            RefreshAppUpdateButton();
        }

        void SavePowerSettings()
        {
            LegionThermalMode idle = (LegionThermalMode)cmbPowerIdle.SelectedItem;
            LegionThermalMode ac = (LegionThermalMode)cmbPowerPluggedIn.SelectedItem;
            LegionThermalMode gaming = (LegionThermalMode)cmbPowerGaming.SelectedItem;
            int batteryWatts = (int)wattsPowerIdle.Value, acWatts = (int)wattsPowerPluggedIn.Value,
                gamingWatts = (int)wattsPowerGaming.Value;
            if (idle != powerSettings.Idle || ac != powerSettings.PluggedIn || gaming != powerSettings.Gaming ||
                batteryWatts != powerSettings.IdleWatts || acWatts != powerSettings.PluggedInWatts || gamingWatts != powerSettings.GamingWatts)
                powerSettings.CustomApproved = false;
            powerSettings.Idle = idle;
            powerSettings.PluggedIn = ac;
            powerSettings.Gaming = gaming;
            powerSettings.IdleWatts = batteryWatts;
            powerSettings.PluggedInWatts = acWatts;
            powerSettings.GamingWatts = gamingWatts;
            powerSettings.DetectSteam = chkSteamGames.Checked;
            powerSettings.Games.Clear();
            foreach (string game in lstPowerGames.Items) powerSettings.Games.Add(game);
            powerSettings.Save();
        }

        void AddPowerGames()
        {
            if (powerSession != null || powerBusy) return;
            using (var dialog = new OpenFileDialog {
                Title = "Select the actual game executable(s), not the game launcher",
                Filter = "Game executable (*.exe)|*.exe", Multiselect = true, CheckFileExists = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                foreach (string name in dialog.FileNames)
                {
                    string path = GamePowerSettings.ExePath(name);
                    if (path != null && !lstPowerGames.Items.Cast<string>().Contains(path, StringComparer.OrdinalIgnoreCase))
                        lstPowerGames.Items.Add(path);
                }
            }
            SavePowerSettingsFromUi();
        }

        void SavePowerSettingsFromUi()
        {
            if (powerSession != null || powerBusy) return;
            try { SavePowerSettings(); }
            catch (Exception ex)
            {
                lblPowerStatus.Text = "Could not save preferences: " + ex.Message;
                lblPowerStatus.ForeColor = UI.Warn;
            }
            UpdatePowerControls();
        }

        void RefreshPowerTray()
        {
            if (powerTray == null) return;
            bool configured = powerSession != null;
            bool busy = powerBusy || powerStartupBusy || running || downloadingApp || displayFixBusy;
            string state = !configured ? "Stopped" : powerSession.Paused || (!powerBusy && !powerTimer.Enabled)
                ? "Paused / stopped" : powerSession.ObservedState.ToString();
            trayPowerStatus.Text = "Power mode: " + state;
            powerTray.Text = "Legion Go Control Center | " + (configured ? state : usb4ProtectionEnabled ? "USB4 protection" : state);
            trayStop.Enabled = configured && !busy && !trayExitRequested;
            trayExit.Available = configured;
            trayExit.Enabled = !busy && !trayExitRequested;
            trayExitOnly.Enabled = !busy && !trayExitRequested;
            trayExitOnly.Text = configured ? "Exit only (keep current mode)" : "Exit";
            trayUsb4Protection.Available = usb4ProtectionEnabled;
            trayUsb4Protection.Text = usb4ProtectionIssue == null ? "USB4 restart check: enabled" : "USB4 restart check: needs attention";
            trayAppUpdate.Available = appUpdate != null && appUpdate.Available;
            if (trayAppUpdate.Available) trayAppUpdate.Text = "App update available (v" + appUpdate.Version.ToString(3) + ")";
            if (!HasBackgroundMonitor && !inPowerTray) powerTray.Visible = false;
        }

        bool EnsurePowerTray()
        {
            try
            {
                if (powerTray == null)
                {
                    powerTrayMenu = new ContextMenuStrip();
                    trayPowerStatus = new ToolStripMenuItem("Power mode") { Enabled = false };
                    var open = new ToolStripMenuItem("Open Control Center");
                    trayAppUpdate = new ToolStripMenuItem("App update available") { Visible = false };
                    trayAppUpdate.Click += delegate { RestoreFromPowerTray(); SelectPage(1); };
                    trayUsb4Protection = new ToolStripMenuItem("USB4 restart check") { Visible = false };
                    trayUsb4Protection.Click += async delegate { await OpenUsb4SettingsAsync(); };
                    trayStop = new ToolStripMenuItem("Stop && restore");
                    trayExit = new ToolStripMenuItem("Exit && restore");
                    trayExitOnly = new ToolStripMenuItem("Exit only (keep current mode)");
                    powerTrayMenu.Items.AddRange(new ToolStripItem[] { trayPowerStatus, new ToolStripSeparator(), open, trayAppUpdate, trayUsb4Protection, trayStop, trayExit, trayExitOnly });
                    open.Click += delegate { RestoreFromPowerTray(); };
                    trayStop.Click += async delegate { RestoreFromPowerTray(); await StopPowerAsync(); };
                    trayExit.Click += delegate { RequestTrayExit(false); };
                    trayExitOnly.Click += delegate { RequestTrayExit(true); };
                    powerTray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, ContextMenuStrip = powerTrayMenu };
                    powerTray.DoubleClick += delegate { RestoreFromPowerTray(); };
                    powerTray.BalloonTipClicked += async delegate
                    {
                        RestoreFromPowerTray();
                        if (usb4ProtectionEnabled && usb4ProtectionIssue != null) await OpenUsb4SettingsAsync();
                        else if (appUpdate != null && appUpdate.Available) SelectPage(1);
                    };
                }
                RefreshPowerTray();
                powerTray.Visible = true;
                return true;
            }
            catch (Exception ex)
            {
                AppendLog("Could not open the system tray: " + ex.Message, UI.Warn);
                return false;
            }
        }

        void RequestTrayExit(bool keepCurrentMode)
        {
            if (trayExitRequested || powerBusy || powerStartupBusy || running || downloadingApp || displayFixBusy) return;
            trayExitRequested = true;
            trayExitWithoutRestore = keepCurrentMode;
            RestoreFromPowerTray();
            Close();
        }

        internal static bool ShouldSkipPowerRestore(CloseReason reason, bool exitRequested, bool keepCurrentMode)
        {
            return reason == CloseReason.UserClosing && exitRequested && keepCurrentMode;
        }

        internal static bool ShouldKeepPowerInTray(CloseReason reason, bool configured, bool exitRequested, bool otherBusy)
        {
            return reason == CloseReason.UserClosing && configured && !exitRequested && !otherBusy;
        }

        bool HideToPowerTray()
        {
            if (!HasBackgroundMonitor || !EnsurePowerTray()) return false;
            if (WindowState != FormWindowState.Minimized) powerWindowState = WindowState;
            inPowerTray = true;
            Hide();
            if (!trayHintShown)
            {
                trayHintShown = true;
                ShowTrayNotification("Control Center is running in the system tray",
                    "Open Control Center or choose Exit from the tray icon to stop background monitoring.", ToolTipIcon.Info);
            }
            return true;
        }

        void ShowTrayNotification(string title, string message, ToolTipIcon icon)
        {
            try { if (powerTray != null && powerTray.Visible) powerTray.ShowBalloonTip(4000, title, message, icon); }
            catch { } // Notifications can be disabled or unavailable.
        }

        void RestoreFromPowerTray()
        {
            inPowerTray = false;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = powerWindowState;
            Activate();
            BringToFront();
        }

        void DisposePowerTray()
        {
            if (powerTray != null)
            {
                powerTray.Visible = false;
                powerTray.Dispose();
                powerTray = null;
            }
            if (powerTrayMenu != null)
            {
                powerTrayMenu.Dispose();
                powerTrayMenu = null;
            }
        }

        void RefreshPowerStartupControl()
        {
            if (chkPowerStartup == null) return;
            updatingStartupCheckbox = true;
            try
            {
                string path = Application.ExecutablePath;
                bool current = PowerStartupManager.TargetsPath(path, powerStartup);
                bool other = powerStartup != null && powerStartup.Present && !current;
                chkPowerStartup.Checked = PowerStartupManager.IsConfiguredFor(path, powerStartup);
                chkPowerStartup.Text = other ? "Start monitoring with Windows (move from old copy)" : "Start monitoring with Windows";
                chkPowerStartup.Enabled = powerStartup != null && !powerStartupBusy && !powerBusy &&
                    !running && !downloadingApp && !displayFixBusy &&
                    (powerStartup.Present || (powerSession != null && !powerSession.Paused));
                if (detailTips != null)
                    detailTips.SetToolTip(chkPowerStartup, powerStartup == null ? "Windows startup status could not be verified." :
                        powerStartup.Present ? (other ? "Startup points to a different copy. Check to move it to this app.\n" : "") +
                            "Startup executable: " + powerStartup.Path +
                            (powerStartup.LastResult.HasValue ? "\nLast run result: 0x" + unchecked((uint)powerStartup.LastResult.Value).ToString("X8") : "") :
                        "Enable automatic switching first. Windows startup requires a protected Program Files installation.");
            }
            finally { updatingStartupCheckbox = false; }
        }

        async Task ReadPowerStartupAsync()
        {
            powerStartupBusy = true;
            UpdatePowerControls();
            try
            {
                powerStartup = await Task.Run(() => PowerStartupManager.ReadState());
                if (powerStartup.Present)
                {
                    AppendLog("Windows startup executable: " + powerStartup.Path +
                        (powerStartup.LastResult.HasValue ? " | Last task result: 0x" + unchecked((uint)powerStartup.LastResult.Value).ToString("X8") : ""),
                        PowerStartupManager.TargetsPath(Application.ExecutablePath, powerStartup) ? UI.Muted : UI.Warn);
                }
            }
            catch (Exception ex)
            {
                powerStartup = null;
                AppendLog("Could not verify Automatic Power Mode startup task: " + ex.Message, UI.Warn);
            }
            finally { powerStartupBusy = false; UpdatePowerControls(); }
        }

        async Task ChangePowerStartupAsync(bool requested)
        {
            if (updatingStartupCheckbox || powerStartupBusy || powerStartup == null) return;
            string executable = Application.ExecutablePath;
            if (requested == PowerStartupManager.IsConfiguredFor(executable, powerStartup)) return;
            string previousPath = requested && powerStartup.Present && !PowerStartupManager.TargetsPath(executable, powerStartup)
                ? powerStartup.Path : null;
            string prompt = requested
                ? "Start automatic power switching at every sign-in to this Windows account?\n\n"
                    + "Task Scheduler will run this app with its required administrator privileges, initially minimized to the visible system tray. "
                    + "Only a protected Program Files installation is allowed. No password is stored. Turn this option off to remove the sign-in task."
                : "Remove the Automatic Power Mode sign-in task? This does not stop monitoring in the current session.";
            if (previousPath != null)
                prompt = "Move the existing Windows startup task to this copy?\n\nOld executable:\n" + previousPath +
                    "\n\nNew executable:\n" + executable + "\n\n" + prompt;
            if (MessageBox.Show(this, prompt, "Start with Windows", MessageBoxButtons.YesNo,
                MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                RefreshPowerStartupControl(); return;
            }
            powerStartupBusy = true;
            UpdatePowerControls();
            try
            {
                powerStartup = await Task.Run(() => PowerStartupManager.SetEnabled(executable, requested, previousPath));
                AppendLog(requested ? "Automatic Power Mode will start at Windows sign-in." :
                    "Automatic Power Mode startup task removed.", UI.Good);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Start with Windows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                AppendLog("Windows startup change failed: " + ex.Message, UI.Warn);
                powerStartup = null;
            }
            finally { powerStartupBusy = false; UpdatePowerControls(); }
            if (powerStartup == null) await ReadPowerStartupAsync();
        }

        void RememberPowerResume(bool enabled)
        {
            if (powerSettings.ResumeOnLaunch == enabled) return;
            try { powerSettings.SetResumeOnLaunch(enabled); }
            catch (Exception ex)
            {
                AppendLog("Could not save the power monitoring resume preference: " + ex.Message, UI.Warn);
                MessageBox.Show(this, "Could not save the automatic switching preference. Review the setting next time you open Control Center.\n\n" + ex.Message,
                    "Automatic Power Mode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void ShowPowerSession()
        {
            if (powerSession == null) return;
            if (powerSession.Paused)
            {
                lblPowerStatus.Text = "Paused: " + powerSession.PauseReason;
                lblPowerStatus.ForeColor = UI.Warn;
                powerTimer.Stop();
                RememberPowerResume(false);
                if (powerSettings.UsesCustom && !string.IsNullOrEmpty(powerSession.PauseDiagnostic))
                {
                    try { powerSettings.CustomApproved = false; powerSettings.Save(); }
                    catch (Exception ex) { AppendLog("Could not save Custom approval state: " + ex.Message, UI.Warn); }
                }
                AppendLog("Automatic Power Mode paused: " + powerSession.PauseReason, UI.Warn);
                if (!string.IsNullOrEmpty(powerSession.PauseDiagnostic))
                    AppendLog(powerSession.PauseDiagnostic, UI.Muted);
                RefreshPowerTray();
                if (inPowerTray && powerTray != null)
                    ShowTrayNotification("Automatic Power Mode paused", "Open the tray icon to review the reason.", ToolTipIcon.Warning);
                return;
            }
            lblPowerStatus.Text = "Monitoring | " + powerSession.ObservedState + " | " + powerSession.PowerSourceInfo + " | " +
                (powerSession.Game == null ? "No game | " + powerSession.DetectionInfo : "Game: " + powerSession.Game);
            lblPowerStatus.ForeColor = UI.Good;
            RefreshPowerTray();
        }

        async Task StartPowerAsync(bool startup = false, bool resume = false)
        {
            if (powerSession != null || powerBusy || powerStartupBusy || running || downloadingApp || displayFixBusy ||
                !btnPowerEnable.Enabled) return;
            if (!startup && !resume && MessageBox.Show(this, "Enable automatic Lenovo thermal mode switching, including when you reopen Control Center?\n\n"
                + "The tool uses Quiet, Balanced, Performance, Custom and optionally Eco (12 W) for battery desktop. "
                + (CustomSelected(cmbPowerIdle) || CustomSelected(cmbPowerPluggedIn) || CustomSelected(cmbPowerGaming) ||
                    object.Equals(cmbPowerIdle.SelectedItem, LegionThermalMode.Eco)
                    ? "EXPERIMENTAL: Eco and Custom use Lenovo WMI to set all three power limits (SPL/SPPT/FPPT) to the chosen wattage. The app verifies the limits, returns to a factory preset on an applying failure when possible, and pauses instead of fighting external changes. Keep Legion Space available to select a factory preset manually if needed.\n\n" : "")
                + "It checks running games every second and switches as soon as one is detected, returns after 12 seconds without a game to the desktop preset for the current power source (battery or plugged in), responds to power-source changes while on the desktop, "
                + "and restores the original mode when stopped. Automatic detection uses game libraries and foreground fullscreen/borderless windows; it may miss some games or detect other fullscreen apps. If you manually change modes (including via Legion Space), monitoring pauses. Closing or minimizing the window keeps the app in the system tray. Use Exit & restore to quit and restore the original mode, or Exit only to keep the current mode. "
                + "This is experimental and does not change Windows power plans, fan curves or voltage settings. Exit only remembers monitoring; Stop & restore and Exit & restore forget it.",
                "Automatic Power Mode", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            powerBusy = true;
            lblPowerStatus.Text = "Checking Lenovo firmware interface...";
            lblPowerStatus.ForeColor = UI.Muted;
            UpdateUi();
            try
            {
                SavePowerSettings();
                if (powerSettings.UsesCustom)
                {
                    if ((startup || resume) && !powerSettings.CustomApproved)
                        throw new InvalidOperationException("Review the new Custom/Eco power limits and enable automatic switching manually once.");
                    if (!startup && !resume)
                    {
                        powerSettings.CustomApproved = true;
                        powerSettings.Save();
                    }
                }
                powerSession = await Task.Run(delegate
                {
                    var session = new GamePowerSession(powerSettings);
                    session.Tick();
                    return session;
                });
                ShowPowerSession();
                if (!powerSession.Paused)
                {
                    RememberPowerResume(true);
                    powerTimer.Start();
                    EnsurePowerTray();
                }
                if (startup)
                {
                    if (powerSession.Paused || !HideToPowerTray()) RestoreFromPowerTray();
                }
            }
            catch (Exception ex)
            {
                RememberPowerResume(false);
                if (powerSettings.UsesCustom && powerSettings.CustomApproved)
                {
                    try { powerSettings.CustomApproved = false; powerSettings.Save(); }
                    catch (Exception saveError) { AppendLog("Could not save Custom approval state: " + saveError.Message, UI.Warn); }
                }
                lblPowerStatus.Text = "Unavailable: " + ex.Message;
                lblPowerStatus.ForeColor = UI.Warn;
                AppendLog(lblPowerStatus.Text, UI.Warn);
                if (startup) RestoreFromPowerTray();
            }
            finally { powerBusy = false; UpdateUi(); }
        }

        async Task TickPowerAsync()
        {
            if (powerSession == null || powerSession.Paused || powerBusy || powerStartupBusy || running || downloadingApp || displayFixBusy) return;
            powerBusy = true;
            var finished = new TaskCompletionSource<bool>();
            powerTickFinished = finished;
            UpdatePowerControls();
            try
            {
                ThermalState before = powerSession.ExpectedState;
                await Task.Run(delegate { powerSession.Tick(); });
                if (!before.Equals(powerSession.ExpectedState))
                    AppendLog("Automatic Power Mode: " + before + " -> " + powerSession.ExpectedState, UI.Good);
                ShowPowerSession();
            }
            finally
            {
                powerBusy = false;
                powerTickFinished = null;
                try { UpdatePowerControls(); }
                finally { finished.TrySetResult(true); }
            }
        }

        async Task<bool> StopPowerAsync(bool forAppUpdate = false)
        {
            if (powerSession == null) return true;
            if (powerBusy || powerStartupBusy) return false;
            bool rememberedActive = powerSettings.ResumeOnLaunch && !powerSession.Paused && powerTimer.Enabled;
            powerBusy = true;
            powerTimer.Stop();
            if (!forAppUpdate) RememberPowerResume(false);
            UpdatePowerControls();
            try
            {
                var result = await Task.Run(delegate
                {
                    bool restored;
                    string message = powerSession.Stop(out restored);
                    return Tuple.Create(message, restored);
                });
                RememberPowerResume(GamePowerPolicy.KeepResumeAfterStop(forAppUpdate, rememberedActive, result.Item2));
                lblPowerStatus.Text = result.Item1;
                lblPowerStatus.ForeColor = UI.Good;
                AppendLog(result.Item1, UI.Good);
                powerSession = null;
                return true;
            }
            catch (Exception ex)
            {
                RememberPowerResume(false);
                lblPowerStatus.Text = "Monitoring stopped; could not restore: " + ex.Message;
                lblPowerStatus.ForeColor = UI.Warn;
                if (forAppUpdate)
                {
                    AppendLog("App update cancelled: could not safely stop power monitoring. " + ex.Message, UI.Warn);
                    MessageBox.Show(this, "Update cancelled. Could not verify or restore the original power mode: " + ex.Message
                        + "\n\nReview Power mode before retrying.", "Automatic Power Mode",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                if (MessageBox.Show(this, "Could not verify or restore the original mode: " + ex.Message
                    + "\n\nStop monitoring without restoring? You can change the thermal mode in Legion Space manually.",
                    "Automatic Power Mode", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                {
                    powerSession = null;
                    lblPowerStatus.Text = "Stopped without restoration. Set the desired mode in Legion Space.";
                    return true;
                }
                return false;
            }
            finally { powerBusy = false; UpdateUi(); }
        }

        void FitWindowToScreen()
        {
            if (WindowState != FormWindowState.Normal) return;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(MinimumSize.Width, wa.Width), Math.Min(MinimumSize.Height, wa.Height));
            Size = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));
            Location = new Point(Math.Max(wa.Left, Math.Min(Left, wa.Right - Width)),
                Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height)));
        }

        // ------------------------------------------------------------ events / window glue

        void WireEvents()
        {
            btnBrowse.Click += delegate { BrowseForInstaller(); };
            btnReleases.Click += delegate { OpenDriverPicker(null); };
            btnCheckUpdates.Click += async delegate { await CheckUpdatesAsync(); };
            btnDriverUpdate.Click += delegate
            {
                if (driverUpdate != null && driverUpdate.Releases != null)
                    OpenDriverPicker(driverUpdate.Releases);
            };
            btnAppUpdate.Click += async delegate { await DownloadAppAsync(); };
            btnRun.Click += delegate { StartRun(); };
            btnCancel.Click += delegate { CancelRun(); };
            btnLog.Click += delegate { OpenLog(); };
            btnDisplayFixAuto.Click += async delegate { await EnableDisplayFixAsync(); };
            btnDisplayFixDisable.Click += async delegate { await DisableDisplayFixAsync(); };
            btnUsb4Enable.Click += async delegate { await RunUsb4FixAsync(true); };
            btnUsb4Restore.Click += async delegate { await RunUsb4FixAsync(false); };
            btnUsb4Recovery.Click += delegate { SaveUsb4RecoveryGuide(); };
            chkUsb4Protection.CheckedChanged += delegate { ChangeUsb4Protection(); };
            btnUsb4Check.Click += delegate { CheckUsb4StatusManually(); };
            btnAmdUsbTab.Click += async delegate { await OpenNvidiaViewAsync(false); };
            btnNvidiaTab.Click += async delegate { await OpenNvidiaViewAsync(true); };
            btnNvidiaScan.Click += async delegate { await ScanNvidiaAsync(); };
            cmbNvidiaAdapter.SelectedIndexChanged += async delegate
            {
                if (displayFixBusy) return;
                displayFixBusy = true;
                UpdateUi();
                try { await ReadNvidiaSelectionAsync(); }
                finally { displayFixBusy = false; UpdateUi(); }
            };
            btnNvidiaApply.Click += async delegate { await RunNvidiaFixAsync(true); };
            btnNvidiaRestore.Click += async delegate { await RunNvidiaFixAsync(false); };
            btnPowerEnable.Click += async delegate { await StartPowerAsync(); };
            btnPowerStop.Click += async delegate { await StopPowerAsync(); };
            btnPowerAdd.Click += delegate { AddPowerGames(); };
            btnPowerRemove.Click += delegate
            {
                if (powerSession == null && !powerBusy && lstPowerGames.SelectedIndex >= 0)
                {
                    lstPowerGames.Items.RemoveAt(lstPowerGames.SelectedIndex);
                    SavePowerSettingsFromUi();
                }
            };
            lstPowerGames.SelectedIndexChanged += delegate { UpdatePowerControls(); };
            cmbPowerIdle.SelectedIndexChanged += delegate { SavePowerSettingsFromUi(); };
            cmbPowerPluggedIn.SelectedIndexChanged += delegate { SavePowerSettingsFromUi(); };
            cmbPowerGaming.SelectedIndexChanged += delegate { SavePowerSettingsFromUi(); };
            wattsPowerIdle.ValueChanged += delegate { SavePowerSettingsFromUi(); };
            wattsPowerPluggedIn.ValueChanged += delegate { SavePowerSettingsFromUi(); };
            wattsPowerGaming.ValueChanged += delegate { SavePowerSettingsFromUi(); };
            chkSteamGames.CheckedChanged += delegate { SavePowerSettingsFromUi(); };
            chkPowerStartup.CheckedChanged += async delegate { await ChangePowerStartupAsync(chkPowerStartup.Checked); };
            Resize += delegate
            {
                if (WindowState != FormWindowState.Minimized) powerWindowState = WindowState;
                else if (!inPowerTray && HasBackgroundMonitor && !running && !downloadingApp && !displayFixBusy && !powerStartupBusy && !trayExitRequested)
                    HideToPowerTray();
            };
            powerTimer = new Timer { Interval = GamePowerPolicy.PollIntervalMs };
            powerTimer.Tick += async delegate { await TickPowerAsync(); };
            btnDonate.Click += delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://www.paypal.me/omarrana652") { UseShellExecute = true });
                }
                catch
                {
                    MessageBox.Show(this, "Could not open your browser. You can visit https://www.paypal.me/omarrana652 manually.",
                        "Buy me a coffee", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            EventHandler modeChanged = delegate { UpdateUi(); };
            rbFull.CheckedChanged += modeChanged;
            rbSoft.CheckedChanged += modeChanged;
            rbPatch.CheckedChanged += modeChanged;
            rbRevert.CheckedChanged += modeChanged;
            cmbDevice.SelectedIndexChanged += async delegate
            {
                UpdateUi();
                if (IsHandleCreated && Visible)
                {
                    driverUpdate = null;
                    lblDriverVersion.Text = "Installed driver: check again for this device";
                    lblDriverUpdate.Text = "AMD release: check again for this device";
                    driverGeneration++;
                    UpdateUi();
                    await CheckUpdatesAsync();
                }
            };

            txtPath.TextChanged += delegate { if (!running) ValidatePathHint(false); };

            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (!running && !downloadingApp && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                if (running || downloadingApp) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && files[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    txtPath.Text = files[0];
                    if (rbPatch.Checked || rbRevert.Checked) rbFull.Checked = true;
                }
            };

            Shown += async delegate
            {
                FitWindowToScreen();
                LoadUsb4Protection();
                await ReadPowerStartupAsync();
                if (IsDisposed) return;
                if (startPowerAtSignIn)
                {
                    try
                    {
                        string executable = Application.ExecutablePath;
                        bool allowed = await Task.Run(() => PowerStartupManager.CanStartMonitoring(executable, powerStartup));
                        if (allowed)
                        {
                            await StartPowerAsync(true);
                            if (powerSession == null) RestoreFromPowerTray();
                        }
                        else
                        {
                            RestoreFromPowerTray();
                            AppendLog("Automatic Power Mode startup not started: no verified sign-in task targets this executable.", UI.Warn);
                        }
                    }
                    catch (Exception ex)
                    {
                        RestoreFromPowerTray();
                        AppendLog("Automatic Power Mode startup not started: " + ex.Message, UI.Warn);
                    }
                }
                else if (powerSettings.ResumeOnLaunch && powerSession == null)
                {
                    await StartPowerAsync(false, true);
                    if (powerSession == null)
                        AppendLog("Could not resume automatic switching; review Power mode and enable it again.", UI.Warn);
                }
                // Only remove a known previous application after the new UI starts.
                string backupWarning = await Task.Run(() => AppUpdates.CleanupPrevious(Application.ExecutablePath));
                if (!string.IsNullOrEmpty(backupWarning) && !IsDisposed) AppendLog(backupWarning, UI.Warn);
                if (!IsDisposed) await CheckUpdatesAsync(true);
            };

            clock = new Timer();
            clock.Interval = 1000;
            clock.Tick += delegate
            {
                TimeSpan t = DateTime.Now - started;
                lblTime.Text = string.Format("{0:00}:{1:00}", (int)t.TotalMinutes, t.Seconds);
            };

            FormClosing += async delegate(object s, FormClosingEventArgs e)
            {
                // Ordinary shutdown is checked in WM_QUERYENDSESSION. Do not
                // stop monitors at query time: another app may cancel shutdown.
                if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing)
                    return;
                if (ShouldKeepPowerInTray(e.CloseReason, HasBackgroundMonitor, trayExitRequested || PendingAppRestart != null,
                    running || downloadingApp || displayFixBusy || powerStartupBusy))
                {
                    e.Cancel = true;
                    if (HideToPowerTray()) return;
                    // If the tray cannot be created, stay visible instead of disappearing.
                    RestoreFromPowerTray();
                    MessageBox.Show(this, "The system tray is unavailable. Stop power monitoring or uncheck USB4 Boot Protection before closing.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (powerBusy || powerStartupBusy)
                {
                    trayExitRequested = trayExitWithoutRestore = false;
                    e.Cancel = true;
                    MessageBox.Show(this, "Please wait for the thermal-mode check to finish.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (running || downloadingApp || displayFixBusy)
                {
                    trayExitRequested = trayExitWithoutRestore = false;
                    e.Cancel = true;
                    MessageBox.Show(this, displayFixBusy ? "Please wait for the eGPU or USB4 operation to finish." : downloadingApp ? "Please wait for the app download to finish." : "An operation is still running. Press Cancel first if you really want to stop it.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (ShouldSkipPowerRestore(e.CloseReason, trayExitRequested, trayExitWithoutRestore))
                {
                    // This is an explicit user choice, never the default close path.
                    // Busy operations were rejected above; no hardware tick can race this.
                    if (powerSession != null)
                        RememberPowerResume(!powerSession.Paused && powerTimer.Enabled);
                    powerTimer.Stop();
                    powerSession = null;
                    AppendLog("Exit only selected: keeping the current Lenovo mode and the saved automatic switching preference.", UI.Muted);
                    return;
                }
                if (powerSession != null)
                {
                    e.Cancel = true;
                    if (await StopPowerAsync()) Close();
                    else
                    {
                        trayExitRequested = trayExitWithoutRestore = false;
                        RefreshPowerTray();
                    }
                }
            };
            FormClosed += delegate { DisposePowerTray(); if (powerTimer != null) { powerTimer.Stop(); powerTimer.Dispose(); } StopUsb4UpdateWatch(); ClearUsb4ShutdownReason(); CleanupTemp(); if (detailTips != null) detailTips.Dispose(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitWindowToScreen();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
            }
            catch { }
            try
            {
                // Allow drag & drop from a non-elevated Explorer into this elevated window.
                ChangeWindowMessageFilterEx(Handle, 0x233, 1, IntPtr.Zero);
                ChangeWindowMessageFilterEx(Handle, 0x49, 1, IntPtr.Zero);
                ChangeWindowMessageFilterEx(Handle, 0x4A, 1, IntPtr.Zero);
            }
            catch { }
        }

        // ------------------------------------------------------------ update checks

        async Task CheckUpdatesAsync(bool startup = false)
        {
            if (checkingUpdates || running || downloadingApp) return;
            checkingUpdates = true;
            int device = cmbDevice.SelectedIndex;
            int generation = driverGeneration;
            bool go2 = device <= 0;
            driverUpdate = null;
            appUpdate = null;
            lblDriverVersion.Text = "Detecting installed Windows driver...";
            lblDriverUpdate.Text = "Checking AMD release notes...";
            lblDriverUpdate.ForeColor = UI.Muted;
            lblAppUpdate.Text = "App v" + AppUpdates.CurrentVersion.ToString(3) + " - checking GitHub...";
            lblAppUpdate.ForeColor = UI.Muted;
            UpdateUi();
            try
            {
                // Both checks run independently; the GUI stays responsive.
                await Task.WhenAll(CheckDriverAsync(go2, device, generation), CheckAppAsync(startup));
            }
            catch (Exception ex)
            {
                if (!IsDisposed) AppendLog("Update check failed: " + ex.Message, UI.Warn);
            }
            finally
            {
                checkingUpdates = false;
                if (!IsDisposed) UpdateUi();
            }
            NotifyDriverUpdate(device, generation, startup);
            NotifyAppUpdate();
        }

        void NotifyDriverUpdate(int device, int generation, bool startup)
        {
            // Give startup feedback only for a confirmed driver comparison.
            if (!CanShowDriverResult(device, generation) || (!Visible && !inPowerTray) || !Enabled ||
                downloadingApp || displayFixBusy || checkedDevice != device ||
                driverUpdate == null || driverUpdate.Releases == null ||
                driverUpdate.Releases.Count == 0) return;

            bool currentAtStartup = startup && driverUpdate.Current && !driverUpdate.Available && !driverUpdate.Potential;
            if (!driverUpdate.Available && !currentAtStartup) return;
            string latest = Convert.ToString(driverUpdate.Releases[0].Version);
            if (string.IsNullOrWhiteSpace(latest) || driverUpdate.Installed == null) return;
            string installed = driverUpdate.MatchedRelease == null ? driverUpdate.Installed.Description : Convert.ToString(driverUpdate.MatchedRelease);
            if (inPowerTray)
            {
                if (currentAtStartup)
                    ShowTrayNotification("AMD driver up to date", "Installed: " + installed + " | Latest: " + latest, ToolTipIcon.Info);
                else if (driverUpdate.Available && notifiedDriverReleases.Add(latest))
                    ShowTrayNotification("AMD driver update available", "Installed: " + installed + " | Latest: " + latest + ". Open Control Center to review.", ToolTipIcon.Info);
                return;
            }
            if (currentAtStartup)
            {
                MessageBox.Show(this, "Your AMD graphics driver is up to date!\n\nInstalled: " + installed
                    + "\nLatest AMD release: " + latest, "AMD driver up to date",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!driverUpdate.Available || !notifiedDriverReleases.Add(latest)) return;
            string message = "A newer AMD Adrenalin driver is available!\n\n" +
                "Installed: " + installed + "\n" +
                "Available: " + latest + "\n\n" +
                "Driver availability does not guarantee handheld compatibility.\n" +
                "Open the Updates view to review the available release?";
            if (MessageBox.Show(this, message, "AMD driver update available", MessageBoxButtons.YesNo,
                MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                SelectPage(1);
        }

        internal static bool TryMarkAppUpdateNotified(AppUpdate update, HashSet<Version> notified)
        {
            // A stable newer version may be announced before its downloadable asset
            // has been published. The existing updater still requires asset validation.
            return update != null && update.Available && notified.Add(update.Version);
        }

        void NotifyAppUpdate()
        {
            if (IsDisposed || running || downloadingApp || displayFixBusy ||
                checkingUpdates || (!Visible && !inPowerTray) || !Enabled) return;
            AppUpdate update = appUpdate;
            if (!TryMarkAppUpdateNotified(update, notifiedAppVersions)) return;

            string installed = AppUpdates.CurrentVersion.ToString(3);
            string latest = update.Version.ToString(3);
            string versions = "Installed: v" + installed + "\nAvailable: v" + latest;
            string instructions = update.CanDownload ? "Review the update in the Updates view."
                : "Verified download not listed yet; see GitHub Releases.";
            if (powerSession != null && update.CanDownload) instructions += " Power monitoring will be stopped safely after confirmation.";
            if (inPowerTray)
            {
                ShowTrayNotification("Control Center update available",
                    "v" + installed + " → v" + latest + ". " + instructions, ToolTipIcon.Info);
                return;
            }
            if (MessageBox.Show(this, "A new version of Legion Go Control Center is available!\n\n" +
                versions + "\n\n" + instructions + "\n\nOpen the Updates view?",
                "Control Center update available", MessageBoxButtons.YesNo,
                MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                SelectPage(1);
        }

        async Task CheckAppAsync(bool startup)
        {
            AppUpdate result = await Task.Run(() => startup
                ? AppUpdates.CheckWithDnsRetry(AppUpdates.Check, () => System.Threading.Thread.Sleep(5000))
                : AppUpdates.Check());
            if (IsDisposed) return;
            appUpdate = result;
            lblAppUpdate.Text = "App v" + AppUpdates.CurrentVersion.ToString(3) +
                (result.Version == null ? "" : " | GitHub v" + result.Version.ToString(3)) + " - " + result.Status;
            lblAppUpdate.ForeColor = result.Available ? UI.Warn : UI.Muted;
            AppendLog(lblAppUpdate.Text, lblAppUpdate.ForeColor);
        }

        bool CanShowDriverResult(int device, int generation)
        {
            return !IsDisposed && !running && device == cmbDevice.SelectedIndex && generation == driverGeneration;
        }

        async Task CheckDriverAsync(bool go2, int device, int generation)
        {
            InstalledDriver installed = await Task.Run(() =>
            {
                try { return InstalledDriver.Read(go2); }
                catch (Exception ex) { return new InstalledDriver { Description = "Detection failed: " + ex.Message }; }
            });
            if (!CanShowDriverResult(device, generation)) return;

            // Show the local version without waiting for the Internet.
            lblDriverVersion.Text = "Installed driver: " + installed.Description;
            DriverUpdate result = await Task.Run(() => DriverUpdate.Check(installed));
            if (!CanShowDriverResult(device, generation)) return;

            checkedDevice = device;
            driverUpdate = result;
            lblDriverVersion.Text = "Installed driver: " + result.Installed.Description +
                (result.MatchedRelease == null ? "" : " | Adrenalin " + result.MatchedRelease);
            lblDriverUpdate.Text = (result.Releases == null || result.Releases.Count == 0 ? "" : "Latest AMD: " + result.Releases[0].Version + " - ") + result.Status;
            lblDriverUpdate.ForeColor = (result.Available || result.Potential) ? UI.Warn : result.Current ? UI.Good : UI.Muted;
            AppendLog(lblDriverVersion.Text, UI.Muted);
            AppendLog(lblDriverUpdate.Text, lblDriverUpdate.ForeColor);
        }

        void OpenDriverPicker(List<AmdRelease> cached)
        {
            if (running || downloadingApp) return;
            using (AmdReleasePicker picker = new AmdReleasePicker(cached))
                if (picker.ShowDialog(this) == DialogResult.OK)
                {
                    txtPath.Text = picker.DownloadedFile;
                    if (rbPatch.Checked || rbRevert.Checked) rbFull.Checked = true;
                    SelectPage(0);
                }
        }

        internal static bool CanInvokeAppUpdate(bool operationBusy, bool startupBusy, bool modeBusy, bool tickInProgress, AppUpdate update)
        {
            return !operationBusy && !startupBusy && (!modeBusy || tickInProgress) && update != null && update.Available;
        }

        bool CanInvokeAppUpdate()
        {
            return CanInvokeAppUpdate(running || downloadingApp || checkingUpdates || displayFixBusy || PendingAppRestart != null,
                powerStartupBusy, powerBusy, powerTickFinished != null, appUpdate);
        }

        void RefreshAppUpdateButton()
        {
            if (btnAppUpdate == null) return;
            btnAppUpdate.Enabled = CanInvokeAppUpdate();
            btnAppUpdate.BackColor = btnAppUpdate.Enabled ? UI.Accent : UI.CardBorder;
            btnAppUpdate.Text = appUpdate != null && appUpdate.Available && !appUpdate.CanDownload ? "GitHub releases" : "Update && Restart";
        }

        async Task DownloadAppAsync()
        {
            if (!CanInvokeAppUpdate()) return;
            AppUpdate update = appUpdate;
            if (!update.CanDownload)
            {
                try { Process.Start(new ProcessStartInfo(AppUpdates.ReleasesPage) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                return;
            }

            string executable = Application.ExecutablePath;
            if (MessageBox.Show(this, "Update Legion Go Control Center to v" + update.Version.ToString(3)
                + "?\n\nThis replaces the current executable in place and reopens the application. No driver or eGPU settings are changed."
                + (powerSession != null ? "\n\nAutomatic Power Mode will stop safely before replacement, restoring the original mode where appropriate. If active and safely restored, monitoring will resume when the updated app opens." : "")
                + "\n\nCurrent file: " + executable
                + "\n\nThe release is unsigned. Windows security checks remain enabled.",
                "Update and restart", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            // A modal confirmation can pump messages. Recheck state before
            // claiming the update operation; no new thermal ticks begin while downloading.
            if (!CanInvokeAppUpdate() || appUpdate != update) return;

            downloadingApp = true;
            UpdateUi();
            lblAppUpdate.Text = "Downloading app update...";
            IProgress<string> progress = new Progress<string>(message => {
                if (!IsDisposed) lblAppUpdate.Text = message;
            });
            string stage = null;
            bool installed = false;
            bool ownsStage = false;
            try
            {
                TaskCompletionSource<bool> currentTick = powerTickFinished;
                if (currentTick != null) await currentTick.Task;
                stage = AppUpdates.CreateStagingPath(executable);
                await Task.Run(() => AppUpdates.Download(update, stage,
                    (done, total) => progress.Report("Downloading app: " + (100 * done / total) + "%")));
                ownsStage = true;
                lblAppUpdate.Text = "Verifying update with Windows security...";
                // Use the Windows Attachment Manager on the UI thread, including any required prompt.
                AppUpdates.CheckDownloadedAttachment(update, stage, Handle);
                // Only stop the existing session after the download has passed
                // Windows security checks. A failed download leaves it intact.
                if (powerSession != null)
                {
                    lblAppUpdate.Text = "Stopping power monitoring safely...";
                    if (!await StopPowerAsync(true))
                    {
                        lblAppUpdate.Text = "Update cancelled: review Power mode and retry.";
                        lblAppUpdate.ForeColor = UI.Warn;
                        return;
                    }
                    AppendLog(powerSettings.ResumeOnLaunch
                        ? "Power monitoring stopped for app update; it will resume when Control Center reopens."
                        : "Power monitoring stopped for app update. Enable it again if desired.", UI.Muted);
                }
                await Task.Run(() => AppUpdates.InstallInPlace(update, executable, stage));
                installed = true;
                PendingAppRestart = update;
                PendingAppRestartPath = executable;
                lblAppUpdate.Text = "App updated. Restarting...";
                lblAppUpdate.ForeColor = UI.Good;
            }
            catch (Exception ex)
            {
                lblAppUpdate.Text = "App update failed - " + ex.Message;
                lblAppUpdate.ForeColor = UI.Warn;
                AppendLog(lblAppUpdate.Text, UI.Warn);
                MessageBox.Show(this, ex.Message + "\n\nReview Windows Security if a file was blocked. "
                    + "If needed, download the official release in your browser and replace the old app after closing it.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                // Only remove a stage that this download successfully created.
                if (ownsStage && stage != null && File.Exists(stage))
                {
                    try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                downloadingApp = false;
                if (!IsDisposed) UpdateUi();
            }
            if (installed) Close();
        }

        // ------------------------------------------------------------ installer selection

        void AutoDetectInstaller()
        {
            try
            {
                string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (!Directory.Exists(dl)) return;
                FileInfo newest = Directory.GetFiles(dl, "whql-amd-software-adrenalin-edition-*.exe")
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(f => f.LastWriteTime)
                    .FirstOrDefault();
                if (newest != null)
                {
                    txtPath.Text = newest.FullName;
                    lblHint.Text = "Newest AMD installer found in Downloads (" + newest.LastWriteTime.ToString("yyyy-MM-dd") + "). Change it if that's not the one you want.";
                    lblHint.ForeColor = UI.Muted;
                    return;
                }
            }
            catch { }
            lblHint.Text = "Download the official whql-amd-software-adrenalin-edition-*.exe from amd.com, then select it here.";
            lblHint.ForeColor = UI.Muted;
        }

        void BrowseForInstaller()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Select the official AMD Adrenalin installer (.exe)";
                d.Filter = "AMD installer (*.exe)|*.exe";
                string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (Directory.Exists(dl)) d.InitialDirectory = dl;
                if (d.ShowDialog(this) == DialogResult.OK) txtPath.Text = d.FileName;
            }
        }

        bool NeedsInstaller()
        {
            return CurrentMode() == Mode.Full || CurrentMode() == Mode.SoftwareOnly;
        }

        bool ValidatePathHint(bool strict)
        {
            if (!NeedsInstaller()) { lblHint.Text = "No AMD package is required for this action."; lblHint.ForeColor = UI.Muted; return true; }
            string p = txtPath.Text.Trim().Trim('"');
            if (p.Length == 0)
            {
                lblHint.Text = "Select the AMD installer (.exe) first or use the AMD Releases button to download it.";
                lblHint.ForeColor = strict ? UI.Bad : UI.Muted;
                return false;
            }
            if (!File.Exists(p) || !p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                lblHint.Text = "That file doesn't exist or isn't an .exe.";
                lblHint.ForeColor = UI.Bad;
                return false;
            }
            lblHint.Text = "The installer's AMD digital signature is verified before anything is changed.";
            lblHint.ForeColor = UI.Muted;
            return true;
        }

        // ------------------------------------------------------------ mode handling

        static string BiosValue(string name)
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", name, null);
                return v == null ? "" : v.ToString().Trim();
            }
            catch { return ""; }
        }

        static string FindAmdGpuId()
        {
            try
            {
                using (RegistryKey pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI"))
                {
                    if (pci == null) return "";
                    foreach (string dev in pci.GetSubKeyNames())
                    {
                        if (!dev.StartsWith("VEN_1002", StringComparison.OrdinalIgnoreCase)) continue;
                        using (RegistryKey dk = pci.OpenSubKey(dev))
                        {
                            if (dk == null) continue;
                            foreach (string inst in dk.GetSubKeyNames())
                            {
                                using (RegistryKey ik = dk.OpenSubKey(inst))
                                {
                                    if (ik == null) continue;
                                    object c = ik.GetValue("Class");
                                    if (c != null && string.Equals(c.ToString(), "Display", StringComparison.OrdinalIgnoreCase)) return dev;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        void DetectDevice()
        {
            string product = BiosValue("SystemProductName");
            string blob = (BiosValue("SystemFamily") + " " + BiosValue("SystemVersion") + " " + product).ToLowerInvariant();
            string gpu = FindAmdGpuId();
            string p = product.ToUpperInvariant();
            int idx = -1;

            if (gpu.IndexOf("DEV_150E", StringComparison.OrdinalIgnoreCase) >= 0) idx = 0;
            else if (blob.Contains("legion go 2") || p == "83N0" || p == "83N1") idx = 0;
            else if (blob.Contains("legion go s") || p == "83L3" || p == "83N6" || p == "83Q2" || p == "83Q3") idx = 2;
            else if (blob.Contains("legion go") || p == "83E1") idx = 1;

            string what = (product.Length > 0 ? product : "unknown model") + (gpu.Length > 0 ? ", GPU " + gpu.Split('&')[1] : "");
            if (idx >= 0)
            {
                cmbDevice.SelectedIndex = idx;
                lblDevCap.Text = "Detected device  |  " + what;
                lblDevCap.ForeColor = UI.Good;
            }
            else
            {
                lblDevCap.Text = "Select your device manually  |  " + what;
                lblDevCap.ForeColor = UI.Warn;
            }
            AppendLogDeferred = "Detected: " + what;
        }

        string AppendLogDeferred = "";

        bool IsGo2()
        {
            return cmbDevice.SelectedIndex <= 0;
        }

        Mode CurrentMode()
        {
            if (rbSoft.Checked) return Mode.SoftwareOnly;
            if (rbPatch.Checked) return Mode.PatchOnly;
            if (rbRevert.Checked) return Mode.Revert;
            return Mode.Full;
        }

        void UpdateUi()
        {
            bool go2 = IsGo2();
            Mode m = CurrentMode();
            bool idle = !running && !downloadingApp && !displayFixBusy;
            UpdateDisplayFixControls();
            UpdatePowerControls();

            cmbDevice.Enabled = idle && !checkingUpdates;
            lblDevHint.Text = go2
                ? "Go 2 patch"
                : "Generic patch (experimental)";
            lblDevHint.ForeColor = go2 ? UI.Muted : UI.Warn;
            rbFull.Enabled = rbSoft.Enabled = idle;
            rbPatch.Enabled = rbRevert.Enabled = idle;
            chkSoft.Enabled = idle && m == Mode.Full;
            chkForce.Enabled = idle && m == Mode.Full;
            btnBrowse.Enabled = idle && NeedsInstaller();
            btnReleases.Enabled = idle && NeedsInstaller();
            btnCheckUpdates.Enabled = idle && !checkingUpdates;
            lblCheckState.Text = checkingUpdates ? "Checking for updates..." : "Driver & app updates";
            navButtons[1].Text = (driverUpdate != null && driverUpdate.Available) ||
                (appUpdate != null && appUpdate.Available) ? "Update ready" : "Updates";
            lblDriverRail.Text = driverUpdate == null ? (checkingUpdates ? "Driver: checking" : "Driver: check again") :
                driverUpdate.Available ? "Driver update ready" : driverUpdate.Current ? "Driver up to date" :
                driverUpdate.Potential ? "Possible driver update" : "See driver details";
            lblDriverRail.ForeColor = driverUpdate == null ? UI.Muted :
                (driverUpdate.Available || driverUpdate.Potential) ? UI.Warn : driverUpdate.Current ? UI.Good : UI.Muted;
            lblAppRail.Text = appUpdate == null ? (checkingUpdates ? "App: checking" : "App: check again") :
                appUpdate.Available ? "App update ready" :
                appUpdate.Version == AppUpdates.CurrentVersion ? "App up to date" :
                appUpdate.Version != null && appUpdate.Version < AppUpdates.CurrentVersion ? "Newer local build" : "See app details";
            lblAppRail.ForeColor = appUpdate == null ? UI.Muted :
                appUpdate.Available ? UI.Warn : appUpdate.Version == AppUpdates.CurrentVersion ? UI.Good : UI.Muted;

            btnDriverUpdate.Enabled = idle && !checkingUpdates && checkedDevice == cmbDevice.SelectedIndex &&
                driverUpdate != null && driverUpdate.Releases != null && driverUpdate.Releases.Count > 0;
            RefreshAppUpdateButton();
            txtPath.ReadOnly = !(idle && NeedsInstaller());
            txtPath.ForeColor = (idle && NeedsInstaller()) ? UI.Fg : UI.Muted;

            btnRun.Enabled = idle && powerSession == null && !powerBusy;
            btnCancel.Enabled = running;
            btnRun.BackColor = idle ? UI.Accent : UI.Btn2;
            btnCancel.BackColor = running ? Color.FromArgb(120, 48, 52) : UI.Btn2;
            btnCancel.FlatAppearance.MouseOverBackColor = running ? Color.FromArgb(150, 58, 62) : UI.Btn2Hover;

            switch (m)
            {
                case Mode.Full:
                    btnRun.Text = "Install";
                    lblModeInfo.Text = go2
                        ? "Verify the signed AMD package, install the driver and Go 2 patch, and optionally install AMD Software. Restart required."
                        : "Verify the signed AMD package, install the driver and generic Code 43 patch, and optionally install AMD Software. Restart required.";
                    break;
                case Mode.SoftwareOnly:
                    btnRun.Text = "Install software";
                    lblModeInfo.Text = "Install only AMD Software from the selected package (use after restart or if this step failed).";
                    break;
                case Mode.PatchOnly:
                    btnRun.Text = "Apply patch";
                    lblModeInfo.Text = "Patch the existing driver (amdgcf.dat and registry settings) without reinstalling it.";
                    break;
                default:
                    btnRun.Text = "Revert patch";
                    lblModeInfo.Text = "Restore the original allow-list and remove the patch registry settings. Restart Windows.";
                    break;
            }

            if (idle) ValidatePathHint(false);
            ProcessPendingUsb4UpdateCheck();
        }

        // ------------------------------------------------------------ running the script

        static string Quote(string s)
        {
            return "\"" + s.Replace("\"", "\\\"") + "\"";
        }

        string ExtractScript()
        {
            string dir = Path.Combine(Path.GetTempPath(), "LegionGo2-GUI-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "Install-LegionGo2-From-Installer.ps1");
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Installer.ps1"))
            {
                if (s == null) throw new InvalidOperationException("The embedded installer script is missing from this exe.");
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    byte[] data = ms.ToArray();
                    bool hasBom = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
                    using (FileStream fs = File.Create(path))
                    {
                        if (!hasBom) fs.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
                        fs.Write(data, 0, data.Length);
                    }
                }
            }
            tempDir = dir;
            return path;
        }

        void CleanupTemp()
        {
            try
            {
                if (!string.IsNullOrEmpty(tempDir) && Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
            catch { }
            tempDir = null;
        }

        void StartRun()
        {
            if (running || downloadingApp || displayFixBusy || powerSession != null || powerBusy) return;
            Mode m = CurrentMode();

            if (NeedsInstaller() && !ValidatePathHint(true))
            {
                SelectPage(0);
                txtPath.Focus();
                return;
            }

            string warn = null;
            if (m == Mode.Full)
                warn = "This installs a graphics driver on your handheld's GPU. The screen may flicker or go black for a moment, and it can take several minutes.\n\nContinue?";
            else if (m == Mode.PatchOnly)
                warn = "This patches the AMD driver that is currently installed on the GPU.\n\nContinue?";
            else if (m == Mode.Revert)
                warn = "This restores the original amdgcf.dat and removes the registry values added by this tool.\n\nContinue?";
            if (warn != null && MessageBox.Show(this, warn, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            string script;
            try { script = ExtractScript(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            StringBuilder args = new StringBuilder();
            args.Append("-NoProfile -ExecutionPolicy Bypass -File ").Append(Quote(script));
            if (!IsGo2()) args.Append(" -Device Auto");
            string installer = txtPath.Text.Trim().Trim('"');
            switch (m)
            {
                case Mode.Full:
                    if (chkForce.Checked) args.Append(" -ForceReinstall");
                    if (!chkSoft.Checked) args.Append(" -NoSoftware");
                    args.Append(" -Installer ").Append(Quote(installer));
                    break;
                case Mode.SoftwareOnly:
                    args.Append(" -SoftwareOnly -Installer ").Append(Quote(installer));
                    break;
                case Mode.PatchOnly:
                    args.Append(" -SkipBind -NoSoftware");
                    break;
                case Mode.Revert:
                    args.Append(" -Revert");
                    break;
            }
            args.Append(" -NoRestartPrompt");

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            psi.Arguments = args.ToString();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;

            log.Clear();
            AppendLog("--- " + btnRun.Text + " started " + DateTime.Now.ToString("HH:mm:ss") + " ---", UI.Accent);

            proc = new Process();
            proc.StartInfo = psi;
            proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs a) { if (a.Data != null) PostLine(a.Data, false); };
            proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs a) { if (a.Data != null) PostLine(a.Data, true); };

            try
            {
                proc.Start();
                try { proc.StandardInput.Close(); } catch { }
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                AppendLog("Could not start PowerShell: " + ex.Message, UI.Bad);
                CleanupTemp();
                proc = null;
                return;
            }

            running = true;
            SelectPage(2);
            cancelled = false;
            sawError = false;
            sawDone = false;
            progressValue = 0;
            runMode = m;
            started = DateTime.Now;
            lblTime.Text = "00:00";
            clock.Start();
            bar.Reset();
            bar.Busy = true;
            bar.Value = 3;
            lblStep.Text = "Starting...";
            chip.SetState("Running", UI.Accent);
            UpdateUi();

            Process p = proc;
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                int code = -1;
                try
                {
                    p.WaitForExit();
                    code = p.ExitCode;
                }
                catch { }
                try { BeginInvoke(new Action(delegate { Finished(code); })); }
                catch { }
            });
        }

        void CancelRun()
        {
            if (!running || proc == null) return;
            if (MessageBox.Show(this,
                "Stop now? Interrupting while a driver is being installed can leave things half-done. You can run the tool again afterwards to finish or Revert.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            cancelled = true;
            try
            {
                ProcessStartInfo k = new ProcessStartInfo("taskkill.exe", "/PID " + proc.Id + " /T /F");
                k.CreateNoWindow = true;
                k.UseShellExecute = false;
                Process kp = Process.Start(k);
                if (kp != null) kp.WaitForExit(5000);
            }
            catch { }
        }

        void Finished(int exitCode)
        {
            driverGeneration++;
            driverUpdate = null;
            lblDriverVersion.Text = "Driver operation finished - check again after restart";
            lblDriverUpdate.Text = "Check again to refresh the installed driver.";
            running = false;
            clock.Stop();
            bar.Busy = false;
            CleanupTemp();
            proc = null;

            bool ok = !cancelled && !sawError && exitCode == 0;
            if (cancelled)
            {
                chip.SetState("Cancelled", UI.Warn);
                lblStep.Text = "Cancelled";
                bar.FillColor = UI.Warn;
                AppendLog("Cancelled by user.", UI.Warn);
            }
            else if (ok)
            {
                chip.SetState("Completed", UI.Good);
                lblStep.Text = "Completed successfully";
                bar.Value = 100;
                bar.FillColor = UI.Good;
            }
            else
            {
                chip.SetState("Failed", UI.Bad);
                lblStep.Text = "Something went wrong - see the log";
                bar.FillColor = UI.Bad;
                if (exitCode != 0) AppendLog("PowerShell exited with code " + exitCode + ".", UI.Bad);
            }
            UpdateUi();

            if (ok && runMode != Mode.SoftwareOnly && Usb4CanRequestRestart())
            {
                if (MessageBox.Show(this, "Finished. Windows needs a restart to finish the driver change.\n\nRestart now?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    if (!Usb4CanRequestRestart()) return;
                    try
                    {
                        Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 10 /c \"Restarting to finish the Legion Go 2 driver install\"")
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                    }
                    catch { }
                }
            }
        }

        // ------------------------------------------------------------ output handling

        void PostLine(string line, bool isErr)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(delegate { HandleLine(line, isErr); })); }
            catch { }
        }

        static bool Has(string s, string part)
        {
            return s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void HandleLine(string raw, bool isErr)
        {
            string t = raw.TrimEnd();
            if (t.Length == 0) return;
            if (t.StartsWith("Transcript started", StringComparison.OrdinalIgnoreCase)) return;

            Color c = UI.Fg;
            if (isErr) c = UI.Bad;
            else if (Has(t, "ERROR:")) { c = UI.Bad; sawError = true; }
            else if (Has(t, "[OK]") || Has(t, "[PASS]")) c = UI.Good;
            else if (Has(t, "[WARN]")) c = UI.Warn;
            else if (Has(t, "[SKIP]")) c = UI.Muted;
            else if (t.StartsWith("Extracting", StringComparison.OrdinalIgnoreCase) ||
                     t.StartsWith("Installing", StringComparison.OrdinalIgnoreCase) ||
                     t.StartsWith("Staging", StringComparison.OrdinalIgnoreCase) ||
                     t.StartsWith("Stopping", StringComparison.OrdinalIgnoreCase) ||
                     t.StartsWith("Removing", StringComparison.OrdinalIgnoreCase)) c = UI.Accent;
            else if (t.StartsWith("Done.", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Reverted", StringComparison.OrdinalIgnoreCase)) c = UI.Warn;

            AppendLog(t, c);
            UpdateProgressFromLine(t);
        }

        void Step(int value, string text, bool busy)
        {
            if (value > progressValue)
            {
                progressValue = value;
                bar.Value = value;
            }
            lblStep.Text = text;
            bar.Busy = busy;
        }

        void UpdateProgressFromLine(string t)
        {
            if (t.StartsWith("GPU:", StringComparison.OrdinalIgnoreCase)) Step(6, "Legion Go 2 GPU detected", true);
            else if (Has(t, "[PASS] Installer")) Step(10, "Installer signature verified", true);
            else if (t.StartsWith("Using newest installer", StringComparison.OrdinalIgnoreCase)) Step(8, "Using newest installer from Downloads", true);
            else if (t.StartsWith("Installing 7-Zip", StringComparison.OrdinalIgnoreCase)) Step(12, "Installing 7-Zip (needed to unpack the installer)", true);
            else if (t.StartsWith("Extracting installer", StringComparison.OrdinalIgnoreCase)) Step(16, "Unpacking the AMD installer - this takes a few minutes", true);
            else if (t.StartsWith("Official INF:", StringComparison.OrdinalIgnoreCase)) Step(38, "Driver package located", true);
            else if (t.StartsWith("Removing previously", StringComparison.OrdinalIgnoreCase)) Step(42, "Removing old driver packages", true);
            else if (t.StartsWith("Staging the official", StringComparison.OrdinalIgnoreCase)) Step(46, "Adding the driver to the Windows driver store", true);
            else if (t.StartsWith("Installing driver entry", StringComparison.OrdinalIgnoreCase)) Step(56, "Installing the driver on the GPU (screen may flicker)", true);
            else if (Has(t, "[OK] Driver")) Step(66, "Driver installed", true);
            else if (t.StartsWith("Driver package:", StringComparison.OrdinalIgnoreCase)) Step(70, "Applying the Go 2 patch", true);
            else if (Has(t, "amdgcf.dat") && (Has(t, "[OK]") || Has(t, "[SKIP]"))) Step(78, "Go 2 patch applied", true);
            else if (Has(t, "registry values written")) Step(84, "Registry settings written", true);
            else if (t.StartsWith("Extracting AMD Software", StringComparison.OrdinalIgnoreCase)) Step(87, "Unpacking AMD Software", true);
            else if (t.StartsWith("Stopping AMD Software", StringComparison.OrdinalIgnoreCase)) Step(90, "Cleaning up older AMD Software", true);
            else if (t.StartsWith("Installing AMD-Settings", StringComparison.OrdinalIgnoreCase)) Step(92, "Installing AMD Settings", true);
            else if (t.StartsWith("Installing AMD-DVR", StringComparison.OrdinalIgnoreCase)) Step(96, "Installing AMD DVR", true);
            else if (t.StartsWith("Done.", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Reverted", StringComparison.OrdinalIgnoreCase))
            {
                sawDone = true;
                Step(99, "Finishing up", false);
            }
        }

        void AppendLog(string text, Color color)
        {
            log.SelectionStart = log.TextLength;
            log.SelectionLength = 0;
            log.SelectionColor = color;
            log.AppendText(text + "\n");
            log.SelectionColor = log.ForeColor;
            log.ScrollToCaret();
        }

        void OpenLog()
        {
            try
            {
                if (File.Exists(LogPath))
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + LogPath + "\"") { UseShellExecute = false });
                else if (Directory.Exists(Path.GetDirectoryName(LogPath)))
                    Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(LogPath) + "\"");
                else
                    MessageBox.Show(this, "No log yet - it is created the first time you run something.", Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch { }
        }
    }
}
