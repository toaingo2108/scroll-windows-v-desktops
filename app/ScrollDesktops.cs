// Scroll Windows Virtual Desktops: roll the mouse wheel inside an area of the
// screen to switch virtual desktops. Builds with the C# compiler that ships
// with Windows (C# 5), see build.cmd.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

// Raise this before every release; release.ps1 and the updater use it.
[assembly: System.Reflection.AssemblyVersion("1.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.0")]

namespace ScrollDesktops
{
    // A rectangle the user dragged; the edges themselves are outside it.
    public class Area
    {
        public bool enabled { get; set; }
        public int xMin { get; set; }
        public int xMax { get; set; }
        public int yMin { get; set; }
        public int yMax { get; set; }

        public bool Contains(int x, int y)
        {
            return x > xMin && x < xMax && y > yMin && y < yMax;
        }
    }

    // Property names match the keys in config.json.
    public class Config
    {
        public bool topLeft { get; set; }
        public bool topEdge { get; set; }
        public bool taskbar { get; set; }
        public List<Area> areas { get; set; }
        public int cooldownMs { get; set; }

        public Config()
        {
            areas = new List<Area>();
            cooldownMs = 150;
        }

        // The presets follow the screen, so they stay right after a resolution change.
        public static Area TopLeftArea()
        {
            Rectangle s = Screen.PrimaryScreen.Bounds;
            return Make(s.Left - 1, s.Left + 40, s.Top - 1, s.Top + 40);
        }

        public static Area TopEdgeArea()
        {
            Rectangle s = SystemInformation.VirtualScreen;
            return Make(s.Left - 1, s.Right, s.Top - 1, s.Top + 40);
        }

        public static Area TaskbarArea()
        {
            Rectangle s = Screen.PrimaryScreen.Bounds;
            int top = Screen.PrimaryScreen.WorkingArea.Bottom;
            if (top >= s.Bottom) top = s.Bottom - 48; // auto-hidden or not at the bottom
            return Make(s.Left - 1, s.Right, top - 1, s.Bottom);
        }

        public static Area Make(int xMin, int xMax, int yMin, int yMax)
        {
            Area area = new Area();
            area.enabled = true;
            area.xMin = xMin; area.xMax = xMax; area.yMin = yMin; area.yMax = yMax;
            return area;
        }

        public bool Contains(int x, int y)
        {
            if (topLeft && TopLeftArea().Contains(x, y)) return true;
            if (topEdge && TopEdgeArea().Contains(x, y)) return true;
            if (taskbar && TaskbarArea().Contains(x, y)) return true;
            foreach (Area area in areas)
                if (area.enabled && area.Contains(x, y)) return true;
            return false;
        }

        public static string FilePath
        {
            get { return Path.Combine(Installer.Folder, "config.json"); }
        }

        static Config Default()
        {
            Config config = new Config();
            config.topLeft = true;
            return config;
        }

