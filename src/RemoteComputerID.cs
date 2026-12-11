// Remote Computer ID: tiny always-on-top overlay + tray icon that identifies
// the machine you are looking at (handy over Remote Desktop).
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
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
[assembly: AssemblyVersion("1.1.6.0")]
[assembly: AssemblyFileVersion("1.1.6.0")]

namespace RemoteComputerID
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Elevated helper used by the updater when installed in Program Files.
            // It only ever replaces its own exe.
            if (args.Length == 3 && args[0] == "--install-update")
            {
                if (!string.Equals(Path.GetFullPath(args[2]), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    return 2;
                return Updater.InstallFiles(args[1], args[2]) ? 0 : 1;
            }

            // Restarted by the updater: wait for the old copy to exit and free the mutex.
            int oldPid;
            if (args.Length == 2 && args[0] == "--after-update" && int.TryParse(args[1], out oldPid))
            {
                try { using (var p = Process.GetProcessById(oldPid)) p.WaitForExit(15000); } catch { }
            }
            Updater.CleanUp();

            bool created;
            // "Local\" = one instance per logon session (each RDP user gets their own).
            using (var mutex = new Mutex(true, @"Local\RemoteComputerID", out created))
            {
                if (!created) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
            return 0;
        }
    }

    // ------------------------------------------------------------------ updates
    class UpdateInfo
    {
        public Version Version;
        public string Tag, ExeUrl, SumsUrl;
    }

    // Updates come only from this repo's GitHub releases, and a download is only
    // installed if it matches the SHA-256 published in the release's SHA256SUMS.txt.
    static class Updater
    {
        public const string Repo = "SimonHolden/remote-computer-id";
        const string ExeAsset = "RemoteComputerID.exe", SumsAsset = "SHA256SUMS.txt";
        const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";

        static Version Norm(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        public static Version Current { get { return Norm(Assembly.GetExecutingAssembly().GetName().Version); } }

        public static string Display(Version v) { return v.Revision > 0 ? v.ToString(4) : v.ToString(3); }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "RemoteComputerID-Updater";
            return wc;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v as string : null;
        }

        // Null when there's nothing newer, or the newest release isn't fully published yet.
        public static UpdateInfo Check()
        {
            string json;
            using (var wc = Client())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = wc.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest");
            }
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            string tag = Str(root, "tag_name");
            if (tag == null) throw new Exception("Unexpected reply from GitHub.");
            Version v;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out v)) return null;
            v = Norm(v);
            if (v <= Current) return null;

            var u = new UpdateInfo { Version = v, Tag = tag };
            object assets;
            if (root.TryGetValue("assets", out assets) && assets is object[])
            {
                foreach (var o in (object[])assets)
                {
                    var a = o as Dictionary<string, object>;
                    string name = Str(a, "name"), url = Str(a, "browser_download_url");
                    if (url == null || !url.StartsWith(DownloadPrefix, StringComparison.Ordinal)) continue;
                    if (name == ExeAsset) u.ExeUrl = url;
                    else if (name == SumsAsset) u.SumsUrl = url;
                }
            }
            return u.ExeUrl != null && u.SumsUrl != null ? u : null;
        }

        // Downloads and verifies the new exe; returns its path in the temp folder.
        public static string Download(UpdateInfo u)
        {
            byte[] exe, sums;
            using (var wc = Client())
            {
                exe = wc.DownloadData(u.ExeUrl);
                sums = wc.DownloadData(u.SumsUrl);
            }
            string expected = null;
            foreach (var line in Encoding.ASCII.GetString(sums).Split('\n'))
            {
                var p = line.Trim().Split(new[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 2 && p[1] == ExeAsset) expected = p[0].ToLowerInvariant();
            }
            if (expected == null) throw new Exception("The release has no checksum for " + ExeAsset + ".");
            string actual;
            using (var sha = SHA256.Create())
                actual = BitConverter.ToString(sha.ComputeHash(exe)).Replace("-", "").ToLowerInvariant();
            if (actual != expected)
                throw new Exception("The download didn't match its published checksum, so it wasn't installed.");
            if (exe.Length < 4096 || exe[0] != 'M' || exe[1] != 'Z')
                throw new Exception("The download isn't a valid program.");

            string path = Path.Combine(Path.GetTempPath(), "RemoteComputerID-" + Display(u.Version) + ".exe");
            File.WriteAllBytes(path, exe);
            return path;
        }

        // Swaps the new exe in. Returns false if it couldn't (e.g. admin permission refused).
        public static bool Install(string newExe)
        {
            string target = Application.ExecutablePath;
            try { InstallFilesOrThrow(newExe, target); return true; }
            catch (UnauthorizedAccessException) { }

            // Installed for all users in Program Files: ask Windows for admin rights.
            var psi = new ProcessStartInfo(target, "--install-update \"" + newExe + "\" \"" + target + "\"")
            {
                Verb = "runas",
                UseShellExecute = true
            };
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode == 0;
                }
            }
            catch (System.ComponentModel.Win32Exception) { return false; } // UAC prompt declined
        }

        public static bool InstallFiles(string src, string target)
        {
            try { InstallFilesOrThrow(src, target); return true; } catch { return false; }
        }

        static void InstallFilesOrThrow(string src, string target)
        {
            // A running exe can't be overwritten, but it can be renamed out of the way.
            string old = target + ".old";
            if (File.Exists(old))
            {
                try { File.Delete(old); }
                catch { old = target + "." + DateTime.Now.Ticks + ".old"; }
            }
            File.Move(target, old);
            try { File.Copy(src, target); }
            catch { File.Move(old, target); throw; }
        }

        // Removes the old copy left behind by the last update.
        public static void CleanUp()
        {
            try
            {
                string exe = Application.ExecutablePath;
                foreach (var f in Directory.GetFiles(Path.GetDirectoryName(exe), Path.GetFileName(exe) + ".*old"))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        public static void Restart()
        {
            Process.Start(Application.ExecutablePath, "--after-update " + Process.GetCurrentProcess().Id);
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
        public bool AutoUpdate = true;
        public string IconText = ""; // tray icon; blank = first letter of the computer name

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
                        case "autoupdate": s.AutoUpdate = ParseBool(v); break;
                        case "icontext": s.IconText = ClipIcon(v); break;
                    }
                }
                catch { /* ignore bad values, keep default */ }
            }
            return s;
        }

        public const int IconMax = 3;

        // Up to three characters as the user sees them (an emoji counts as one).
        public static string ClipIcon(string v)
        {
            v = (v ?? "").Trim();
            var si = new StringInfo(v);
            return si.LengthInTextElements > IconMax ? si.SubstringByTextElements(0, IconMax) : v;
        }

        public string IconLabel()
        {
            string t = ClipIcon(IconText);
            if (t.Length > 0) return t;
            string name = Environment.MachineName;
            return name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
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
            sb.AppendLine("AutoUpdate=" + AutoUpdate);
            sb.AppendLine("IconText=" + IconText);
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
        readonly ToolStripMenuItem miShow, miAllScreens, miStartup, miUpdate;
        readonly System.Windows.Forms.Timer updateTimer;
        readonly Control invoker; // marshals background update work back to the UI thread
        SettingsForm settingsForm;
        Icon trayIcon;
        volatile bool dirty;
        int ticks;
        UpdateInfo available;
        string notifiedTag;
        bool updating;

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
            miUpdate = new ToolStripMenuItem("Check for updates...", null, delegate { UpdateClicked(); });
            var miExit = new ToolStripMenuItem("Exit", null, delegate { Quit(); });
            menu.Items.AddRange(new ToolStripItem[] { miHeader, new ToolStripSeparator(), miShow, miAllScreens, miSettings, miStartup, new ToolStripSeparator(), miUpdate,
                new ToolStripMenuItem("Version " + Updater.Display(Updater.Current)) { Enabled = false }, miExit });
            menu.Opening += delegate
            {
                miShow.Checked = s.Visible;
                miAllScreens.Checked = s.AllScreens;
                miStartup.Checked = Startup.IsEnabled();
                miUpdate.Text = available != null ? "Install update (" + available.Tag + ")..." : "Check for updates...";
                miUpdate.Enabled = !updating;
            };

            invoker = new Control();
            invoker.CreateControl();

            tray = new NotifyIcon { ContextMenuStrip = menu, Text = Clip("Remote Computer ID: " + Environment.MachineName, 63) };
            tray.DoubleClick += delegate { ShowSettings(); };
            tray.BalloonTipClicked += delegate { if (available != null) PromptInstall(available); };
            UpdateIcon();
            tray.Visible = true;

            // These fire on a background thread; just flag and let the UI timer rebuild.
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            timer = new System.Windows.Forms.Timer { Interval = 2000 };
            timer.Tick += OnTick;
            timer.Start();

            // First automatic update check a minute after start, then daily.
            updateTimer = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
            updateTimer.Tick += delegate
            {
                updateTimer.Interval = 24 * 60 * 60 * 1000;
                if (s.AutoUpdate) CheckForUpdates(false);
            };
            updateTimer.Start();

            Rebuild();
        }

        // ---- updates
        void OnUi(MethodInvoker work)
        {
            try { invoker.BeginInvoke(work); } catch (InvalidOperationException) { } // shutting down
        }

        static DialogResult Ask(string text, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            // A hidden topmost owner so the message isn't buried behind other windows.
            using (var owner = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                                          Location = new Point(-32000, -32000), Size = new Size(1, 1), FormBorderStyle = FormBorderStyle.None })
            {
                owner.Show();
                owner.Activate();
                return MessageBox.Show(owner, text, "Remote Computer ID", buttons, icon);
            }
        }

        void UpdateClicked()
        {
            if (available != null) PromptInstall(available);
            else CheckForUpdates(true);
        }

        void CheckForUpdates(bool manual)
        {
            if (updating) return;
            updating = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo u = null;
                Exception err = null;
                try { u = Updater.Check(); } catch (Exception ex) { err = ex; }
                OnUi(delegate
                {
                    updating = false;
                    if (err != null)
                    {
                        if (manual) Ask("Couldn't check for updates:\n" + err.Message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (u == null)
                    {
                        if (manual) Ask("You're up to date (version " + Updater.Display(Updater.Current) + ").", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    available = u;
                    if (manual) PromptInstall(u);
                    else if (notifiedTag != u.Tag)
                    {
                        notifiedTag = u.Tag;
                        tray.ShowBalloonTip(15000, "Update available",
                            "Remote Computer ID " + u.Tag + " is available. Click here to install it.", ToolTipIcon.Info);
                    }
                });
            });
        }

        void PromptInstall(UpdateInfo u)
        {
            if (updating) return;
            var answer = Ask("Remote Computer ID " + u.Tag + " is available (you have " + Updater.Display(Updater.Current) + ").\n\n" +
                             "Install it now? The app will restart, and your settings are kept.",
                             MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            updating = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                Exception err = null;
                try { ok = Updater.Install(Updater.Download(u)); } catch (Exception ex) { err = ex; }
                OnUi(delegate
                {
                    updating = false;
                    if (err != null)
                        Ask("The update failed:\n" + err.Message, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else if (!ok)
                        Ask("The update wasn't installed. Remote Computer ID is installed for all users, so it needs administrator permission to update.",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                    {
                        Updater.Restart();
                        Quit();
                    }
                });
            });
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
            using (var bmp = DrawIcon(s, n))
            {
                IntPtr h = bmp.GetHicon();
                Icon icon;
                using (var tmp = Icon.FromHandle(h)) icon = (Icon)tmp.Clone();
                DestroyIcon(h);
                tray.Icon = icon;
                if (trayIcon != null) trayIcon.Dispose();
                trayIcon = icon;
            }
        }

        internal static Bitmap DrawIcon(Settings s, int n)
        {
            var bmp = new Bitmap(n, n);
            using (var g = Graphics.FromImage(bmp))
            using (var bg = new SolidBrush(Color.FromArgb(255, s.BackColor)))
            using (var fg = new SolidBrush(Color.FromArgb(255, s.ForeColor)))
            using (var family = IconFamily(s.IconLabel()))
            using (var path = new GraphicsPath())
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Without this GDI+ treats pixel centres as integer coords,
                // which shifts everything half a pixel down and right.
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.FillRectangle(bg, 0, 0, n, n);
                // Draw the glyphs as a path and centre their actual ink bounds,
                // so font padding and ascent/descent don't push them off centre.
                path.AddString(s.IconLabel(), family, (int)FontStyle.Bold, n * 0.69f, PointF.Empty, StringFormat.GenericTypographic);
                var b = path.GetBounds();
                if (b.Width <= 0 || b.Height <= 0)
                {
                    path.Reset();
                    path.AddString("?", family, (int)FontStyle.Bold, n * 0.69f, PointF.Empty, StringFormat.GenericTypographic);
                    b = path.GetBounds();
                }
                // Shrink several characters (or a wide one) to fit inside the square,
                // using nearly the full width so three characters stay readable.
                float fitW = n * 0.94f, fitH = n * 0.84f;
                float k = Math.Min(1f, Math.Min(fitW / Math.Max(1f, b.Width), fitH / Math.Max(1f, b.Height)));
                using (var m = new Matrix())
                {
                    m.Translate(n / 2f, n / 2f);
                    m.Scale(k, k);
                    m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                    path.Transform(m);
                }
                g.FillPath(fg, path);
            }
            return bmp;
        }

        // GDI+ paths don't fall back to other fonts, so pick one that has the characters.
        static FontFamily IconFamily(string text)
        {
            string name = "Segoe UI";
            foreach (char c in text)
            {
                if (char.IsSurrogate(c)) { name = "Segoe UI Emoji"; break; }
                if (c >= 0x2000) name = "Segoe UI Symbol";
            }
            try { return new FontFamily(name); } catch (ArgumentException) { return new FontFamily("Segoe UI"); }
        }

        void Quit()
        {
            timer.Stop();
            updateTimer.Stop();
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
        readonly CheckBox clickThrough, onlyRemote, allScreens, autoUpdate;
        readonly TextBox iconText;
        string fontName; float fontSize; bool bold;
        Color fg, bg;

        public SettingsForm(Settings s, Action<Settings> apply)
        {
            original = s;
            this.apply = apply;

            // Sizes below are in pixels for Segoe UI 9pt at 100% (7x15 average character).
            // Scaling to the real dialog font fixes clipped controls on machines with
            // display scaling or a larger Windows text size.
            SuspendLayout();
            Text = "Remote Computer ID Settings";
            Font = DialogFont ?? SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(7F, 15F);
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

            iconText = new TextBox { Width = 48, MaxLength = Settings.IconMax, TextAlign = HorizontalAlignment.Center };
            new ToolTip().SetToolTip(iconText, "Up to 3 characters. Leave blank for the first letter of the computer name.");
            Row(t, "Tray icon:", iconText);

            allScreens = new CheckBox { Text = "Show on all monitors", AutoSize = true };
            Row(t, "", allScreens);
            clickThrough = new CheckBox { Text = "Click-through (mouse passes through the overlay)", AutoSize = true };
            Row(t, "", clickThrough);
            onlyRemote = new CheckBox { Text = "Only show during Remote Desktop sessions", AutoSize = true };
            Row(t, "", onlyRemote);
            autoUpdate = new CheckBox { Text = "Check for updates automatically", AutoSize = true };
            Row(t, "", autoUpdate);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(75, 23) };
            var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(75, 23) };
            var applyBtn = new Button { Text = "Apply", AutoSize = true, MinimumSize = new Size(75, 23) };
            var reset = new Button { Text = "Defaults", AutoSize = true, MinimumSize = new Size(75, 23) };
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
            ResumeLayout(false);
            // WinForms scales a multiline TextBox's height twice, so size it from the font.
            txt.Height = txt.Font.Height * 5 + 8;
            PerformLayout();
        }

        // Overrides the dialog font (used to check the layout at other text sizes).
        internal static Font DialogFont;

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
            autoUpdate.Checked = s.AutoUpdate;
            iconText.Text = s.IconText;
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
            n.AutoUpdate = autoUpdate.Checked;
            n.IconText = Settings.ClipIcon(iconText.Text);
            n.Visible = true;
            return n;
        }
    }
}
