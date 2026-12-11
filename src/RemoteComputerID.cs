// Remote Computer ID: tiny always-on-top overlay + tray icon that identifies
// the machine you are looking at (handy over Remote Desktop).
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Reflection;

// Shown by Windows in Taskbar settings, Task Manager and file Properties.
[assembly: AssemblyTitle("Remote Computer ID")]
[assembly: AssemblyDescription("Always-on-top label that identifies this computer over Remote Desktop")]
[assembly: AssemblyProduct("Remote Computer ID")]
[assembly: AssemblyCompany("SINTECH")]
[assembly: AssemblyCopyright("SINTECH")]
[assembly: AssemblyVersion("1.0.3.0")]
[assembly: AssemblyFileVersion("1.0.3.0")]

namespace RemoteComputerID
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            // "Local\" = one instance per logon session (each RDP user gets their own).
            using (var mutex = new Mutex(true, @"Local\RemoteComputerID", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
        }
    }

    // ------------------------------------------------------------------ settings
    class Settings
    {
        public string Text = "{COMPUTERNAME}\n{USERNAME} | {IP}";
        public string Position = "BottomRight";
        public int Margin = 12;
        public string FontName = "Segoe UI";
        public float FontSize = 14f;
        public bool Bold = true;
        public Color ForeColor = Color.White;
        public Color BackColor = Color.FromArgb(200, 30, 30);
        public int Opacity = 50;
        public bool ClickThrough = true;
        public bool OnlyInRemote = false;
        public bool AllScreens = true;
        public bool Visible = true;

        public static readonly string[] Positions =
            { "TopLeft", "TopCenter", "TopRight", "BottomLeft", "BottomCenter", "BottomRight" };

        static string Folder(Environment.SpecialFolder f)
        {
            return Path.Combine(Environment.GetFolderPath(f), "RemoteComputerID");
        }
        // Per-user settings win; a machine-wide file in ProgramData acts as the default.
        public static string UserPath { get { return Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), "settings.ini"); } }
        public static string MachinePath { get { return Path.Combine(Folder(Environment.SpecialFolder.CommonApplicationData), "settings.ini"); } }

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        public static Settings Load()
        {
            var s = new Settings();
            string path = File.Exists(UserPath) ? UserPath : MachinePath;
            if (!File.Exists(path)) return s;
            string[] lines;
            try { lines = File.ReadAllLines(path); } catch { return s; }
            var inv = CultureInfo.InvariantCulture;
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                int i = line.IndexOf('=');
                if (i <= 0 || line.StartsWith("#") || line.StartsWith(";") || line.StartsWith("[")) continue;
                string k = line.Substring(0, i).Trim().ToLowerInvariant();
                string v = line.Substring(i + 1).Trim();
                try
                {
                    switch (k)
                    {
                        case "text": s.Text = v.Replace("\\n", "\n"); break;
                        case "position": s.Position = v; break;
                        case "margin": s.Margin = int.Parse(v, inv); break;
                        case "fontname": s.FontName = v; break;
                        case "fontsize": s.FontSize = float.Parse(v, inv); break;
                        case "bold": s.Bold = ParseBool(v); break;
                        case "forecolor": s.ForeColor = ColorTranslator.FromHtml(v); break;
                        case "backcolor": s.BackColor = ColorTranslator.FromHtml(v); break;
                        case "opacity": s.Opacity = int.Parse(v, inv); break;
                        case "clickthrough": s.ClickThrough = ParseBool(v); break;
                        case "onlyinremote": s.OnlyInRemote = ParseBool(v); break;
                        case "allscreens": s.AllScreens = ParseBool(v); break;
                        case "visible": s.Visible = ParseBool(v); break;
                    }
                }
                catch { /* ignore bad values, keep default */ }
            }
            return s;
        }

        static bool ParseBool(string v)
        {
            v = v.ToLowerInvariant();
            return v == "1" || v == "true" || v == "yes" || v == "on";
        }

        static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        public void Save()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("; Remote Computer ID settings. Use \\n for a new line in Text.");
            sb.AppendLine("; Tokens: {COMPUTERNAME} {USERNAME} {DOMAIN} {IP} {TAILSCALE} {OS} {SESSION} {SCREEN} {SCREENS} and %ENV_VARS%");
            sb.AppendLine("Text=" + Text.Replace("\r", "").Replace("\n", "\\n"));
            sb.AppendLine("Position=" + Position);
            sb.AppendLine("Margin=" + Margin.ToString(inv));
            sb.AppendLine("FontName=" + FontName);
            sb.AppendLine("FontSize=" + FontSize.ToString(inv));
            sb.AppendLine("Bold=" + Bold);
            sb.AppendLine("ForeColor=" + Hex(ForeColor));
            sb.AppendLine("BackColor=" + Hex(BackColor));
            sb.AppendLine("Opacity=" + Opacity.ToString(inv));
            sb.AppendLine("ClickThrough=" + ClickThrough);
            sb.AppendLine("OnlyInRemote=" + OnlyInRemote);
            sb.AppendLine("AllScreens=" + AllScreens);
            sb.AppendLine("Visible=" + Visible);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(UserPath));
                File.WriteAllText(UserPath, sb.ToString());
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not save settings:\n" + ex.Message, "Remote Computer ID");
            }
        }
    }

    // ------------------------------------------------------------------ tokens
    static class Tokens
    {
        static readonly Regex TokenRx = new Regex(@"\{(\w+)\}", RegexOptions.Compiled);

        static readonly Regex ScreenRx = new Regex(@"\{SCREEN(S)?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Per-monitor tokens, applied after Expand: {SCREEN} = this monitor's
        // Windows display number, {SCREENS} = how many monitors there are.
        public static string ForScreen(string text, Screen sc)
        {
            return ScreenRx.Replace(text, delegate (Match m)
            {
                if (m.Groups[1].Success) return Screen.AllScreens.Length.ToString(CultureInfo.InvariantCulture);
                var num = Regex.Match(sc.DeviceName, @"(\d+)$"); // \\.\DISPLAY2 -> 2
                if (num.Success) return num.Groups[1].Value;
                return (Array.IndexOf(Screen.AllScreens, sc) + 1).ToString(CultureInfo.InvariantCulture);
            });
        }

        // A line that only held tokens which came out empty (such as {TAILSCALE}
        // while Tailscale is off) is dropped rather than left as a gap.
        public static string Expand(string text)
        {
            var lines = new List<string>();
            foreach (var line in (text ?? "").Split('\n'))
            {
                string output = ExpandLine(line);
                if (output.Trim().Length == 0 && line.Trim().Length > 0) continue;
                lines.Add(output);
            }
            return string.Join("\n", lines.ToArray());
        }

        static string ExpandLine(string text)
        {
            text = Environment.ExpandEnvironmentVariables(text);
            return TokenRx.Replace(text, delegate (Match m)
            {
                switch (m.Groups[1].Value.ToUpperInvariant())
                {
                    case "COMPUTERNAME": return Environment.MachineName;
                    case "USERNAME": return Environment.UserName;
                    case "DOMAIN": return Environment.UserDomainName;
                    case "IP": return Ips();
                    case "TAILSCALE": return TailscaleIp();
                    case "OS": return OsName();
                    case "SESSION": return SystemInformation.TerminalServerSession ? "Remote" : "Console";
                    default: return m.Value;
                }
            });
        }

        static string Ips()
        {
            var withGateway = new List<string>();
            var other = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var props = ni.GetIPProperties();
                    var target = props.GatewayAddresses.Count > 0 ? withGateway : other;
                    foreach (var ua in props.UnicastAddresses)
                    {
                        var a = ua.Address;
                        if (a.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a)) continue;
                        if (a.ToString().StartsWith("169.254.")) continue;
                        target.Add(a.ToString());
                    }
                }
            }
            catch { }
            var list = withGateway.Count > 0 ? withGateway : other;
            return list.Count > 0 ? string.Join(", ", list.ToArray()) : "no IP";
        }

        // Tailscale's IPv4 address: 100.64.0.0/10 on the adapter Tailscale
        // installs. Matching the adapter avoids mobile carriers that use the
        // same range. Empty when Tailscale isn't connected.
        static string TailscaleIp()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.Name.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) < 0 &&
                        ni.Description.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        var a = ua.Address;
                        if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = a.GetAddressBytes();
                        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return a.ToString();
                    }
                }
            }
            catch { }
            return "";
        }

        static string os;
        static string OsName()
        {
            if (os != null) return os;
            os = "Windows";
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string name = k.GetValue("ProductName") as string ?? "Windows";
                        string disp = k.GetValue("DisplayVersion") as string;
                        int build;
                        // Windows 11 still reports "Windows 10" in ProductName.
                        if (int.TryParse(k.GetValue("CurrentBuild") as string, out build) && build >= 22000)
                            name = name.Replace("Windows 10", "Windows 11");
                        os = string.IsNullOrEmpty(disp) ? name : name + " " + disp;
                    }
                }
            }
            catch { }
            return os;
        }
    }

    // ------------------------------------------------------------------ autostart
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "RemoteComputerID";

        public static bool IsEnabled()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(Name) != null;
        }

        public static void Set(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Name, "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue(Name, false);
            }
        }
    }

    // ------------------------------------------------------------------ overlay window
    class Overlay : Form
    {
        const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        readonly Screen screen;
        Settings s;
        string text = "";
        Font font;
        bool clickThrough = true;
        int padX, padY;

        public Overlay(Screen screen)
        {
            this.screen = screen;
            Text = "Remote Computer ID";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                // Transparent to the mouse; needs WS_EX_LAYERED, which WinForms adds when Opacity < 1.
                if (clickThrough) cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        TextFormatFlags Flags
        {
            get
            {
                var f = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                if (s.Position.EndsWith("Center")) f |= TextFormatFlags.HorizontalCenter;
                else if (s.Position.EndsWith("Right")) f |= TextFormatFlags.Right;
                return f;
            }
        }

        public void Apply(Settings settings, string newText)
        {
            s = settings;
            text = newText;
            var old = font;
            try { font = new Font(s.FontName, Math.Max(4f, s.FontSize), s.Bold ? FontStyle.Bold : FontStyle.Regular); }
            catch { font = new Font(SystemFonts.MessageBoxFont.FontFamily, Math.Max(4f, s.FontSize)); }
            if (old != null) old.Dispose();

            BackColor = s.BackColor;
            ForeColor = s.ForeColor;
            double op = Math.Max(10, Math.Min(100, s.Opacity)) / 100.0;
            if (s.ClickThrough && op >= 1.0) op = 0.99; // keep the window layered so clicks pass through
            bool styleChanged = clickThrough != s.ClickThrough;
            clickThrough = s.ClickThrough;
            Opacity = op;
            if (styleChanged && IsHandleCreated) UpdateStyles();
            Relayout();
        }

        public Screen Monitor { get { return screen; } }

        public void SetText(string newText)
        {
            if (newText == text) return;
            text = newText;
            Relayout();
        }

        void Relayout()
        {
            padX = Math.Max(4, font.Height * 6 / 10);
            padY = Math.Max(2, font.Height * 3 / 10);
            var sz = TextRenderer.MeasureText(text.Length == 0 ? " " : text, font, Size.Empty, Flags);
            int w = sz.Width + padX * 2, h = sz.Height + padY * 2;
            var wa = screen.WorkingArea;
            int m = s.Margin;
            int x = s.Position.EndsWith("Left") ? wa.Left + m
                  : s.Position.EndsWith("Right") ? wa.Right - w - m
                  : wa.Left + (wa.Width - w) / 2;
            int y = s.Position.StartsWith("Top") ? wa.Top + m : wa.Bottom - h - m;
            SetBounds(x, y, w, h);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var r = new Rectangle(padX, padY, ClientSize.Width - padX * 2, ClientSize.Height - padY * 2);
            TextRenderer.DrawText(e.Graphics, text, font, r, ForeColor, Flags);
        }

        public void ForceTop()
        {
            if (IsHandleCreated && Visible)
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && font != null) { font.Dispose(); font = null; }
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------ tray / app controller
    class TrayContext : ApplicationContext
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        Settings s;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly List<Overlay> overlays = new List<Overlay>();
        readonly System.Windows.Forms.Timer timer;
        readonly ToolStripMenuItem miShow, miAllScreens, miStartup;
        SettingsForm settingsForm;
        Icon trayIcon;
        volatile bool dirty;
        int ticks;

        public TrayContext()
        {
            s = Settings.Load();

            menu = new ContextMenuStrip();
            var miHeader = new ToolStripMenuItem(Environment.MachineName) { Enabled = false };
            miShow = new ToolStripMenuItem("Show overlay", null, delegate { s.Visible = !s.Visible; s.Save(); Rebuild(); });
            miAllScreens = new ToolStripMenuItem("Show on all monitors", null, delegate { s.AllScreens = !s.AllScreens; s.Save(); Rebuild(); });
            var miSettings = new ToolStripMenuItem("Settings...", null, delegate { ShowSettings(); });
            miSettings.Font = new Font(miSettings.Font, FontStyle.Bold);
            miStartup = new ToolStripMenuItem("Start with Windows", null, delegate { Startup.Set(!Startup.IsEnabled()); });
            var miExit = new ToolStripMenuItem("Exit", null, delegate { Quit(); });
            menu.Items.AddRange(new ToolStripItem[] { miHeader, new ToolStripSeparator(), miShow, miAllScreens, miSettings, miStartup, new ToolStripSeparator(), miExit });
            menu.Opening += delegate { miShow.Checked = s.Visible; miAllScreens.Checked = s.AllScreens; miStartup.Checked = Startup.IsEnabled(); };

            tray = new NotifyIcon { ContextMenuStrip = menu, Text = Clip("Remote Computer ID: " + Environment.MachineName, 63) };
            tray.DoubleClick += delegate { ShowSettings(); };
            UpdateIcon();
            tray.Visible = true;

            // These fire on a background thread; just flag and let the UI timer rebuild.
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            timer = new System.Windows.Forms.Timer { Interval = 2000 };
            timer.Tick += OnTick;
            timer.Start();

            Rebuild();
        }

        static string Clip(string v, int n) { return v.Length <= n ? v : v.Substring(0, n); }

        void OnDisplayChanged(object sender, EventArgs e) { dirty = true; }
        void OnSessionSwitch(object sender, SessionSwitchEventArgs e) { dirty = true; }

        void OnTick(object sender, EventArgs e)
        {
            if (dirty) { dirty = false; Rebuild(); return; }
            foreach (var o in overlays) o.ForceTop();
            if (++ticks % 15 == 0 && overlays.Count > 0) // refresh tokens (IP etc.) every ~30 s
            {
                string t = Tokens.Expand(Template());
                foreach (var o in overlays) o.SetText(Tokens.ForScreen(t, o.Monitor));
            }
        }

        // With labels on several monitors, add the screen number automatically
        // unless the user's text already places {SCREEN} somewhere.
        string Template()
        {
            string t = s.Text ?? "";
            if (s.AllScreens && Screen.AllScreens.Length > 1 &&
                t.IndexOf("{SCREEN}", StringComparison.OrdinalIgnoreCase) < 0)
                t += "\nScreen {SCREEN}";
            return t;
        }

        void Rebuild()
        {
            foreach (var o in overlays) { o.Close(); o.Dispose(); }
            overlays.Clear();

            bool show = s.Visible && (!s.OnlyInRemote || SystemInformation.TerminalServerSession);
            if (!show) return;

            string text = Tokens.Expand(Template());
            Screen[] screens = s.AllScreens ? Screen.AllScreens : new[] { Screen.PrimaryScreen };
            foreach (var sc in screens)
            {
                var o = new Overlay(sc) { ContextMenuStrip = menu };
                o.DoubleClick += delegate { ShowSettings(); };
                o.Apply(s, Tokens.ForScreen(text, sc));
                o.Show();
                overlays.Add(o);
            }
        }

        void ShowSettings()
        {
            if (settingsForm != null) { settingsForm.Activate(); return; }
            settingsForm = new SettingsForm(s.Clone(), delegate (Settings applied)
            {
                s = applied;
                s.Save();
                UpdateIcon();
                Rebuild();
            });
            settingsForm.FormClosed += delegate { settingsForm = null; };
            settingsForm.Show();
            settingsForm.Activate();
        }

        void UpdateIcon()
        {
            // Draw at the exact size the tray uses so Windows doesn't rescale it.
            int n = Math.Max(16, SystemInformation.SmallIconSize.Width);
            using (var bmp = new Bitmap(n, n))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var bg = new SolidBrush(Color.FromArgb(255, s.BackColor)))
                using (var fg = new SolidBrush(Color.FromArgb(255, s.ForeColor)))
                using (var family = new FontFamily("Segoe UI"))
                using (var path = new GraphicsPath())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // Without this GDI+ treats pixel centres as integer coords,
                    // which shifts everything half a pixel down and right.
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.FillRectangle(bg, 0, 0, n, n);
                    string letter = Environment.MachineName.Length > 0 ? Environment.MachineName.Substring(0, 1).ToUpperInvariant() : "?";
                    // Draw the glyph as a path and centre its actual ink bounds,
                    // so font padding and ascent/descent don't push it off centre.
                    path.AddString(letter, family, (int)FontStyle.Bold, n * 0.69f, PointF.Empty, StringFormat.GenericTypographic);
                    var b = path.GetBounds();
                    using (var m = new Matrix())
                    {
                        m.Translate(n / 2f - (b.X + b.Width / 2f), n / 2f - (b.Y + b.Height / 2f));
                        path.Transform(m);
                    }
                    g.FillPath(fg, path);
                }
                IntPtr h = bmp.GetHicon();
                Icon icon;
                using (var tmp = Icon.FromHandle(h)) icon = (Icon)tmp.Clone();
                DestroyIcon(h);
                tray.Icon = icon;
                if (trayIcon != null) trayIcon.Dispose();
                trayIcon = icon;
            }
        }

        void Quit()
        {
            timer.Stop();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            if (settingsForm != null) settingsForm.Close();
            foreach (var o in overlays) { o.Close(); o.Dispose(); }
            overlays.Clear();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    // ------------------------------------------------------------------ settings dialog
    class SettingsForm : Form
    {
        readonly Settings original;
        readonly Action<Settings> apply;
        readonly TextBox txt;
        readonly ComboBox pos;
        readonly Button fontBtn, fgBtn, bgBtn;
        readonly NumericUpDown opacity, margin;
        readonly CheckBox clickThrough, onlyRemote, allScreens;
        string fontName; float fontSize; bool bold;
        Color fg, bg;

        public SettingsForm(Settings s, Action<Settings> apply)
        {
            original = s;
            this.apply = apply;

            Text = "Remote Computer ID Settings";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(10);
            TopMost = true;

            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            txt = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Width = 340, Height = 90 };
            Row(t, "Text:", txt);
            Row(t, "", new Label
            {
                AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(340, 0),
                Text = "Tokens: {COMPUTERNAME} {USERNAME} {DOMAIN} {IP} {TAILSCALE} {OS} {SESSION} {SCREEN} {SCREENS}\nEnvironment variables such as %USERDNSDOMAIN% also work."
            });

            pos = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
            pos.Items.AddRange(Settings.Positions);
            Row(t, "Position:", pos);

            margin = new NumericUpDown { Minimum = 0, Maximum = 2000, Width = 80 };
            Row(t, "Margin (px):", margin);

            fontBtn = new Button { AutoSize = true };
            fontBtn.Click += delegate
            {
                using (var d = new FontDialog())
                {
                    try { d.Font = new Font(fontName, fontSize, bold ? FontStyle.Bold : FontStyle.Regular); } catch { }
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        fontName = d.Font.Name; fontSize = d.Font.SizeInPoints; bold = d.Font.Bold;
                        UpdateButtons();
                    }
                }
            };
            Row(t, "Font:", fontBtn);

            fgBtn = new Button { Width = 80, FlatStyle = FlatStyle.Flat };
            fgBtn.Click += delegate { fg = PickColor(fg); UpdateButtons(); };
            Row(t, "Text colour:", fgBtn);

            bgBtn = new Button { Width = 80, FlatStyle = FlatStyle.Flat };
            bgBtn.Click += delegate { bg = PickColor(bg); UpdateButtons(); };
            Row(t, "Background:", bgBtn);

            opacity = new NumericUpDown { Minimum = 10, Maximum = 100, Width = 80 };
            Row(t, "Opacity (%):", opacity);

            allScreens = new CheckBox { Text = "Show on all monitors", AutoSize = true };
            Row(t, "", allScreens);
            clickThrough = new CheckBox { Text = "Click-through (mouse passes through the overlay)", AutoSize = true };
            Row(t, "", clickThrough);
            onlyRemote = new CheckBox { Text = "Only show during Remote Desktop sessions", AutoSize = true };
            Row(t, "", onlyRemote);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK" };
            var applyBtn = new Button { Text = "Apply" };
            var reset = new Button { Text = "Defaults", AutoSize = true };
            ok.Click += delegate { this.apply(Collect()); Close(); };
            applyBtn.Click += delegate { this.apply(Collect()); };
            cancel.Click += delegate { Close(); };
            reset.Click += delegate { Fill(new Settings()); };
            buttons.Controls.AddRange(new Control[] { cancel, ok, applyBtn, reset });
            t.Controls.Add(buttons);
            t.SetColumnSpan(buttons, 2);

            Controls.Add(t);
            CancelButton = cancel;
            Fill(s);
        }

        static void Row(TableLayoutPanel t, string label, Control c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 8, 3) });
            t.Controls.Add(c);
        }

        void Fill(Settings s)
        {
            txt.Text = s.Text.Replace("\r", "").Replace("\n", "\r\n");
            int i = Array.IndexOf(Settings.Positions, s.Position);
            pos.SelectedIndex = i >= 0 ? i : Settings.Positions.Length - 1;
            margin.Value = Math.Max(margin.Minimum, Math.Min(margin.Maximum, s.Margin));
            opacity.Value = Math.Max(opacity.Minimum, Math.Min(opacity.Maximum, s.Opacity));
            fontName = s.FontName; fontSize = s.FontSize; bold = s.Bold;
            fg = s.ForeColor; bg = s.BackColor;
            allScreens.Checked = s.AllScreens;
            clickThrough.Checked = s.ClickThrough;
            onlyRemote.Checked = s.OnlyInRemote;
            UpdateButtons();
        }

        void UpdateButtons()
        {
            fontBtn.Text = string.Format(CultureInfo.CurrentCulture, "{0}, {1:0.#}pt{2}", fontName, fontSize, bold ? ", bold" : "");
            fgBtn.BackColor = fg;
            bgBtn.BackColor = bg;
        }

        Color PickColor(Color c)
        {
            using (var d = new ColorDialog { Color = c, FullOpen = true })
                return d.ShowDialog(this) == DialogResult.OK ? d.Color : c;
        }

        Settings Collect()
        {
            var n = original.Clone();
            n.Text = txt.Text.Replace("\r\n", "\n");
            n.Position = (string)pos.SelectedItem;
            n.Margin = (int)margin.Value;
            n.Opacity = (int)opacity.Value;
            n.FontName = fontName; n.FontSize = fontSize; n.Bold = bold;
            n.ForeColor = fg; n.BackColor = bg;
            n.AllScreens = allScreens.Checked;
            n.ClickThrough = clickThrough.Checked;
            n.OnlyInRemote = onlyRemote.Checked;
            n.Visible = true;
            return n;
        }
    }
}
