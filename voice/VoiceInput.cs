using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace RimeVoiceInput
{
    static class Program
    {
        static Mutex _mutex;

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool created;
            _mutex = new Mutex(true, "RimeVoiceInput.SingleInstance", out created);
            if (!created) return;
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new VoiceContext());
        }
    }

    class VoiceHud : Form
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        string label = "\u542c"; // 听
        bool listening = true;
        float scale = 1f;
        const int BaseSize = 100;
        System.Windows.Forms.Timer autoHide = new System.Windows.Forms.Timer();

        public VoiceHud()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(36, 36, 38);
            DoubleBuffered = true;
            Opacity = 0.94;
            autoHide.Interval = 1600;
            autoHide.Tick += delegate { autoHide.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT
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

        public void ShowListening()
        {
            label = "\u542c";
            listening = true;
            autoHide.Stop();
            LayoutCenter();
            if (!Visible) Show();
            Invalidate();
        }

        public void ShowError(string text)
        {
            label = text;
            listening = false;
            LayoutCenter();
            if (!Visible) Show();
            Invalidate();
            autoHide.Stop();
            autoHide.Start();
        }

        public void HideHud()
        {
            autoHide.Stop();
            Hide();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            bool shortText = label.Length <= 1;
            float px = (shortText ? 44f : 20f) * scale;
            using (Font f = new Font(shortText ? "Microsoft YaHei UI" : "Microsoft YaHei UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat())
            using (SolidBrush br = new SolidBrush(Color.FromArgb(248, 248, 248)))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(label, f, br, new RectangleF(0, shortText ? -1.5f * scale : 0, Width, Height), sf);
            }
            if (listening)
            {
                // 右上角红点，表示正在听写
                float r = 4f * scale;
                using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 69, 58)))
                {
                    g.FillEllipse(red, Width - 18 * scale, 14 * scale, r * 2, r * 2);
                }
            }
        }
    }

    class HotkeyWindow : NativeWindow
    {
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public event Action Pressed;
        const int HotkeyId = 1;
        const uint MOD_ALT = 0x0001;
        const uint MOD_CONTROL = 0x0002;
        const uint MOD_NOREPEAT = 0x4000;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
            // Ctrl+Alt+V 开始 / 结束听写（可在源码改 VK 键）
            bool ok = RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.V);
            if (!ok) throw new InvalidOperationException("RegisterHotKey Ctrl+Alt+V failed");
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId)
            {
                var h = Pressed;
                if (h != null) h();
                return;
            }
            if (m.Msg == 0x0082) // WM_NCDESTROY
            {
                try { UnregisterHotKey(Handle, HotkeyId); } catch { }
            }
            base.WndProc(ref m);
        }
    }

    class VoiceContext : ApplicationContext
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        struct INPUT
        {
            [FieldOffset(0)] public int type;
            [FieldOffset(8)] public KEYBDINPUT ki;
        }

        const int INPUT_KEYBOARD = 1;
        const uint KEYEVENTF_KEYUP = 0x0002;
        const uint KEYEVENTF_UNICODE = 0x0004;

        HotkeyWindow hotkey;
        VoiceHud hud;
        SpeechRecognitionEngine recognizer;
        bool listening = false;

        public VoiceContext()
        {
            hud = new VoiceHud();
            try
            {
                hotkey = new HotkeyWindow();
                hotkey.Pressed += OnHotkey;
            }
            catch (Exception ex)
            {
                hud.ShowError("热键失败");
                Console.Error.WriteLine(ex.Message);
            }
        }

        void OnHotkey()
        {
            if (listening) StopListening();
            else StartListening();
        }

        void StartListening()
        {
            try
            {
                var infos = SpeechRecognitionEngine.InstalledRecognizers();
                var info = infos.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "zh")
                           ?? infos.FirstOrDefault();
                if (info == null)
                {
                    hud.ShowError("无语音");
                    return;
                }

                recognizer = new SpeechRecognitionEngine(info);
                recognizer.SetInputToDefaultAudioDevice();
                recognizer.LoadGrammar(new DictationGrammar());
                recognizer.SpeechRecognized += OnSpeechRecognized;
                recognizer.SpeechRecognitionRejected += delegate { };
                recognizer.RecognizeCompleted += delegate { };
                recognizer.RecognizeAsync(RecognizeMode.Multiple);
                listening = true;
                hud.ShowListening();
            }
            catch (Exception)
            {
                DisableRecognizer();
                listening = false;
                hud.ShowError("无麦克风");
            }
        }

        void StopListening()
        {
            listening = false;
            DisableRecognizer();
            hud.HideHud();
        }

        void DisableRecognizer()
        {
            try
            {
                if (recognizer != null)
                {
                    recognizer.RecognizeAsyncCancel();
                    recognizer.Dispose();
                    recognizer = null;
                }
            }
            catch { }
        }

        void OnSpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            try
            {
                if (e.Result == null) return;
                string text = e.Result.Text ?? "";
                // SAPI 中文听写可能把词用空格隔开，去掉汉字之间的空格
                text = Regex.Replace(text, @"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])", "");
                text = text.Trim();
                if (text.Length == 0) return;
                TypeUnicode(text);
            }
            catch { }
        }

        static void TypeUnicode(string text)
        {
            foreach (char ch in text)
            {
                INPUT[] inputs = new INPUT[2];
                inputs[0].type = INPUT_KEYBOARD;
                inputs[0].ki.wScan = (ushort)ch;
                inputs[0].ki.dwFlags = KEYEVENTF_UNICODE;
                inputs[1].type = INPUT_KEYBOARD;
                inputs[1].ki.wScan = (ushort)ch;
                inputs[1].ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
                SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
            }
        }
    }
}
