// Scroll Windows Virtual Desktops: roll the mouse wheel inside an area of the
// screen to switch virtual desktops. Builds with the C# compiler that ships
// with Windows (C# 5), see build.cmd.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScrollDesktops
{
    // Property names match the keys in config.json.
    public class Config
    {
        public int xMin { get; set; }
        public int xMax { get; set; }
        public int yMin { get; set; }
        public int yMax { get; set; }
        public int cooldownMs { get; set; }

        public Config()
        {
            xMin = -1; xMax = 40; yMin = -1; yMax = 40; cooldownMs = 150;
        }

        public bool Contains(int x, int y)
        {
            return x > xMin && x < xMax && y > yMin && y < yMax;
        }

        public static string FilePath
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "config.json"); }
        }

        public static Config Load()
        {
            if (!File.Exists(FilePath))
            {
                Config fresh = new Config();
                fresh.Save();
                return fresh;
            }
            try
            {
                return new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath)) ?? new Config();
            }
            catch (Exception e)
            {
                MessageBox.Show("Không đọc được config.json, đang dùng cấu hình mặc định.\n\n" + e.Message,
                    Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return new Config();
            }
        }

        public void Save()
        {
            try
            {
                string nl = Environment.NewLine;
                StringBuilder json = new StringBuilder();
                json.Append("{" + nl);
                json.Append("  \"xMin\": " + xMin + "," + nl);
                json.Append("  \"xMax\": " + xMax + "," + nl);
                json.Append("  \"yMin\": " + yMin + "," + nl);
                json.Append("  \"yMax\": " + yMax + "," + nl);
                json.Append("  \"cooldownMs\": " + cooldownMs + nl);
                json.Append("}" + nl);
                File.WriteAllText(FilePath, json.ToString());
            }
            catch (Exception e)
            {
                MessageBox.Show("Không ghi được config.json. Hãy để file exe trong thư mục có quyền ghi.\n\n" + e.Message,
                    Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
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

    class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "ScrollDesktops";

        readonly NotifyIcon tray = new NotifyIcon();
        readonly Control ui = new Control();
        readonly Native.HookProc hookProc; // kept in a field so the GC cannot collect it
        readonly Stopwatch sinceSwitch = new Stopwatch();
        readonly ToolStripMenuItem enabledItem = new ToolStripMenuItem("Bật cuộn chuyển desktop");
        readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("Chạy cùng Windows");
        Config config = Config.Load();
        IntPtr hook;
        int wheel;
        bool picking;

        public TrayApp()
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

            ToolStripMenuItem areaItem = new ToolStripMenuItem("Vùng cuộn");
            areaItem.DropDownItems.Add("Góc trên bên trái", null, delegate
            {
                Rectangle s = Screen.PrimaryScreen.Bounds;
                SetArea(s.Left - 1, s.Left + 40, s.Top - 1, s.Top + 40);
            });
            areaItem.DropDownItems.Add("Toàn bộ cạnh trên", null, delegate
            {
                Rectangle s = SystemInformation.VirtualScreen;
                SetArea(s.Left - 1, s.Right, s.Top - 1, s.Top + 40);
            });
            areaItem.DropDownItems.Add("Thanh taskbar", null, delegate
            {
                Rectangle s = Screen.PrimaryScreen.Bounds;
                int top = Screen.PrimaryScreen.WorkingArea.Bottom;
                if (top >= s.Bottom) top = s.Bottom - 48; // auto-hidden or not at the bottom
                SetArea(s.Left - 1, s.Right, top - 1, s.Bottom);
            });
            areaItem.DropDownItems.Add("Tự chọn bằng chuột...", null, delegate { PickArea(); });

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
            menu.Items.Add("Nạp lại cấu hình", null, delegate { config = Config.Load(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Thoát", null, delegate { ExitThread(); });

            tray.Icon = CreateIcon();
            tray.Text = Program.Title;
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.ShowBalloonTip(4000, Program.Title,
                "Đang chạy. Đưa chuột vào góc/vùng đã chọn rồi lăn con lăn. Nhấn chuột phải vào biểu tượng để cài đặt.",
                ToolTipIcon.Info);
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

        void SetArea(int xMin, int xMax, int yMin, int yMax)
        {
            config.xMin = xMin; config.xMax = xMax; config.yMin = yMin; config.yMax = yMax;
            config.Save();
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
                    SetArea(a.Left - 1, a.Right, a.Top - 1, a.Bottom);
                }
            }
            picking = false;
        }

        static bool IsStartupEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(RunValue) != null;
        }

        void ToggleStartup()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (startupItem.Checked) key.DeleteValue(RunValue, false);
                else key.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
            }
            startupItem.Checked = IsStartupEnabled();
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
            Native.UnhookWindowsHookEx(hook);
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    static class Program
    {
        public const string Title = "Scroll Desktops";

        [STAThread]
        static void Main()
        {
            bool first;
            using (Mutex mutex = new Mutex(true, @"Local\ScrollDesktops", out first))
            {
                if (!first)
                {
                    MessageBox.Show("Chương trình đang chạy rồi (xem biểu tượng cạnh đồng hồ).", Title);
                    return;
                }
                Native.SetProcessDPIAware(); // hook coordinates are physical pixels
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
                GC.KeepAlive(mutex);
            }
        }
    }
}
