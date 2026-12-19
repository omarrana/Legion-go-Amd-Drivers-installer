using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        static void Main()
        {
            bool created;
            using (Mutex m = new Mutex(true, "LegionGo2DriverInstaller.GUI", out created))
            {
                if (!created) return;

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
                        "Legion Go 2 Driver Installer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                Application.Run(new MainForm());
            }
        }
    }

    static class UI
    {
        public static readonly Color Bg = Color.FromArgb(20, 20, 26);
        public static readonly Color Card = Color.FromArgb(30, 30, 39);
        public static readonly Color CardBorder = Color.FromArgb(46, 46, 58);
        public static readonly Color Console = Color.FromArgb(14, 14, 19);
        public static readonly Color Fg = Color.FromArgb(235, 235, 242);
        public static readonly Color Muted = Color.FromArgb(150, 150, 166);
        public static readonly Color Accent = Color.FromArgb(92, 140, 255);
        public static readonly Color AccentHover = Color.FromArgb(120, 163, 255);
        public static readonly Color Accent2 = Color.FromArgb(150, 92, 255);
        public static readonly Color Good = Color.FromArgb(61, 220, 132);
        public static readonly Color Warn = Color.FromArgb(255, 200, 87);
        public static readonly Color Bad = Color.FromArgb(255, 107, 107);
        public static readonly Color Btn2 = Color.FromArgb(48, 48, 62);
        public static readonly Color Btn2Hover = Color.FromArgb(64, 64, 82);

        public static GraphicsPath Round(Rectangle r, int radius)
        {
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
                g.FillEllipse(dot, 14, Height / 2 - 3, 7, 7);
            }
            Rectangle tr = new Rectangle(26, 0, Width - 30, Height);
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

    class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")]
        static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeInfo);

        enum Mode { Full, SoftwareOnly, PatchOnly, Revert }

        // ---- UI ----
        Panel header;
        Chip chip;
        TextBox txtPath;
        Button btnBrowse, btnReleases, btnRun, btnCancel, btnLog, btnDonate;
        Button btnCheckUpdates, btnDriverUpdate, btnAppUpdate;
        Label lblDriverVersion, lblDriverUpdate, lblAppUpdate;
        DriverUpdate driverUpdate;
        AppUpdate appUpdate;
        bool checkingUpdates, downloadingApp;
        int checkedDevice = -1;
        int driverGeneration;
        Label lblHint, lblModeInfo, lblStep, lblTime, lblDevHint, lblDevCap;
        RadioButton rbFull, rbSoft, rbPatch, rbRevert;
        CheckBox chkSoft, chkForce;
        ComboBox cmbDevice;
        Card cardDev;
        SlimProgress bar;
        RichTextBox log;
        Card cardSrc, cardMode;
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

        public MainForm()
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Text = "Legion Go 2 Driver Installer  v" + AppUpdates.CurrentVersion.ToString(3);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = UI.Bg;
            ForeColor = UI.Fg;
            ClientSize = new Size(860, 900);
            MinimumSize = new Size(760, 560);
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
        }

        // ------------------------------------------------------------ UI construction

        static Label MakeLabel(string text, Font font, Color color)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.AutoSize = false;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Margin = new Padding(0);
            return l;
        }

        static Button MakeButton(string text, Color back, Color hover, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = hover;
            b.FlatAppearance.MouseDownBackColor = hover;
            b.UseVisualStyleBackColor = false;
            b.BackColor = back;
            b.ForeColor = Color.White;
            b.Font = new Font("Segoe UI Semibold", 10f);
            b.Cursor = Cursors.Hand;
            b.Size = new Size(width, 42);
            return b;
        }

        static TableLayoutPanel MakeGrid()
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.Margin = new Padding(0);
            t.Padding = new Padding(0);
            return t;
        }

        void BuildUi()
        {
            SuspendLayout();

            // ---------- body ----------
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(24, 4, 24, 4);
            body.AutoScroll = true;
            body.AutoScrollMinSize = new Size(0, 850);
            body.BackColor = UI.Bg;

            TableLayoutPanel main = MakeGrid();
            main.ColumnCount = 1;
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            main.RowCount = 6;
            main.MinimumSize = new Size(0, 850);
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 124f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 154f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 130f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 200f));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 60f));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // ----- device card -----
            cardDev = new Card();
            cardDev.Dock = DockStyle.Fill;
            cardDev.BackColor = UI.Card;
            cardDev.Padding = new Padding(20, 10, 20, 8);
            cardDev.Margin = new Padding(0, 0, 0, 12);

            TableLayoutPanel dv = MakeGrid();
            dv.ColumnCount = 1;
            dv.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            dv.RowCount = 3;
            dv.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
            dv.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
            dv.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            lblDevCap = MakeLabel("YOUR DEVICE", new Font("Segoe UI Semibold", 8.5f), UI.Muted);
            dv.Controls.Add(lblDevCap, 0, 0);

            cmbDevice = new ComboBox();
            cmbDevice.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDevice.FlatStyle = FlatStyle.Flat;
            cmbDevice.BackColor = Color.FromArgb(20, 20, 26);
            cmbDevice.ForeColor = UI.Fg;
            cmbDevice.Font = new Font("Segoe UI", 10.5f);
            cmbDevice.Width = 380;
            cmbDevice.Anchor = AnchorStyles.Left;
            cmbDevice.Margin = new Padding(0);
            cmbDevice.Items.Add("Legion Go 2  (Z2 Extreme)");
            cmbDevice.Items.Add("Legion Go  (Z1 / Z1 Extreme)");
            cmbDevice.Items.Add("Legion Go S  (Z2 Go / Z1 Extreme)");
            cmbDevice.SelectedIndex = 0;
            dv.Controls.Add(cmbDevice, 0, 1);

            lblDevHint = MakeLabel("", new Font("Segoe UI", 9f), UI.Muted);
            dv.Controls.Add(lblDevHint, 0, 2);

            cardDev.Controls.Add(dv);
            main.Controls.Add(cardDev, 0, 0);

            // ----- updates card -----
            Card updateCard = new Card();
            updateCard.Dock = DockStyle.Fill;
            updateCard.BackColor = UI.Card;
            updateCard.Padding = new Padding(20, 8, 20, 8);
            updateCard.Margin = new Padding(0, 0, 0, 12);

            TableLayoutPanel updates = MakeGrid();
            updates.ColumnCount = 2;
            updates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            updates.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 158f));
            updates.RowCount = 3;
            updates.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));
            updates.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
            updates.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            lblDriverVersion = MakeLabel("Installed driver: waiting for check", new Font("Segoe UI Semibold", 9.5f), UI.Fg);
            lblDriverVersion.AutoEllipsis = true;
            lblDriverUpdate = MakeLabel("AMD release: waiting for check", new Font("Segoe UI", 9f), UI.Muted);
            lblDriverUpdate.AutoEllipsis = true;
            lblAppUpdate = MakeLabel("App v" + AppUpdates.CurrentVersion.ToString(3) + " - waiting for check", new Font("Segoe UI", 9f), UI.Muted);
            lblAppUpdate.AutoEllipsis = true;
            btnCheckUpdates = MakeButton("Check updates", UI.Btn2, UI.Btn2Hover, 150);
            btnDriverUpdate = MakeButton("Download driver", UI.Btn2, UI.Btn2Hover, 150);
            btnAppUpdate = MakeButton("Download app", UI.Btn2, UI.Btn2Hover, 150);
            foreach (Button button in new[] { btnCheckUpdates, btnDriverUpdate, btnAppUpdate })
            {
                button.Height = 32;
                button.Anchor = AnchorStyles.Right;
                button.Margin = new Padding(0);
            }
            updates.Controls.Add(lblDriverVersion, 0, 0);
            updates.Controls.Add(btnCheckUpdates, 1, 0);
            updates.Controls.Add(lblDriverUpdate, 0, 1);
            updates.Controls.Add(btnDriverUpdate, 1, 1);
            updates.Controls.Add(lblAppUpdate, 0, 2);
            updates.Controls.Add(btnAppUpdate, 1, 2);
            updateCard.Controls.Add(updates);
            main.Controls.Add(updateCard, 0, 1);

            // ----- source card -----
            cardSrc = new Card();
            cardSrc.Dock = DockStyle.Fill;
            cardSrc.BackColor = UI.Card;
            cardSrc.Padding = new Padding(20, 10, 20, 8);
            cardSrc.Margin = new Padding(0, 0, 0, 12);

            TableLayoutPanel src = MakeGrid();
            src.ColumnCount = 2;
            src.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            src.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230f));
            src.RowCount = 3;
            src.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
            src.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
            src.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));

            Label capSrc = MakeLabel("AMD ADRENALIN INSTALLER", new Font("Segoe UI Semibold", 8.5f), UI.Muted);
            src.Controls.Add(capSrc, 0, 0);
            src.SetColumnSpan(capSrc, 2);

            txtPath = new TextBox();
            txtPath.BorderStyle = BorderStyle.FixedSingle;
            txtPath.BackColor = Color.FromArgb(20, 20, 26);
            txtPath.ForeColor = UI.Fg;
            txtPath.Font = new Font("Segoe UI", 10.5f);
            txtPath.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            txtPath.Margin = new Padding(0, 0, 10, 0);
            src.Controls.Add(txtPath, 0, 1);

            btnBrowse = MakeButton("Browse...", UI.Btn2, UI.Btn2Hover, 106);
            btnBrowse.Height = 34;
            btnBrowse.Margin = new Padding(0);
            btnReleases = MakeButton("AMD releases", UI.Btn2, UI.Btn2Hover, 115);
            btnReleases.Height = 34;
            btnReleases.Margin = new Padding(8, 0, 0, 0);
            FlowLayoutPanel sourceButtons = new FlowLayoutPanel();
            sourceButtons.Dock = DockStyle.Fill;
            sourceButtons.Margin = new Padding(0);
            sourceButtons.WrapContents = false;
            sourceButtons.Controls.Add(btnBrowse);
            sourceButtons.Controls.Add(btnReleases);
            src.Controls.Add(sourceButtons, 1, 1);

            lblHint = MakeLabel("", new Font("Segoe UI", 9f), UI.Muted);
            src.Controls.Add(lblHint, 0, 2);
            src.SetColumnSpan(lblHint, 2);

            cardSrc.Controls.Add(src);
            main.Controls.Add(cardSrc, 0, 2);

            // ----- mode card -----
            cardMode = new Card();
            cardMode.Dock = DockStyle.Fill;
            cardMode.BackColor = UI.Card;
            cardMode.Padding = new Padding(20, 10, 20, 8);
            cardMode.Margin = new Padding(0, 0, 0, 12);

            TableLayoutPanel md = MakeGrid();
            md.ColumnCount = 2;
            md.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            md.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            md.RowCount = 5;
            md.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
            md.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            md.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            md.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
            md.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label capMode = MakeLabel("WHAT TO DO", new Font("Segoe UI Semibold", 8.5f), UI.Muted);
            md.Controls.Add(capMode, 0, 0);
            md.SetColumnSpan(capMode, 2);

            rbFull = MakeRadio("Full install  (driver + Go 2 patch + AMD Software)");
            rbSoft = MakeRadio("AMD Software only  (use after the restart)");
            rbPatch = MakeRadio("Patch only  (driver already installed by hand)");
            rbRevert = MakeRadio("Revert the Go 2 patch");
            rbFull.Checked = true;
            md.Controls.Add(rbFull, 0, 1);
            md.Controls.Add(rbSoft, 1, 1);
            md.Controls.Add(rbPatch, 0, 2);
            md.Controls.Add(rbRevert, 1, 2);

            chkSoft = MakeCheck("Also install AMD Software (Adrenalin)");
            chkForce = MakeCheck("Force reinstall even if already installed");
            chkSoft.Checked = true;
            chkForce.Checked = true;
            md.Controls.Add(chkSoft, 0, 3);
            md.Controls.Add(chkForce, 1, 3);

            lblModeInfo = MakeLabel("", new Font("Segoe UI", 9f), UI.Muted);
            lblModeInfo.TextAlign = ContentAlignment.TopLeft;
            md.Controls.Add(lblModeInfo, 0, 4);
            md.SetColumnSpan(lblModeInfo, 2);

            cardMode.Controls.Add(md);
            main.Controls.Add(cardMode, 0, 3);

            // ----- progress -----
            TableLayoutPanel prog = MakeGrid();
            prog.Margin = new Padding(4, 0, 4, 10);
            prog.ColumnCount = 2;
            prog.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            prog.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90f));
            prog.RowCount = 2;
            prog.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            prog.RowStyles.Add(new RowStyle(SizeType.Absolute, 16f));

            lblStep = MakeLabel("Waiting to start", new Font("Segoe UI Semibold", 10f), UI.Fg);
            prog.Controls.Add(lblStep, 0, 0);

            lblTime = MakeLabel("", new Font("Segoe UI", 10f), UI.Muted);
            lblTime.TextAlign = ContentAlignment.MiddleRight;
            prog.Controls.Add(lblTime, 1, 0);

            bar = new SlimProgress();
            bar.Dock = DockStyle.Fill;
            bar.Margin = new Padding(0, 2, 0, 2);
            bar.BackColor = UI.Bg;
            prog.Controls.Add(bar, 0, 1);
            prog.SetColumnSpan(bar, 2);

            main.Controls.Add(prog, 0, 4);

            // ----- log -----
            Card logCard = new Card();
            logCard.Dock = DockStyle.Fill;
            logCard.BackColor = UI.Console;
            logCard.Padding = new Padding(14, 12, 10, 10);
            logCard.Margin = new Padding(0, 0, 0, 8);

            log = new RichTextBox();
            log.Dock = DockStyle.Fill;
            log.BackColor = UI.Console;
            log.ForeColor = UI.Fg;
            log.BorderStyle = BorderStyle.None;
            log.ReadOnly = true;
            log.Font = new Font("Consolas", 9.5f);
            log.ScrollBars = RichTextBoxScrollBars.Vertical;
            log.HideSelection = false;
            log.DetectUrls = false;
            logCard.Controls.Add(log);
            main.Controls.Add(logCard, 0, 5);

            body.Controls.Add(main);

            // ---------- footer ----------
            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 74;
            footer.BackColor = UI.Bg;
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(UI.CardBorder))
                {
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
                }
            };

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.WrapContents = false;
            flow.Padding = new Padding(24, 15, 24, 0);
            flow.BackColor = UI.Bg;

            btnRun = MakeButton("Install", UI.Accent, UI.AccentHover, 170);
            btnRun.Margin = new Padding(10, 0, 0, 0);
            btnCancel = MakeButton("Cancel", UI.Btn2, UI.Btn2Hover, 110);
            btnCancel.Margin = new Padding(10, 0, 0, 0);
            btnLog = MakeButton("Open log", UI.Btn2, UI.Btn2Hover, 120);
            btnLog.Margin = new Padding(10, 0, 0, 0);
            flow.Controls.Add(btnRun);
            flow.Controls.Add(btnCancel);
            flow.Controls.Add(btnLog);

            btnDonate = MakeButton("coffee", Color.FromArgb(255, 196, 57), Color.FromArgb(255, 214, 110), 180);
            btnDonate.ForeColor = Color.FromArgb(30, 24, 8);
            btnDonate.Margin = new Padding(10, 0, 0, 0);
            flow.Controls.Add(btnDonate);
            footer.Controls.Add(flow);

            // ---------- header ----------
            header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 100;
            header.BackColor = UI.Bg;
            header.Paint += PaintHeader;

            chip = new Chip();
            chip.BackColor = UI.Bg;
            chip.SetState("Ready", UI.Accent);
            header.Controls.Add(chip);
            header.Resize += delegate { PlaceChip(); };

            // Fill control first, then the docked edges.
            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);

            PlaceChip();
            ResumeLayout(true);
        }

        RadioButton MakeRadio(string text)
        {
            RadioButton r = new RadioButton();
            r.Text = text;
            r.AutoSize = true;
            r.ForeColor = UI.Fg;
            r.Anchor = AnchorStyles.Left;
            r.Margin = new Padding(0);
            r.Cursor = Cursors.Hand;
            return r;
        }

        CheckBox MakeCheck(string text)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.ForeColor = UI.Fg;
            c.Anchor = AnchorStyles.Left;
            c.Margin = new Padding(0);
            c.Cursor = Cursors.Hand;
            return c;
        }

        void PlaceChip()
        {
            if (chip == null || header == null) return;
            chip.Location = new Point(header.ClientSize.Width - chip.Width - 28, (header.ClientSize.Height - chip.Height) / 2);
        }

        void PaintHeader(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;
            int bx = (int)(24 * s), by = (int)(24 * s), bs = (int)(52 * s);
            Rectangle badge = new Rectangle(bx, by, bs, bs);
            using (GraphicsPath p = UI.Round(badge, (int)(14 * s)))
            using (LinearGradientBrush lb = new LinearGradientBrush(badge, UI.Accent, UI.Accent2, LinearGradientMode.ForwardDiagonal))
            {
                g.FillPath(lb, p);
            }
            using (Font bf = new Font("Segoe UI Semibold", 15f))
            {
                TextRenderer.DrawText(g, "G2", bf, badge, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            int tx = bx + bs + (int)(18 * s);
            using (Font tf = new Font("Segoe UI Semibold", 17f))
            {
                TextRenderer.DrawText(g, "Legion Go 2 Driver Installer", tf, new Point(tx, (int)(22 * s)), UI.Fg,
                    TextFormatFlags.NoPadding);
            }
            using (Font sf = new Font("Segoe UI", 9.5f))
            {
                TextRenderer.DrawText(g, "Official AMD Adrenalin driver  \u00B7  Go 2 patch  \u00B7  AMD Software", sf,
                    new Point(tx, (int)(56 * s)), UI.Muted, TextFormatFlags.NoPadding);
            }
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
            btnDonate.Click += delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://www.paypal.me/omarrana652") { UseShellExecute = true });
                }
                catch { }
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
                // Never let the window be bigger than the screen (small / scaled handheld displays).
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                int w = Math.Min(Width, wa.Width);
                int h = Math.Min(Height, wa.Height);
                if (w != Width || h != Height)
                {
                    Size = new Size(w, h);
                    Location = new Point(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2);
                }
                await CheckUpdatesAsync();
            };

            clock = new Timer();
            clock.Interval = 1000;
            clock.Tick += delegate
            {
                TimeSpan t = DateTime.Now - started;
                lblTime.Text = string.Format("{0:00}:{1:00}", (int)t.TotalMinutes, t.Seconds);
            };

            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (running || downloadingApp)
                {
                    e.Cancel = true;
                    MessageBox.Show(this, downloadingApp ? "Please wait for the app download to finish." : "An operation is still running. Press Cancel first if you really want to stop it.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            FormClosed += delegate { CleanupTemp(); };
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

        async Task CheckUpdatesAsync()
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
                await Task.WhenAll(CheckDriverAsync(go2, device, generation), CheckAppAsync());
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
        }

        async Task CheckAppAsync()
        {
            AppUpdate result = await Task.Run(() => AppUpdates.Check());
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
                }
        }

        async Task DownloadAppAsync()
        {
            if (running || downloadingApp || appUpdate == null || !appUpdate.Available) return;
            AppUpdate update = appUpdate;
            if (!update.CanDownload)
            {
                try { Process.Start(new ProcessStartInfo(AppUpdates.ReleasesPage) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                return;
            }
            string destination;
            using (var dialog = new SaveFileDialog())
            {
                dialog.Title = "Save updated installer";
                dialog.InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                dialog.FileName = "LegionGo2-Installer-v" + update.Version.ToString(3) + ".exe";
                dialog.Filter = "Windows executable (*.exe)|*.exe";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                destination = dialog.FileName;
            }
            downloadingApp = true;
            UpdateUi();
            lblAppUpdate.Text = "Downloading app update...";
            IProgress<string> progress = new Progress<string>(message => lblAppUpdate.Text = message);
            try
            {
                await Task.Run(() => AppUpdates.Download(update, destination,
                    (done, total) => progress.Report("Downloading app: " + (100 * done / total) + "%")));
                lblAppUpdate.Text = "App update saved and SHA-256 verified.";
                lblAppUpdate.ForeColor = UI.Good;
                AppendLog("Updated app downloaded to " + destination, UI.Good);
                MessageBox.Show(this, "The new app was downloaded and verified against GitHub's SHA-256 digest.\nClose this installer and run the downloaded EXE manually:\n" + destination,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                lblAppUpdate.Text = "App download failed - " + ex.Message;
                lblAppUpdate.ForeColor = UI.Warn;
                AppendLog(lblAppUpdate.Text, UI.Warn);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                downloadingApp = false;
                UpdateUi();
            }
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
            if (!NeedsInstaller()) return true;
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
                lblDevCap.Text = "YOUR DEVICE  -  AUTO-DETECTED: " + cmbDevice.Items[idx].ToString().ToUpperInvariant() + "  (" + what + ")";
                lblDevCap.ForeColor = UI.Good;
            }
            else
            {
                lblDevCap.Text = "YOUR DEVICE  -  NOT RECOGNISED (" + what + "), PLEASE PICK MANUALLY";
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
            bool idle = !running && !downloadingApp;

            cmbDevice.Enabled = idle;
            lblDevHint.Text = go2
                ? "Installs the official AMD driver and applies the Go 2 patch."
                : "Installs the official AMD driver and adds your GPU to its allow-list (amdgcf.dat) to avoid Code 43. Experimental.";
            lblDevHint.ForeColor = go2 ? UI.Muted : UI.Warn;
            rbFull.Enabled = rbSoft.Enabled = idle;
            rbPatch.Enabled = rbRevert.Enabled = idle;
            chkSoft.Enabled = idle && m == Mode.Full;
            chkForce.Enabled = idle && m == Mode.Full;
            btnBrowse.Enabled = idle && NeedsInstaller();
            btnReleases.Enabled = idle && NeedsInstaller();
            btnCheckUpdates.Enabled = idle && !checkingUpdates;
            btnDriverUpdate.Enabled = idle && !checkingUpdates && checkedDevice == cmbDevice.SelectedIndex &&
                driverUpdate != null && driverUpdate.Releases != null && driverUpdate.Releases.Count > 0;
            btnAppUpdate.Enabled = idle && !checkingUpdates && appUpdate != null && appUpdate.Available;
            btnAppUpdate.Text = appUpdate != null && appUpdate.Available && !appUpdate.CanDownload ? "GitHub releases" : "Download app";
            txtPath.ReadOnly = !(idle && NeedsInstaller());
            txtPath.ForeColor = (idle && NeedsInstaller()) ? UI.Fg : UI.Muted;

            btnRun.Enabled = idle;
            btnCancel.Enabled = running;
            btnRun.BackColor = idle ? UI.Accent : Color.FromArgb(52, 62, 94);
            btnCancel.BackColor = running ? Color.FromArgb(120, 48, 52) : UI.Btn2;
            btnCancel.FlatAppearance.MouseOverBackColor = running ? Color.FromArgb(150, 58, 62) : UI.Btn2Hover;

            switch (m)
            {
                case Mode.Full:
                    btnRun.Text = "Install";
                    lblModeInfo.Text = go2
                        ? "Verifies the installer's AMD signature, force-installs the official driver on the Legion Go 2 GPU, applies the Go 2 patch and registry settings, then installs AMD Software. Restart when it finishes."
                        : "Verifies the installer's AMD signature, force-installs the official driver on the detected AMD GPU, adds that GPU to the driver's amdgcf.dat allow-list (fixes Code 43), then installs AMD Software. Restart when it finishes.";
                    break;
                case Mode.SoftwareOnly:
                    btnRun.Text = "Install software";
                    lblModeInfo.Text = "Installs only AMD Software (AMD Settings + DVR) from the installer. Handy after the restart, or if that step failed before.";
                    break;
                case Mode.PatchOnly:
                    btnRun.Text = "Apply patch";
                    lblModeInfo.Text = "Patches the driver that is already installed on the GPU (amdgcf.dat + registry values). Use it if you installed the driver yourself with Have Disk.";
                    break;
                default:
                    btnRun.Text = "Revert patch";
                    lblModeInfo.Text = "Restores the original amdgcf.dat and removes the registry values this tool added. Restart Windows afterwards.";
                    break;
            }

            if (idle) ValidatePathHint(false);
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
            if (running || downloadingApp) return;
            Mode m = CurrentMode();

            if (NeedsInstaller() && !ValidatePathHint(true))
            {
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

            if (ok && runMode != Mode.SoftwareOnly)
            {
                if (MessageBox.Show(this, "Finished. Windows needs a restart to finish the driver change.\n\nRestart now?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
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