        public static Config Load()
        {
            if (!File.Exists(FilePath))
            {
                Config fresh = Default();
                fresh.Save();
                return fresh;
            }
            try
            {
                return Parse(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                MessageBox.Show("Không đọc được config.json, đang dùng cấu hình mặc định.\n\n" + e.Message,
                    Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return Default();
            }
        }

        static Config Parse(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Config config = serializer.Deserialize<Config>(json);
            if (config == null) return Default();
            if (config.areas == null) config.areas = new List<Area>();

            // Up to 1.1.0 the file held a single area as xMin, xMax, yMin, yMax.
            Dictionary<string, object> keys = serializer.Deserialize<Dictionary<string, object>>(json);
            if (keys.ContainsKey("xMin"))
            {
                Area old = serializer.Deserialize<Area>(json);
                if (Same(old, TopLeftArea())) config.topLeft = true;
                else if (Same(old, TopEdgeArea())) config.topEdge = true;
                else if (Same(old, TaskbarArea())) config.taskbar = true;
                else
                {
                    old.enabled = true;
                    config.areas.Add(old);
                }
                config.Save();
            }
            return config;
        }

        static bool Same(Area a, Area b)
        {
            return a.xMin == b.xMin && a.xMax == b.xMax && a.yMin == b.yMin && a.yMax == b.yMax;
        }

        public void Save()
        {
            try
            {
                string nl = Environment.NewLine;
                List<string> lines = new List<string>();
                foreach (Area a in areas)
                    lines.Add("    { \"enabled\": " + Bool(a.enabled) + ", \"xMin\": " + a.xMin + ", \"xMax\": " + a.xMax
                        + ", \"yMin\": " + a.yMin + ", \"yMax\": " + a.yMax + " }");
                string list = lines.Count == 0 ? "[]" : "[" + nl + string.Join("," + nl, lines.ToArray()) + nl + "  ]";
                File.WriteAllText(FilePath, "{" + nl
                    + "  \"topLeft\": " + Bool(topLeft) + "," + nl
                    + "  \"topEdge\": " + Bool(topEdge) + "," + nl
                    + "  \"taskbar\": " + Bool(taskbar) + "," + nl
                    + "  \"areas\": " + list + "," + nl
                    + "  \"cooldownMs\": " + cooldownMs + nl
                    + "}" + nl);
            }
            catch (Exception e)
            {
                MessageBox.Show("Không ghi được config.json.\n\n" + e.Message,
                    Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static string Bool(bool value)
        {
            return value ? "true" : "false";
        }
    }

    static class Native
    {
        public const int WH_MOUSE_LL = 14;
        public const int WM_MOUSEWHEEL = 0x020A;
        public const ushort VK_LWIN = 0x5B, VK_LCONTROL = 0xA2, VK_LEFT = 0x25, VK_RIGHT = 0x27;
        const uint INPUT_KEYBOARD = 1, KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2;

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public int x, y;
            public uint mouseData, flags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        // MOUSEINPUT is the largest member of the INPUT union; it fixes the struct size.
        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint count, INPUT[] inputs, int size);

        static INPUT Key(ushort vk, bool up)
        {
            INPUT input = new INPUT();
            input.type = INPUT_KEYBOARD;
            input.u.ki.wVk = vk;
            uint flags = up ? KEYEVENTF_KEYUP : 0;
            if (vk != VK_LCONTROL) flags |= KEYEVENTF_EXTENDEDKEY;
            input.u.ki.dwFlags = flags;
            return input;
        }

        // Win+Ctrl+Left/Right, sent as one batch so no other input lands in between.
        public static void SwitchDesktop(bool toRight)
        {
            ushort arrow = toRight ? VK_RIGHT : VK_LEFT;
            INPUT[] inputs =
            {
                Key(VK_LWIN, false), Key(VK_LCONTROL, false), Key(arrow, false),
                Key(arrow, true), Key(VK_LCONTROL, true), Key(VK_LWIN, true)
            };
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }

    // Full-screen overlay: the user drags a rectangle to choose the scroll area.
    class AreaPicker : Form
    {
        Point start;
        bool dragging;
        public Rectangle Area { get; private set; }

        public AreaPicker()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Color.Black;
            Opacity = 0.4;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            KeyPreview = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = SystemInformation.VirtualScreen;
            Activate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
            start = e.Location;
            dragging = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            Area = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y),
                                      Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            if (Area.Width < 5 || Area.Height < 5) return;
            Area = RectangleToScreen(Area);
            DialogResult = DialogResult.OK;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (Font font = new Font("Segoe UI", 14))
            {
                Point origin = PointToClient(Screen.PrimaryScreen.Bounds.Location);
                e.Graphics.DrawString("Kéo chuột để chọn vùng cuộn. Esc hoặc chuột phải để hủy.",
                    font, Brushes.White, origin.X + 60, origin.Y + 60);
            }
            if (dragging) e.Graphics.FillRectangle(Brushes.DeepSkyBlue, Area);
        }
    }

    // The program runs from a per-user folder, so deleting the downloaded file
    // loses neither the program nor its settings.
    static class Installer
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program.Id);
        public static readonly string ExePath = Path.Combine(Folder, Program.Id + ".exe");
        public static readonly string OldPath = ExePath + ".old";
        public static readonly string NewPath = ExePath + ".new";
        static readonly string Shortcut = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), Program.Title + ".lnk");
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsInstalledCopy
        {
            get { return string.Equals(Application.ExecutablePath, ExePath, StringComparison.OrdinalIgnoreCase); }
        }

