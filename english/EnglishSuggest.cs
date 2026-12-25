using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RimeEnglishSuggest
{
    static class Program
    {
        static Mutex _mutex;
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread]
        static void Main()
        {
            bool created;
            _mutex = new Mutex(true, "RimeEnglishSuggest.SingleInstance", out created);
            if (!created) return;
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SugContext());
        }
    }

    class SugForm : Form
    {
        public List<string> Words = new List<string>();
        public int Selected = 0;
        public event Action<int> Picked;
        public event Action<int> SelectionChanged;
        const int RowH = 26, Pad = 4;
        public SugForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(36, 36, 38);
            DoubleBuffered = true;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // NOACTIVATE | TOOLWINDOW（不抢焦点，但窗口自己能接鼠标点击选词）
                cp.ExStyle |= 0x08000000 | 0x00000080;
                return cp;
            }
        }
        public void UpdateList(List<string> words, int selected, int x, int y)
        {
            Words = words;
            Selected = selected;
            using (Graphics g = CreateGraphics())
            using (Font f = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                int maxW = 60;
                foreach (string w in words) maxW = Math.Max(maxW, (int)g.MeasureString(w, f).Width);
                int wd = Math.Max(110, maxW + 44);
                int ht = Math.Max(1, words.Count) * RowH + Pad * 2;
                Size = new Size(wd, ht);
                Region = new Region(RoundRect(new Rectangle(0, 0, wd, ht), 8));
                Rectangle scr = Screen.FromPoint(new Point(x, y)).WorkingArea;
                if (x + wd > scr.Right) x = scr.Right - wd;
                if (y + ht > scr.Bottom) y = Math.Max(scr.Top, y - ht - 24);
                Location = new Point(Math.Max(scr.Left, x), Math.Max(scr.Top, y));
            }
            Invalidate();
        }
        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2; GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (Font f = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush normal = new SolidBrush(Color.FromArgb(240, 240, 240)))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(150, 150, 150)))
            using (SolidBrush hiBg = new SolidBrush(Color.FromArgb(235, 235, 235)))
            using (SolidBrush hiTx = new SolidBrush(Color.FromArgb(25, 25, 25)))
            {
                for (int i = 0; i < Words.Count; i++)
                {
                    Rectangle row = new Rectangle(Pad, Pad + i * RowH, Width - Pad * 2, RowH);
                    if (i == Selected) { g.FillRectangle(hiBg, row); g.DrawString((i + 1) + "  " + Words[i], f, hiTx, row.X + 4, row.Y + 4); }
                    else { g.DrawString((i + 1) + "  " + Words[i], f, normal, row.X + 4, row.Y + 4); }
                }
            }
        }
        int RowAt(int y)
        {
            int i = (y - Pad) / RowH;
            return (i >= 0 && i < Words.Count) ? i : -1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = RowAt(e.Y);
            if (i >= 0 && i != Selected)
            {
                Selected = i;
                Invalidate();
                Action<int> h = SelectionChanged;
                if (h != null) h(i);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int i = RowAt(e.Y);
            if (i >= 0)
            {
                Action<int> h = Picked;
                if (h != null) h(i);
            }
        }
    }

    class SugContext : ApplicationContext
    {
        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO { public int cbSize; public uint flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }

        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint tid);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
        [DllImport("imm32.dll")] static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder sb, ref uint size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int cbSize);
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public int type; [FieldOffset(8)] public KEYBDINPUT ki; }

        SugForm form = new SugForm();
        List<KeyValuePair<string, double>> words = new List<KeyValuePair<string, double>>();
        Dictionary<string, double> wordScores = new Dictionary<string, double>();
        Dictionary<string, int> userWords = new Dictionary<string, int>();
        Dictionary<string, long> userLast = new Dictionary<string, long>();
        Dictionary<string, double> bigramBonus = new Dictionary<string, double>();
        double maxBigramLog = 1.0;
        string lastWord = "";
        List<string> shown = new List<string>();
        Dictionary<string, string> corrCache = new Dictionary<string, string>();
        HashSet<string> exclude = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string buffer = "";
        int selected = 0;
        DateTime ignoreUntil = DateTime.MinValue;
        HookProc keyProc, mouseProc;
        IntPtr keyHook, mouseHook;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        IntPtr lastFg = IntPtr.Zero;
        bool englishNow = false, excludedNow = false;
        string dir;
        string statePath, userPath, bigramPath;
        string wordPath, excludePath;

        public SugContext()
        {
            dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RimeImeHud");
            Directory.CreateDirectory(dir);
            wordPath = Path.Combine(dir, "english_words.txt");
            excludePath = Path.Combine(dir, "english_exclude.txt");
            statePath = Path.Combine(dir, "state.txt");
            userPath = Path.Combine(dir, "english_user.txt");
            bigramPath = Path.Combine(dir, "english_bigrams.txt");
            LoadWords();
            LoadUser();
            LoadBigrams();
            LoadExclude();
            timer.Interval = 250;
            timer.Tick += delegate { CheckForeground(); };
            timer.Start();
            try
            {
                keyProc = KeyHook; mouseProc = MouseHook;
                form.Picked += PickCandidate;
                form.SelectionChanged += delegate(int i) { selected = i; };
                IntPtr mod = GetModuleHandle(null);
                keyHook = SetWindowsHookEx(13, keyProc, mod, 0);   // WH_KEYBOARD_LL
                mouseHook = SetWindowsHookEx(14, mouseProc, mod, 0); // WH_MOUSE_LL
            }
            catch { }
        }

        void LoadWords()
        {
            try
            {
                if (!File.Exists(wordPath))
                {
                    string src = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "english_words.txt");
                    if (File.Exists(src)) File.Copy(src, wordPath, false);
                }
                if (File.Exists(wordPath))
                {
                    int i = 0;
                    foreach (string line in File.ReadAllLines(wordPath))
                    {
                        string[] parts = line.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length == 0) continue;
                        string w = parts[0].ToLowerInvariant();
                        if (w.Length < 2 || !IsAsciiLetters(w)) continue;
                        double sc;
                        if (parts.Length < 2 || !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc))
                            sc = 1.0 / (++i + 10.0);
                        words.Add(new KeyValuePair<string, double>(w, sc));
                        wordScores[w] = sc;
                    }
                }
            }
            catch { }
        }

        void LoadBigrams()
        {
            try
            {
                if (!File.Exists(bigramPath))
                {
                    string src = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "english_bigrams.txt");
                    if (File.Exists(src)) File.Copy(src, bigramPath, false);
                }
                if (!File.Exists(bigramPath)) return;
                List<KeyValuePair<string, double>> raw = new List<KeyValuePair<string, double>>();
                foreach (string line in File.ReadAllLines(bigramPath))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 3) continue;
                    if (!wordScores.ContainsKey(p[1])) continue;
                    double c;
                    if (!double.TryParse(p[2], out c)) continue;
                    raw.Add(new KeyValuePair<string, double>(p[0] + "\u0001" + p[1], Math.Log(1.0 + c)));
                }
                foreach (KeyValuePair<string, double> kv in raw) if (kv.Value > maxBigramLog) maxBigramLog = kv.Value;
                foreach (KeyValuePair<string, double> kv in raw)
                    bigramBonus[kv.Key] = 0.35 * kv.Value / maxBigramLog;
            }
            catch { }
        }
        double GetBigramBonus(string prev, string word)
        {
            if (string.IsNullOrEmpty(prev)) return 0.0;
            double v;
            return bigramBonus.TryGetValue(prev + "\u0001" + word, out v) ? (0.05 + v) : 0.0;
        }

        double UserBoost(string w)
        {
            int c; long last;
            if (!userWords.TryGetValue(w, out c)) return 1.0;
            if (!userLast.TryGetValue(w, out last) || last <= 0) return 1.0 + 1.5 * c;
            double days = ((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - last) / 86400.0;
            double decay = Math.Exp(-days / 14.0);
            if (decay < 0.15) decay = 0.15;
            return 1.0 + 1.5 * c * decay;
        }
        void LoadUser()
        {
            try
            {
                if (!File.Exists(userPath)) return;
                foreach (string line in File.ReadAllLines(userPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string w = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string[] cv = line.Substring(eq + 1).Trim().Split('|');
                    int c; long last = 0;
                    if (w.Length >= 2 && int.TryParse(cv[0], out c))
                    {
                        userWords[w] = c;
                        if (cv.Length > 1) long.TryParse(cv[1], out last);
                        userLast[w] = last;
                    }
                }
            }
            catch { }
        }
        void RecordUser(string w)
        {
            try
            {
                w = (w ?? "").ToLowerInvariant();
                if (w.Length < 2 || !IsAsciiLetters(w)) return;
                int c;
                userWords.TryGetValue(w, out c);
                c = Math.Min(99, c + 1);
                userWords[w] = c;
                userLast[w] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, int> kv in userWords)
                {
                    long lt; userLast.TryGetValue(kv.Key, out lt);
                    lines.Add(kv.Key + "=" + kv.Value + "|" + lt);
                }
                File.WriteAllLines(userPath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }
        static bool IsAsciiLetters(string s)
        {
            foreach (char c in s) if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))) return false;
            return true;
        }
        void LoadExclude()
        {
            string[] def = { "windowsterminal", "wt", "cmd", "conhost", "powershell", "pwsh", "mintty", "bash", "code", "code-insiders", "cursor", "devenv", "idea64", "pycharm64", "webstorm64", "clion64", "goland64", "rider64", "sublime_text", "notepad++", "imehud", "imevoice", "englishsuggest" };
            try
            {
                if (!File.Exists(excludePath)) File.WriteAllLines(excludePath, def, new UTF8Encoding(false));
                foreach (string line in File.ReadAllLines(excludePath))
                {
                    string s = line.Trim().ToLowerInvariant();
                    if (s.Length > 0 && !s.StartsWith("#")) exclude.Add(s);
                }
            }
            catch { foreach (string s in def) exclude.Add(s); }
        }

        static string GetProcessName(IntPtr hwnd)
        {
            try
            {
                uint pid; GetWindowThreadProcessId(hwnd, out pid);
                IntPtr h = OpenProcess(0x1000, false, pid);
                if (h == IntPtr.Zero) return "";
                try
                {
                    StringBuilder sb = new StringBuilder(1024); uint sz = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref sz))
                        return Path.GetFileNameWithoutExtension(sb.ToString()).ToLowerInvariant();
                }
                finally { CloseHandle(h); }
            }
            catch { }
            return "";
        }
        bool QueryConvertMode(IntPtr hwnd, out int mode)
        {
            mode = 0;
            try
            {
                IntPtr ime = ImmGetDefaultIMEWnd(hwnd);
                if (ime == IntPtr.Zero) return false;
                IntPtr res;
                if (SendMessageTimeout(ime, 0x0283, new IntPtr(1), IntPtr.Zero, 2, 15, out res) == IntPtr.Zero) return false;
                mode = (int)res.ToInt64();
                return mode != 0;
            }
            catch { return false; }
        }
        bool IsEnglishMode(IntPtr hwnd)
        {
            try
            {
                uint pid; uint tid = GetWindowThreadProcessId(hwnd, out pid);
                IntPtr hkl = GetKeyboardLayout(tid);
                int primary = ((int)((long)hkl & 0xFFFF)) & 0x3FF;
                if (primary == 0x09) return true;
                if (primary == 0x04)
                {
                    int mode;
                    if (QueryConvertMode(hwnd, out mode)) return (mode & 1) == 0;
                }
            }
            catch { }
            return false;
        }
        void CheckForeground()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg != lastFg) { lastFg = fg; HideAll(); }
                if (fg == IntPtr.Zero) return;
                string app = GetProcessName(fg);
                bool oldEng = englishNow;
                excludedNow = exclude.Contains(app);
                bool eng;
                bool gotFile = false; bool fileEng = false; IntPtr fileHwnd = IntPtr.Zero;
                try
                {
                    if (File.Exists(statePath))
                    {
                        string[] lines = File.ReadAllLines(statePath);
                        foreach (string ln in lines)
                        {
                            if (ln.StartsWith("english=")) fileEng = ln.EndsWith("1");
                            else if (ln.StartsWith("hwnd="))
                            {
                                long v; if (long.TryParse(ln.Substring(5), System.Globalization.NumberStyles.HexNumber, null, out v)) { fileHwnd = new IntPtr(v); gotFile = true; }
                            }
                        }
                    }
                }
                catch { }
                if (gotFile && fileHwnd == fg) eng = fileEng;
                else eng = IsEnglishMode(fg);
                englishNow = !excludedNow && eng;
                if (englishNow != oldEng)
                if (excludedNow || !englishNow)
                {
                    if (buffer.Length > 0) { buffer = ""; HideAll(); }
                }
            }
            catch { }
        }
        void HideAll()
        {
            buffer = "";
            shown.Clear();
            if (form.Visible) form.Hide();
        }
        static void SendSuffix(string s)
        {
            foreach (char ch in s)
            {
                INPUT[] a = new INPUT[2];
                a[0].type = 1; a[0].ki.wScan = ch; a[0].ki.dwFlags = 0x0004;
                a[1].type = 1; a[1].ki.wScan = ch; a[1].ki.dwFlags = 0x0004 | 0x0002;
                SendInput(2, a, Marshal.SizeOf(typeof(INPUT)));
            }
        }
        static void SendKey(ushort vk)
        {
            INPUT[] a = new INPUT[2];
            a[0].type = 1; a[0].ki.wVk = vk; a[0].ki.wScan = 0; a[0].ki.dwFlags = 0;
            a[1].type = 1; a[1].ki.wVk = vk; a[1].ki.wScan = 0; a[1].ki.dwFlags = 0x0002;
            SendInput(2, a, Marshal.SizeOf(typeof(INPUT)));
        }
        // Damerau-Levenshtein distance（含相邻换位），超过 limit 提前返回 limit+1
        static int EditDist(string a, string b, int limit)
        {
            int n = a.Length, m = b.Length;
            if (Math.Abs(n - m) > limit) return limit + 1;
            int[] prev2 = new int[m + 1];
            int[] prev = new int[m + 1];
            int[] cur = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++)
            {
                cur[0] = i;
                int rowMin = cur[0];
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int v = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        v = Math.Min(v, prev2[j - 2] + 1);
                    cur[j] = v;
                    if (v < rowMin) rowMin = v;
                }
                if (rowMin > limit) return limit + 1;
                int[] tmp = prev2; prev2 = prev; prev = cur; cur = tmp;
            }
            return prev[m];
        }
        // 全大写缩写 / camelCase（如 ABC、iPhone）不做自动更正
        static bool WorthCorrecting(string typed)
        {
            if (typed.Length < 3) return false;
            bool anyUpper = false, innerUpper = false;
            for (int i = 0; i < typed.Length; i++)
                if (char.IsUpper(typed[i])) { anyUpper = true; if (i > 0) innerUpper = true; }
            if (innerUpper) return false;
            if (anyUpper && typed.ToUpperInvariant() == typed) return false;
            return true;
        }
        // 英文拼写纠正：给打错的词找最可能的正确词（只对常见词、编辑距离小的情况给结果）
        string FindCorrection(string low)
        {
            if (low.Length < 3 || !IsAsciiLetters(low)) return null;
            if (wordScores.ContainsKey(low) || userWords.ContainsKey(low)) return null;
            string cached;
            if (corrCache.TryGetValue(low, out cached)) return cached;
            int maxD = low.Length >= 6 ? 2 : 1;
            string best = null; double bestScore = 0;
            char c0 = low[0];
            char c1 = low.Length > 1 ? low[1] : '\0';
            foreach (KeyValuePair<string, double> kv in words)
            {
                string w = kv.Key;
                if (w.Length < 2 || Math.Abs(w.Length - low.Length) > maxD) continue;
                if (w[0] != low[0] && !(w.Length > 1 && w[0] == c1 && w[1] == c0)) continue;
                int d = EditDist(low, w, maxD);
                if (d == 0 || d > maxD) continue;
                double minScore = d == 1 ? 0.0015 : 0.01;
                if (kv.Value < minScore) continue;
                int uc; userWords.TryGetValue(w, out uc);
                double sc = kv.Value * (d == 1 ? 1.0 : 0.35) * (1.0 + 0.5 * uc) + GetBigramBonus(lastWord, w);
                if (sc > bestScore) { bestScore = sc; best = w; }
            }
            corrCache[low] = best;
            if (corrCache.Count > 2000) corrCache.Clear();
            return best;
        }
        static string ApplyCase(string word, string typed)
        {
            bool upper = typed.Length > 0 && char.IsUpper(typed[0]);
            bool allUpper = typed.Length > 1 && typed.ToUpperInvariant() == typed;
            string w = word.ToLowerInvariant();
            if (allUpper) return w.ToUpperInvariant();
            if (upper) return char.ToUpperInvariant(w[0]) + w.Substring(1);
            return w;
        }
        // 采纳第 idx 个候选（数字键 / 鼠标点击 / Tab 都走这里）
        void PickCandidate(int idx)
        {
            if (idx < 0 || idx >= shown.Count) return;
            string pick = shown[idx];
            string typedLower = buffer.ToLowerInvariant();
            string pickLower = pick.ToLowerInvariant();
            if (pickLower.Length > typedLower.Length && pickLower.StartsWith(typedLower, StringComparison.Ordinal))
            {
                SendSuffix(pick.Substring(buffer.Length));
                RecordUser(pickLower);
                lastWord = pickLower;
            }
            else if (pickLower != typedLower && WorthCorrecting(buffer))
            {
                // 拼写纠正候选：把打错的词整体替换掉
                string corr = FindCorrection(typedLower);
                if (corr != null && corr == pickLower)
                {
                    for (int i = 0; i < buffer.Length; i++) SendKey(0x08);
                    SendSuffix(pick);
                    RecordUser(pickLower);
                    lastWord = pickLower;
                }
            }
            ignoreUntil = DateTime.Now.AddMilliseconds(150);
            buffer = "";
            HideAll();
        }
        void UpdateSuggestions()
        {
            shown.Clear();
            if (buffer.Length < 2) { if (form.Visible) form.Hide(); return; }
            string low = buffer.ToLowerInvariant();
            List<KeyValuePair<string, double>> cands = new List<KeyValuePair<string, double>>();
            foreach (KeyValuePair<string, double> kv in words)
            {
                string w = kv.Key;
                if (w.Length > low.Length && w.StartsWith(low, StringComparison.Ordinal))
                {
                    int uc; userWords.TryGetValue(w, out uc);
                    cands.Add(new KeyValuePair<string, double>(w, kv.Value * UserBoost(w) + GetBigramBonus(lastWord, w)));
                }
            }
            foreach (KeyValuePair<string, int> kv in userWords)
            {
                string w = kv.Key;
                if (wordScores.ContainsKey(w)) continue;
                if (w.Length > low.Length && w.StartsWith(low, StringComparison.Ordinal))
                    cands.Add(new KeyValuePair<string, double>(w, 0.02 * UserBoost(w) + GetBigramBonus(lastWord, w)));
            }
            cands.Sort(delegate(KeyValuePair<string, double> a, KeyValuePair<string, double> b)
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
            });
            for (int i = 0; i < cands.Count && shown.Count < 5; i++)
                shown.Add(ApplyCase(cands[i].Key, buffer));
            // 拼写纠正候选：打错的词放第一位（如 teh -> the、recieve -> receive）
            string corr = WorthCorrecting(buffer) ? FindCorrection(low) : null;
            if (corr != null)
            {
                string cased = ApplyCase(corr, buffer);
                int idx = shown.IndexOf(cased);
                if (idx > 0) shown.RemoveAt(idx);
                if (idx != 0) shown.Insert(0, cased);
                while (shown.Count > 5) shown.RemoveAt(shown.Count - 1);
            }
            if (shown.Count == 0) { if (form.Visible) form.Hide(); return; }
            selected = 0;
            form.UpdateList(shown, selected, CaretX(), CaretY());
            if (!form.Visible) form.Show();
            form.Invalidate();
        }
        int CaretX() { Point p = CaretPoint(); return p.X; }
        int CaretY() { Point p = CaretPoint(); return p.Y + 18; }
        Point CaretPoint()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                uint pid; uint tid = GetWindowThreadProcessId(fg, out pid);
                GUITHREADINFO gi = new GUITHREADINFO(); gi.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                if (GetGUIThreadInfo(tid, ref gi) && gi.hwndCaret != IntPtr.Zero)
                {
                    POINT pt = new POINT(); pt.X = gi.rcCaret.Left; pt.Y = gi.rcCaret.Bottom;
                    ClientToScreen(gi.hwndCaret, ref pt);
                    return new Point(pt.X, pt.Y);
                }
                POINT cur; GetCursorPos(out cur);
                return new Point(cur.X + 12, cur.Y + 12);
            }
            catch { }
            return new Point(100, 100);
        }
        bool Active { get { return form.Visible && shown.Count > 0; } }

        IntPtr KeyHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && (int)wParam == 0x0100) // WM_KEYDOWN
                {
                    KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = (int)k.vkCode;
                    if (DateTime.Now < ignoreUntil || !englishNow || excludedNow) { }
                    else if (vk == 0x09) // Tab: 采纳当前高亮候选（可用 ↑↓ / 鼠标 / 数字先选）
                    {
                        if (Active)
                        {
                            PickCandidate(form.Selected);
                            return (IntPtr)1;
                        }
                    }
                    else if (vk == 0x26 || vk == 0x28) // Up/Down
                    {
                        if (Active)
                        {
                            selected = (selected + (vk == 0x28 ? 1 : shown.Count - 1)) % shown.Count;
                            form.UpdateList(shown, selected, CaretX(), CaretY());
                            return (IntPtr)1;
                        }
                    }
                    else if (vk == 0x1B) // Esc
                    {
                        if (Active) { buffer = ""; HideAll(); return CallNextHookEx(keyHook, nCode, wParam, lParam); }
                        buffer = ""; HideAll();
                    }
                    else if (vk >= 0x41 && vk <= 0x5A) // A-Z
                    {
                        if (!englishNow || excludedNow)
                        {
                            HideAll();
                        }
                        else
                        {
                            bool shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
                            bool caps = false;
                            try { caps = Control.IsKeyLocked(Keys.CapsLock); } catch { }
                            char ch = (char)('a' + (vk - 0x41));
                            if (shift ^ caps) ch = char.ToUpperInvariant(ch);
                            buffer += ch;
                            UpdateSuggestions();
                        }
                    }
                    else if (vk == 0x08) // Backspace
                    {
                        if (buffer.Length > 0)
                        {
                            buffer = buffer.Substring(0, buffer.Length - 1);
                            UpdateSuggestions();
                        }
                    }
                    else if ((vk >= 0x31 && vk <= 0x35) || (vk >= 0x61 && vk <= 0x65)) // 1-5 / 小键盘 1-5：像中文输入法那样按编号选候选
                    {
                        if (Active)
                        {
                            int idx = vk >= 0x61 ? vk - 0x61 : vk - 0x31;
                            if (idx < shown.Count) { PickCandidate(idx); return (IntPtr)1; }
                        }
                        if (buffer.Length >= 2)
                        {
                            string bw = buffer.ToLowerInvariant();
                            if (wordScores.ContainsKey(bw) || userWords.ContainsKey(bw)) RecordUser(bw);
                            lastWord = bw;
                        }
                        if (buffer.Length > 0) { buffer = ""; if (form.Visible) form.Hide(); }
                    }
                    else if (vk == 0x20) // Space：英文拼写自动更正（仿 iOS：打错的词按空格自动换成正确词 + 空格）
                    {
                        bool handled = false;
                        bool ctrl = ((GetAsyncKeyState(0x11) & 0x8000) != 0) || ((GetAsyncKeyState(0x12) & 0x8000) != 0);
                        if (!ctrl && WorthCorrecting(buffer))
                        {
                            string low = buffer.ToLowerInvariant();
                            if (!wordScores.ContainsKey(low) && !userWords.ContainsKey(low))
                            {
                                string corr = FindCorrection(low);
                                if (corr != null)
                                {
                                    for (int i = 0; i < buffer.Length; i++) SendKey(0x08);
                                    SendSuffix(ApplyCase(corr, buffer));
                                    SendSuffix(" ");
                                    RecordUser(corr);
                                    lastWord = corr;
                                    ignoreUntil = DateTime.Now.AddMilliseconds(180);
                                    buffer = "";
                                    HideAll();
                                    handled = true;
                                }
                            }
                        }
                        if (handled) return (IntPtr)1;
                        if (buffer.Length >= 2)
                        {
                            string bw = buffer.ToLowerInvariant();
                            if (wordScores.ContainsKey(bw) || userWords.ContainsKey(bw)) RecordUser(bw);
                            lastWord = bw;
                        }
                        if (buffer.Length > 0) { buffer = ""; if (form.Visible) form.Hide(); }
                    }
                    else if (vk == 0x0D || (vk >= 0x30 && vk <= 0x39) || (vk >= 0xBA && vk <= 0xC0) || (vk >= 0xDB && vk <= 0xDF))
                    {
                        if (buffer.Length >= 2)
                        {
                            string bw = buffer.ToLowerInvariant();
                            if (wordScores.ContainsKey(bw) || userWords.ContainsKey(bw)) RecordUser(bw);
                            lastWord = bw;
                        }
                        if (buffer.Length > 0) { buffer = ""; if (form.Visible) form.Hide(); }
                    }
                    else if (vk == 0x25 || vk == 0x27 || vk == 0x24 || vk == 0x23 || vk == 0x2E) // arrows/home/end/delete
                    {
                        if (buffer.Length > 0) { buffer = ""; if (form.Visible) form.Hide(); }
                    }
                }
            }
            catch { }
            return CallNextHookEx(keyHook, nCode, wParam, lParam);
        }

        IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && ((int)wParam == 0x0201 || (int)wParam == 0x0204)) // L/R button down
                {
                    if ((int)wParam == 0x0201 && form.Visible && shown.Count > 0)
                    {
                        // 点在候选窗上：交给 SugForm.OnMouseDown 选词，不要先关掉
                        MSLLHOOKSTRUCT ms = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                        if (form.Bounds.Contains(new Point(ms.pt.X, ms.pt.Y)))
                            return CallNextHookEx(mouseHook, nCode, wParam, lParam);
                    }
                    if (buffer.Length > 0 || form.Visible) { buffer = ""; if (form.Visible) form.Hide(); }
                }
            }
            catch { }
            return CallNextHookEx(mouseHook, nCode, wParam, lParam);
        }
    }
}
