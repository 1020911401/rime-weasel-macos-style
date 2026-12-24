using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RimeImeHud
{
    static class Program
    {
        static Mutex _mutex;

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            if (args.Length > 0 && args[0] == "--help")
            {
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new HelpPreviewContext());
                return;
            }
            _mutex = new Mutex(true, "RimeImeHud.SingleInstance", out created);
            if (!created) return;
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool preview = args.Length > 0 && args[0] == "--preview";
            Application.Run(new HudContext(preview));
        }
    }

    class HudForm : Form
    {
        string label = "\u4e2d";
        float scale = 1f;
        const int BaseSize = 100;
        float opacityNow = 0f;
        public int HoldMs = 560;
        int phase = 0; // 1 fade in, 2 hold, 3 fade out
        DateTime phaseStart;
        System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        public HudForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(36, 36, 38);
            DoubleBuffered = true;
            Opacity = 0;
            anim.Interval = 15;
            anim.Tick += delegate { OnAnim(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT (click-through)
                return cp;
            }
        }

        void LayoutCenter()
        {
            Graphics g = this.CreateGraphics();
            scale = g.DpiX / 96f;
            g.Dispose();
            int size = (int)Math.Round(BaseSize * scale);
            Screen scr = Screen.FromHandle(GetForegroundWindow());
            Rectangle b = scr.WorkingArea;
            this.Size = new Size(size, size);
            this.Location = new Point(b.X + (b.Width - size) / 2, b.Y + (b.Height - size) / 2);
            using (GraphicsPath gp = RoundRect(new Rectangle(0, 0, size, size), (int)Math.Round(22 * scale)))
            {
                this.Region = new Region(gp);
            }
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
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

        public void ShowHud(string text)
        {
            label = text;
            LayoutCenter();
            phase = 1;
            phaseStart = DateTime.Now;
            opacityNow = 0f;
            Opacity = 0;
            if (!Visible) Show();
            Invalidate();
            anim.Stop();
            anim.Start();
        }

        void OnAnim()
        {
            double t = (DateTime.Now - phaseStart).TotalMilliseconds;
            if (phase == 1)
            {
                opacityNow = (float)Math.Min(1.0, t / 90.0);
                Opacity = opacityNow * 0.93;
                if (t >= 90) { phase = 2; phaseStart = DateTime.Now; }
            }
            else if (phase == 2)
            {
                if (t >= HoldMs) { phase = 3; phaseStart = DateTime.Now; }
            }
            else if (phase == 3)
            {
                opacityNow = 1f - (float)Math.Min(1.0, t / 190.0);
                Opacity = opacityNow * 0.93;
                if (t >= 190) { anim.Stop(); Hide(); phase = 0; }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            bool latin = label.Length > 1;
            float px = (latin ? 27f : 44f) * scale;
            using (Font f = new Font(latin ? "Segoe UI" : "Microsoft YaHei UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat())
            using (SolidBrush br = new SolidBrush(Color.FromArgb(248, 248, 248)))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                // measured centering: CJK glyphs sit slightly low, nudge up a bit
                RectangleF rc = new RectangleF(0, latin ? 0 : -1.5f * scale, this.Width, this.Height);
                g.DrawString(label, f, br, rc, sf);
            }
        }
    }

    class HudContext : ApplicationContext
    {
        HudForm hud = new HudForm();
        System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer();
        IntPtr lastHwnd = IntPtr.Zero;
        // Rime/Weasel 的内部中英切换（Ctrl+Space / Shift）不改键盘布局，靠 tail rime.weasel.INFO 里
        // "updated option: ascii_mode" 事件识别，并取引擎启动后的切换次数来恢复当前状态
        string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "rime.weasel", "rime.weasel.INFO");
        long logPos = 0;
        bool asciiMode = false;
        DateTime lastLogCheck = DateTime.MinValue;
        const string AsciiToken = "updated option: ascii_mode";

        // ---------- 按应用的输入习惯学习（多次手动切换才生效）+ 左键点击聚焦自动切换 ----------
        Dictionary<string, List<string>> appHist = new Dictionary<string, List<string>>();
        string prefsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RimeImeHud");
        string prefsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RimeImeHud", "app_prefs.txt");
        string statePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RimeImeHud", "state.txt");
        string lastStateFile = "";
        DateTime ignoreLearnUntil = DateTime.MinValue;
        bool lastChinese = true;
        bool lastChineseValid = false;
        System.Windows.Forms.Timer clickTimer = new System.Windows.Forms.Timer();
        System.Windows.Forms.Timer fixTimer = new System.Windows.Forms.Timer();
        int fixStage = 0;
        IntPtr fixHwnd = IntPtr.Zero;
        bool fixWantChinese = true;
        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        HookProc mouseProc;
        IntPtr mouseHook = IntPtr.Zero;

        [DllImport("user32.dll")]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")]
        static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder sb, ref uint size);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        void LoadPrefs()
        {
            try
            {
                if (!File.Exists(prefsPath)) return;
                foreach (string line in File.ReadAllLines(prefsPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string app = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string[] parts = line.Substring(eq + 1).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    appHist[app] = new List<string>(parts);
                }
            }
            catch { }
        }

        void SavePrefs()
        {
            try
            {
                Directory.CreateDirectory(prefsDir);
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, List<string>> kv in appHist)
                    lines.Add(kv.Key + "=" + string.Join(",", kv.Value.ToArray()));
                File.WriteAllLines(prefsPath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        static string GetProcessName(IntPtr hwnd)
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                IntPtr h = OpenProcess(0x1000, false, pid);
                if (h == IntPtr.Zero) return "";
                try
                {
                    StringBuilder sb = new StringBuilder(1024);
                    uint sz = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref sz))
                        return Path.GetFileNameWithoutExtension(sb.ToString()).ToLowerInvariant();
                }
                finally { CloseHandle(h); }
            }
            catch { }
            return "";
        }

        void RecordManual(string app, bool chinese)
        {
            if (string.IsNullOrEmpty(app) || app == "imehud") return;
            List<string> h;
            if (!appHist.TryGetValue(app, out h))
            {
                h = new List<string>();
                appHist[app] = h;
            }
            h.Add(chinese ? "zh" : "en");
            if (h.Count > 6) h.RemoveAt(0);
            SavePrefs();
        }

        bool? GetPref(string app)
        {
            List<string> h;
            if (string.IsNullOrEmpty(app) || !appHist.TryGetValue(app, out h)) return null;
            int zh = 0, en = 0;
            foreach (string x in h) { if (x == "zh") zh++; else if (x == "en") en++; }
            if (zh < 3 && en < 3) return null;
            if (zh > en) return true;
            if (en > zh) return false;
            return null; // 平手/不稳定 -> 不自动切
        }

        void SendCtrlSpace()
        {
            keybd_event(0x11, 0, 0, UIntPtr.Zero);
            keybd_event(0x20, 0, 0, UIntPtr.Zero);
            keybd_event(0x20, 0, 2, UIntPtr.Zero);
            keybd_event(0x11, 0, 2, UIntPtr.Zero);
        }

        bool EvalCurrent(IntPtr hwnd, out bool chineseLayout, out bool englishLayout, out bool native)
        {
            chineseLayout = englishLayout = false; native = true;
            if (hwnd == IntPtr.Zero) return false;
            uint pid;
            uint tid = GetWindowThreadProcessId(hwnd, out pid);
            IntPtr hkl = GetKeyboardLayout(tid);
            int primary = ((int)((long)hkl & 0xFFFF)) & 0x3FF;
            chineseLayout = primary == 0x04;
            englishLayout = primary == 0x09;
            if (!chineseLayout && !englishLayout) return false;
            int mode;
            bool modeOk = QueryConvertMode(hwnd, out mode);
            if (englishLayout) native = false;
            else if (modeOk) native = (mode & 1) != 0;
            else native = lastChineseValid ? lastChinese : true;
            return true;
        }

        void OnLeftClickFocus()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return;
                string app = GetProcessName(hwnd);
                bool? pref = GetPref(app);
                if (!pref.HasValue) return;
                bool chineseLayout, englishLayout, native;
                if (!EvalCurrent(hwnd, out chineseLayout, out englishLayout, out native)) return;
                bool want = pref.Value;
                if (native == want) return;
                ignoreLearnUntil = DateTime.Now.AddMilliseconds(1800);
                if (!want)
                {
                    // 目标英文：zh 布局下按 Ctrl+Space 切小狼毫中/英；已是 en-US 布局则本来就是英文
                    if (chineseLayout && native) SendCtrlSpace();
                }
                else
                {
                    if (englishLayout)
                    {
                        // 不再使用 Win+Space（留给 WinRust）；直接给前台窗口发输入语言切换请求回 zh-CN
                        PostMessage(hwnd, 0x0050, IntPtr.Zero, new IntPtr(0x08040804));
                        fixHwnd = hwnd; fixWantChinese = true; fixStage = 0;
                        fixTimer.Interval = 280; fixTimer.Stop(); fixTimer.Start();
                    }
                    else if (!native)
                    {
                        SendCtrlSpace();
                    }
                }
            }
            catch { }
        }

        void FixTick()
        {
            fixTimer.Stop();
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero || hwnd != fixHwnd) return;
                bool chineseLayout, englishLayout, native;
                if (!EvalCurrent(hwnd, out chineseLayout, out englishLayout, out native)) return;
                if (fixWantChinese)
                {
                    if (englishLayout)
                    {
                        if (fixStage == 0)
                        {
                            fixStage = 1;
                            PostMessage(hwnd, 0x0050, IntPtr.Zero, new IntPtr(0x08040804));
                            fixTimer.Start();
                        }
                        return;
                    }
                    if (!native && fixStage < 2)
                    {
                        fixStage = 2;
                        ignoreLearnUntil = DateTime.Now.AddMilliseconds(1500);
                        SendCtrlSpace();
                    }
                }
                else if (chineseLayout && native)
                {
                    SendCtrlSpace();
                }
            }
            catch { }
        }

        IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && (int)wParam == 0x0201) // WM_LBUTTONDOWN
                {
                    clickTimer.Stop();
                    clickTimer.Start();
                }
            }
            catch { }
            return CallNextHookEx(mouseHook, nCode, wParam, lParam);
        }

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("imm32.dll")]
        static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        const uint WM_IME_CONTROL = 0x0283;
        const int IMC_GETCONVERSIONMODE = 1;
        int lastState = -1;
        string lastLabel = "";

        bool QueryConvertMode(IntPtr hwnd, out int mode)
        {
            mode = 0;
            try
            {
                IntPtr ime = ImmGetDefaultIMEWnd(hwnd);
                if (ime == IntPtr.Zero) return false;
                IntPtr res;
                IntPtr ok = SendMessageTimeout(ime, WM_IME_CONTROL, new IntPtr(IMC_GETCONVERSIONMODE), IntPtr.Zero, 2, 15, out res);
                if (ok == IntPtr.Zero) return false;
                mode = (int)res.ToInt64();
                return mode != 0;
            }
            catch { return false; }
        }

        public HudContext(bool preview)
        {
            if (preview)
            {
                Preview();
                return;
            }
            LoadPrefs();
            SetupHelp();
            clickTimer.Interval = 150;
            clickTimer.Tick += delegate { clickTimer.Stop(); OnLeftClickFocus(); };
            fixTimer.Tick += delegate { FixTick(); };
            try
            {
                mouseProc = MouseHookProc;
                mouseHook = SetWindowsHookEx(14, mouseProc, GetModuleHandle(null), 0); // WH_MOUSE_LL
            }
            catch { }
            poll.Interval = 70;
            poll.Tick += delegate { Poll(); if ((DateTime.Now - lastLogCheck).TotalMilliseconds >= 100) { lastLogCheck = DateTime.Now; CheckRimeLog(); } };
            InitRimeLogState();
            poll.Start();
        }

        // ---------- 快捷操作说明弹窗（Ctrl+Alt+H / 托盘图标） ----------
        HelpForm help;
        NotifyIcon tray;
        HotkeyWindow hotkey;

        void SetupHelp()
        {
            try { help = new HelpForm(); } catch { }
            try
            {
                tray = new NotifyIcon();
                tray.Icon = LoadTrayIcon();
                tray.Text = "小狼毫输入法 · Ctrl+Alt+H 速查";
                ContextMenuStrip menu = new ContextMenuStrip();
                ToolStripMenuItem miHelp = new ToolStripMenuItem("输入法操作说明 (Ctrl+Alt+H)");
                miHelp.Font = new Font(miHelp.Font, FontStyle.Bold);
                miHelp.Click += delegate { ShowHelp(); };
                ToolStripMenuItem miExit = new ToolStripMenuItem("退出");
                miExit.Click += delegate { ExitApp(); };
                menu.Items.Add(miHelp);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(miExit);
                tray.ContextMenuStrip = menu;
                tray.DoubleClick += delegate { ShowHelp(); };
                tray.Visible = true;
            }
            catch { }
            try
            {
                hotkey = new HotkeyWindow();
                hotkey.Pressed += delegate { ShowHelp(); };
            }
            catch { }
        }

        static Icon LoadTrayIcon()
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rime", "icons", "ime_zh.ico");
                if (File.Exists(p)) return new Icon(p, SystemInformation.SmallIconSize);
            }
            catch { }
            return SystemIcons.Information;
        }

        void ShowHelp()
        {
            try
            {
                if (help == null) help = new HelpForm();
                if (help.Visible) help.HideNow();
                else help.ShowHelp(12000);
            }
            catch { }
        }

        void ExitApp()
        {
            try { if (help != null) help.HideNow(); } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } } catch { }
            try { if (hotkey != null) { hotkey.Dispose(); hotkey = null; } } catch { }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } } catch { }
                try { if (hotkey != null) { hotkey.Dispose(); hotkey = null; } } catch { }
                try { if (help != null) { help.Dispose(); help = null; } } catch { }
                try { if (mouseHook != IntPtr.Zero) { UnhookWindowsHookEx(mouseHook); mouseHook = IntPtr.Zero; } } catch { }
            }
            base.Dispose(disposing);
        }

        void InitRimeLogState()
        {
            try
            {
                if (!File.Exists(logPath)) return;
                byte[] all;
                using (FileStream fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    all = new byte[fs.Length];
                    int got = 0;
                    while (got < all.Length)
                    {
                        int n = fs.Read(all, got, all.Length - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    logPos = got;
                }
                string txt = Encoding.UTF8.GetString(all, 0, (int)Math.Min(all.Length, int.MaxValue));
                int start = txt.LastIndexOf("starting engine.", StringComparison.Ordinal);
                string seg = start >= 0 ? txt.Substring(start) : txt;
                asciiMode = false;
                ApplyLogEvents(seg, false);
            }
            catch { }
        }

        void ApplyLogEvents(string s, bool show)
        {
            int pos = 0;
            const string StartToken = "starting engine.";
            while (pos < s.Length)
            {
                int a = s.IndexOf(StartToken, pos, StringComparison.Ordinal);
                int b = s.IndexOf(AsciiToken, pos, StringComparison.Ordinal);
                if (a < 0 && b < 0) break;
                if (a >= 0 && (b < 0 || a < b))
                {
                    // 引擎重启后 ascii_mode 回到默认中文
                    asciiMode = false;
                    pos = a + StartToken.Length;
                }
                else
                {
                    asciiMode = !asciiMode;
                    // 只更新备用状态，弹窗统一由 Poll 按实际 IME 转换模式/键盘布局决定
                    pos = b + AsciiToken.Length;
                }
            }
        }

        void CheckRimeLog()
        {
            try
            {
                if (!File.Exists(logPath))
                {
                    logPos = 0;
                    return;
                }
                FileInfo fi = new FileInfo(logPath);
                if (fi.Length < logPos)
                {
                    // 日志轮转/清空：重算状态
                    InitRimeLogState();
                    return;
                }
                if (fi.Length == logPos) return;
                int toRead = (int)Math.Min(fi.Length - logPos, 1024 * 1024);
                byte[] buf = new byte[toRead];
                int read = 0;
                using (FileStream fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(logPos, SeekOrigin.Begin);
                    read = fs.Read(buf, 0, toRead);
                }
                int lastNl = -1;
                for (int i = read - 1; i >= 0; i--)
                {
                    if (buf[i] == (byte)'\n') { lastNl = i; break; }
                }
                if (lastNl < 0) return; // 只处理完整行，半行留着下次
                string s = Encoding.UTF8.GetString(buf, 0, lastNl + 1);
                logPos += lastNl + 1;
                ApplyLogEvents(s, true);
            }
            catch { }
        }

        void Preview()
        {
            hud.HoldMs = 2600;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 600;
            int ticks = 0;
            t.Tick += delegate
            {
                ticks++;
                if (ticks == 1) hud.ShowHud("\u4e2d");
                else if (ticks == 6) hud.ShowHud("ABC");
                else if (ticks >= 12) { t.Stop(); ExitThread(); }
            };
            t.Start();
        }

        void Poll()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return;
            uint pid;
            uint tid = GetWindowThreadProcessId(hwnd, out pid);
            IntPtr hkl = GetKeyboardLayout(tid);
            int langId = (int)((long)hkl & 0xFFFF);
            int primary = langId & 0x3FF;
            bool caps = false;
            try { caps = Control.IsKeyLocked(Keys.CapsLock); } catch { }
            bool chineseLayout = (primary == 0x04);
            bool englishLayout = (primary == 0x09);
            if (!chineseLayout && !englishLayout) return;

            int mode = 0;
            bool modeOk = QueryConvertMode(hwnd, out mode);
            bool native;
            if (englishLayout)
                native = false;
            else if (modeOk)
                native = (mode & 1) != 0; // IME_CMODE_NATIVE=1: 中文；0: 英文
            else
                native = !asciiMode;      // fallback: Rime 日志跟踪

            string label;
            int stateKey;
            if (!native)
            {
                label = caps ? "ABC" : "abc";
                stateKey = caps ? 2 : 1;
            }
            else
            {
                label = "\u4e2d";
                stateKey = 0;
            }
            bool chinese = native;
            try
            {
                string st = "english=" + (native ? "0" : "1") + "\nlabel=" + label + "\nhwnd=" + hwnd.ToInt64().ToString("X");
                if (st != lastStateFile)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(statePath));
                    File.WriteAllText(statePath, st, new UTF8Encoding(false));
                    lastStateFile = st;
                }
            }
            catch { }
            if (lastState == -1)
            {
                // 启动后先静默记录当前状态，不弹 HUD
                lastHwnd = hwnd;
                lastState = stateKey;
                lastLabel = label;
                lastChinese = chinese;
                lastChineseValid = true;
                return;
            }
            bool sameWindow = (hwnd == lastHwnd);
            // label 变了（含 CapsLock 大小写切换）就弹；同一窗口内中英切换才计入该 app 的输入习惯
            if (stateKey != lastState || label != lastLabel)
            {
                if (sameWindow && lastChineseValid && chinese != lastChinese && DateTime.Now > ignoreLearnUntil)
                {
                    string app = GetProcessName(hwnd);
                    RecordManual(app, chinese);
                }
                lastState = stateKey;
                lastLabel = label;
                lastHwnd = hwnd;
                hud.ShowHud(label);
            }
            else
            {
                lastHwnd = hwnd;
            }
            lastChinese = chinese;
            lastChineseValid = true;
        }
    }
}