        public static Version VersionOf(string file)
        {
            return new Version(FileVersionInfo.GetVersionInfo(file).FileVersion);
        }

        public static void Start(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(ExePath, arguments);
            info.UseShellExecute = false;
            info.WorkingDirectory = Folder;
            Process.Start(info);
        }

        // Called when started from anywhere else: install or upgrade, then hand over.
        public static void InstallAndStart()
        {
            if (File.Exists(ExePath) && VersionOf(ExePath) >= Program.Version)
            {
                Start("");
                return;
            }

            EventWaitHandle exit;
            if (EventWaitHandle.TryOpenExisting(Program.ExitEvent, out exit))
                using (exit) exit.Set(); // ask the older copy to quit

            using (Mutex mutex = new Mutex(false, Program.MutexName))
            {
                if (!Program.Acquire(mutex, 10000))
                {
                    MessageBox.Show("Hãy thoát chương trình đang chạy (biểu tượng cạnh đồng hồ) rồi mở lại.", Program.Title);
                    return;
                }
                Directory.CreateDirectory(Folder);
                // The old copy may still be closing: a locked exe can be renamed, not overwritten.
                if (File.Exists(ExePath))
                {
                    File.Delete(OldPath);
                    File.Move(ExePath, OldPath);
                }
                File.Copy(Application.ExecutablePath, ExePath);
                // Keep settings made by version 1.0, which stored them next to the exe.
                string previous = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "config.json");
                if (File.Exists(previous) && !File.Exists(Config.FilePath))
                    File.Copy(previous, Config.FilePath);
                mutex.ReleaseMutex();
            }
            Start("--installed");
        }

        // Start menu entry, so the program is easy to find again.
        public static void CreateShortcut()
        {
            try
            {
                Type type = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(type);
                object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                    new object[] { Shortcut });
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { ExePath });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception) { } // the program works without it
        }

        public static void Uninstall()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                key.DeleteValue(Program.Id, false);
            File.Delete(Shortcut);
            // A running exe cannot delete itself; let cmd do it after we quit.
            string files = "\"" + ExePath + "\" \"" + OldPath + "\" \"" + NewPath + "\" \"" + Config.FilePath + "\"";
            ProcessStartInfo info = new ProcessStartInfo("cmd.exe",
                "/c ping -n 4 127.0.0.1 >nul & del /f /q " + files + " & rmdir \"" + Folder + "\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = Path.GetTempPath();
            Process.Start(info);
        }
    }

    // Updates come from the latest GitHub release of this repository.
    static class Updater
    {
        const string LatestUrl = "https://api.github.com/repos/toaingo2108/scroll-windows-v-desktops/releases/latest";
        const string DownloadPrefix = "https://github.com/toaingo2108/scroll-windows-v-desktops/releases/download/";

        public class Release
        {
            public string tag_name { get; set; }
            public List<Asset> assets { get; set; }
        }

        public class Asset
        {
            public string name { get; set; }
            public string browser_download_url { get; set; }
            public string digest { get; set; }
        }

        static WebClient Client()
        {
            WebClient client = new WebClient();
            client.Headers[HttpRequestHeader.UserAgent] = "ScrollDesktops"; // GitHub rejects requests without one
            return client;
        }

        // Downloads a newer release to Installer.NewPath and returns its version,
        // or null when this version is the latest.
        public static Version Download()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            Release release;
            using (WebClient client = Client())
                release = new JavaScriptSerializer().Deserialize<Release>(client.DownloadString(LatestUrl));

            Version latest = new Version(release.tag_name.TrimStart('v'));
            if (latest <= Program.Version) return null;

            Asset asset = release.assets.Find(delegate(Asset a) { return a.name == "ScrollDesktops.exe"; });
            if (asset == null || !asset.browser_download_url.StartsWith(DownloadPrefix, StringComparison.Ordinal))
                throw new InvalidDataException("Bản phát hành không có file ScrollDesktops.exe.");

            using (WebClient client = Client())
                client.DownloadFile(asset.browser_download_url, Installer.NewPath);

            // Refuse a damaged file, or one that is not actually newer (that would update forever).
            if (asset.digest != "sha256:" + Sha256(Installer.NewPath)
                || Installer.VersionOf(Installer.NewPath) <= Program.Version)
            {
                File.Delete(Installer.NewPath);
                throw new InvalidDataException("File tải về không hợp lệ.");
            }
            return latest;
        }

        static string Sha256(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        // Windows lets a running exe be renamed, so swap the files and restart.
        public static void Apply()
        {
            File.Delete(Installer.OldPath);
            File.Move(Installer.ExePath, Installer.OldPath);
            try
            {
                File.Move(Installer.NewPath, Installer.ExePath);
                Installer.Start("--updated");
            }
            catch (Exception)
            {
                File.Copy(Installer.OldPath, Installer.ExePath, true);
                throw;
            }
        }
    }

    class TrayApp : ApplicationContext
    {

        readonly NotifyIcon tray = new NotifyIcon();
        readonly Control ui = new Control();
        readonly Native.HookProc hookProc; // kept in a field so the GC cannot collect it
        readonly Stopwatch sinceSwitch = new Stopwatch();
        readonly ToolStripMenuItem enabledItem = new ToolStripMenuItem("Bật cuộn chuyển desktop");
        readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("Chạy cùng Windows");
        Config config = Config.Load();
        readonly ToolStripMenuItem areaItem = new ToolStripMenuItem("Vùng cuộn");
        IntPtr hook;
        int wheel;
        bool picking, checking;
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        readonly EventWaitHandle exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEvent);
        RegisteredWaitHandle exitWait;

        public TrayApp(bool updated)
        {
            ui.CreateControl();
            IntPtr unused = ui.Handle;

            hookProc = OnMouse;
            hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, hookProc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());

            enabledItem.Checked = true;
            enabledItem.CheckOnClick = true;
            startupItem.Checked = IsStartupEnabled();
            startupItem.Click += delegate { ToggleStartup(); };

            BuildAreaMenu();

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(enabledItem);
            menu.Items.Add(areaItem);
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Mở file cấu hình", null, delegate
            {
                if (!File.Exists(Config.FilePath)) config.Save();
                Process.Start("notepad.exe", "\"" + Config.FilePath + "\"");
            });
            menu.Items.Add("Nạp lại cấu hình", null, delegate { config = Config.Load(); BuildAreaMenu(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Kiểm tra cập nhật (đang dùng " + Program.Version.ToString(3) + ")", null,
                delegate { CheckForUpdate(true); });
            menu.Items.Add("Gỡ cài đặt...", null, delegate { Uninstall(); });
            menu.Items.Add("Thoát", null, delegate { ExitThread(); });

            tray.Icon = CreateIcon();
            tray.Text = Program.Title;
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            Notify(updated
                ? "Đã cập nhật lên phiên bản " + Program.Version.ToString(3) + "."
                : "Đang chạy. Đưa chuột vào góc/vùng đã chọn rồi lăn con lăn. Nhấn chuột phải vào biểu tượng để cài đặt.");

            // Lets a newer exe, opened by the user, replace this one.
            exitWait = ThreadPool.RegisterWaitForSingleObject(exitEvent,
                delegate { ui.BeginInvoke(new Action(ExitThread)); }, null, -1, true);

            // First check shortly after start, then every 6 hours.
            updateTimer.Interval = 10000;
            updateTimer.Tick += delegate
            {
                updateTimer.Interval = 6 * 60 * 60 * 1000;
                CheckForUpdate(false);
            };
            updateTimer.Start();
        }

        void Notify(string text)
        {
            tray.ShowBalloonTip(4000, Program.Title, text, ToolTipIcon.Info);
        }

        // Automatic checks stay silent when offline; a manual check reports the result.
        void CheckForUpdate(bool manual)
        {
            if (checking) return;
            checking = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Version latest = null;
                Exception error = null;
                try { latest = Updater.Download(); }
                catch (Exception e) { error = e; }
                ui.BeginInvoke(new Action(delegate { FinishUpdate(latest, error, manual); }));
            });
        }

        void FinishUpdate(Version latest, Exception error, bool manual)
        {
            checking = false;
            if (picking) return; // try again at the next check
            if (error == null && latest != null)
            {
                try
                {
                    Updater.Apply();
                    ExitThread();
                    return;
                }
                catch (Exception e) { error = e; }
            }
            if (!manual) return;
            Notify(error == null ? "Bạn đang dùng bản mới nhất." : "Không cập nhật được: " + error.Message);
        }

        void Uninstall()
        {
            if (MessageBox.Show("Gỡ Scroll Desktops và xoá cấu hình khỏi máy này?", Program.Title,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Installer.Uninstall();
            ExitThread();
        }

        IntPtr OnMouse(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (int)wParam == Native.WM_MOUSEWHEEL && enabledItem.Checked && !picking)
            {
                Native.MSLLHOOKSTRUCT data = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam, typeof(Native.MSLLHOOKSTRUCT));
                if (config.Contains(data.x, data.y))
                {
                    OnWheel((short)(data.mouseData >> 16));
                    return (IntPtr)1; // swallow, so the window underneath does not scroll too
                }
                wheel = 0;
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void OnWheel(int delta)
        {
            // Touchpads send many small deltas; act once per full notch (120).
            if (Math.Sign(delta) != Math.Sign(wheel)) wheel = 0;
            wheel += delta;
            if (Math.Abs(wheel) < 120) return;
            bool toRight = wheel < 0;
            wheel = 0;
            if (sinceSwitch.IsRunning && sinceSwitch.ElapsedMilliseconds < config.cooldownMs) return;
            sinceSwitch.Restart();
            // Send the keys after the hook returns; Windows drops slow hooks.
            ui.BeginInvoke(new Action(delegate { Native.SwitchDesktop(toRight); }));
        }

        // Every area has its own check mark; any number can be on at once.
        void BuildAreaMenu()
        {
            areaItem.DropDownItems.Clear();
            AddArea("Góc trên bên trái", config.topLeft, delegate(bool on) { config.topLeft = on; });
            AddArea("Toàn bộ cạnh trên", config.topEdge, delegate(bool on) { config.topEdge = on; });
            AddArea("Thanh taskbar", config.taskbar, delegate(bool on) { config.taskbar = on; });
            for (int i = 0; i < config.areas.Count; i++)
            {
                Area area = config.areas[i];
                string name = "Vùng tự chọn " + (i + 1) + " (" + (area.xMax - area.xMin - 1) + " × "
                    + (area.yMax - area.yMin - 1) + " tại " + (area.xMin + 1) + ", " + (area.yMin + 1) + ")";
                AddArea(name, area.enabled, delegate(bool on) { area.enabled = on; });
            }
            areaItem.DropDownItems.Add(new ToolStripSeparator());
            areaItem.DropDownItems.Add("Thêm vùng bằng chuột...", null, delegate { PickArea(); });
            if (config.areas.Count > 0)
                areaItem.DropDownItems.Add("Xoá các vùng tự chọn", null, delegate
                {
                    config.areas.Clear();
                    config.Save();
                    BuildAreaMenu();
                });
        }

        void AddArea(string name, bool on, Action<bool> set)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(name);
            item.Checked = on;
            item.CheckOnClick = true;
            item.CheckedChanged += delegate
            {
                set(item.Checked);
                config.Save();
            };
            areaItem.DropDownItems.Add(item);
        }

        void PickArea()
        {
            if (picking) return;
            picking = true;
            using (AreaPicker picker = new AreaPicker())
            {
                if (picker.ShowDialog() == DialogResult.OK)
                {
                    Rectangle a = picker.Area;
                    config.areas.Add(Config.Make(a.Left - 1, a.Right, a.Top - 1, a.Bottom));
                    config.Save();
                    BuildAreaMenu();
                }
            }
            picking = false;
        }

        static bool IsStartupEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Installer.RunKey))
                return key != null && key.GetValue(Program.Id) != null;
        }

        void ToggleStartup()
        {
            SetStartup(!startupItem.Checked);
            startupItem.Checked = IsStartupEnabled();
        }

        static void SetStartup(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Installer.RunKey))
            {
                if (enabled) key.SetValue(Program.Id, "\"" + Installer.ExePath + "\"");
                else key.DeleteValue(Program.Id, false);
            }
        }

        // Version 1.0 registered the exe wherever it was; point that at the installed copy.
        public static void RefreshStartup()
        {
            if (IsStartupEnabled()) SetStartup(true);
        }

        static Icon CreateIcon()
        {
            using (Bitmap bitmap = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.FillRectangle(Brushes.DodgerBlue, 1, 6, 14, 20);
                    g.FillRectangle(Brushes.White, 17, 6, 14, 20);
                }
                IntPtr handle = bitmap.GetHicon();
                Icon icon = (Icon)Icon.FromHandle(handle).Clone();
                Native.DestroyIcon(handle);
                return icon;
            }
        }

        protected override void ExitThreadCore()
        {
            exitWait.Unregister(null);
            updateTimer.Stop();
            Native.UnhookWindowsHookEx(hook);
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    static class Program
    {
        public const string Title = "Scroll Desktops";
        public const string Id = "ScrollDesktops";
        public const string MutexName = @"Local\" + Id;
        public const string ExitEvent = @"Local\" + Id + ".Exit";
        public static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;

        public static bool Acquire(Mutex mutex, int timeoutMs)
        {
            try { return mutex.WaitOne(timeoutMs); }
            catch (AbandonedMutexException) { return true; }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Native.SetProcessDPIAware(); // hook coordinates are physical pixels
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (!Installer.IsInstalledCopy)
            {
                try { Installer.InstallAndStart(); }
                catch (Exception e)
                {
                    MessageBox.Show("Không cài đặt được:\n\n" + e.Message, Title,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return;
            }

            bool updated = Array.IndexOf(args, "--updated") >= 0;
            bool handedOver = updated || Array.IndexOf(args, "--installed") >= 0;
            using (Mutex mutex = new Mutex(false, MutexName))
            {
                // After an install or update the previous process may still be closing.
                if (!Acquire(mutex, handedOver ? 10000 : 0))
                {
                    MessageBox.Show("Chương trình đang chạy rồi (xem biểu tượng cạnh đồng hồ).", Title);
                    return;
                }
                try { File.Delete(Installer.OldPath); }
                catch (Exception) { } // still locked; removed next time
                Installer.CreateShortcut();
                TrayApp.RefreshStartup();
                Application.Run(new TrayApp(updated));
                mutex.ReleaseMutex();
            }
        }
    }
}
