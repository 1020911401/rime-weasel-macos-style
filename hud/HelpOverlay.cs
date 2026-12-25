using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RimeImeHud
{
    // 输入法操作速查卡片：Ctrl+Alt+H 或托盘图标弹出，点任意处 / 再按热键关闭
    class HelpForm : Form
    {
        struct Row { public bool Header; public string Key; public string Desc; }

        Row[] rows;
        float[] rowY;
        float scale = 1f;
        int cardW = 620;
        int cardH = 400;
        float padX = 24f;
        float keyCol = 176f;
        System.Windows.Forms.Timer autoHide = new System.Windows.Forms.Timer();

        Font titleFont, hintFont, headFont, keyFont, descFont;

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        static Row H(string t) { Row r; r.Header = true; r.Key = t; r.Desc = ""; return r; }
        static Row R(string k, string d) { Row r; r.Header = false; r.Key = k; r.Desc = d; return r; }

        public HelpForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(30, 30, 33);
            DoubleBuffered = true;
            Opacity = 0.97;
            rows = new Row[] {
                H("中文输入"),
                R("Ctrl + 空格", "中文 / 英文 切换（已按应用自动记忆习惯）"),
                R("1 - 5", "选当前排第 n 个候选，直接上屏"),
                R("空格", "上屏高亮候选"),
                R("← / →", "候选间逐词移动，自动跨页"),
                R("↑", "展开为 4 排 × 5 列（共 20 个候选）"),
                R("展开后 ↑ / ↓", "上下跳排同列；末排 ↓ 翻下一组；首排 ↑ 收回"),
                R("Esc", "取消输入并收回单行"),
                R("v 模式", "vhelp 看符号索引（vbd 标点 / vsx 数学 / vjt 箭头…）"),
                R("拼音打错", "相邻字母颠倒 / 多打漏打一个字母也能纠回（jitnian / jintiann → 今天）"),
                H("英文与联想"),
                R("英文 ≥2 字母", "弹 5 个候选：1 - 5 或点击直接选，↑ / ↓ 移动高亮，Tab 采纳高亮，Esc 关闭"),
                R("英文打错词", "仿 iOS：按空格自动更正（teh→the、recieve→receive），全大写/缩写不改"),
                R("中文上屏后", "自动给下一词联想候选：1 - 5 或 Tab 选词；空格取消（不选词）"),
                R("Ctrl + Alt + P", "联想总开关：开 / 关（不弹提示，关掉后重启也记住）"),
                R("联想占位时", "← / → / Enter / Shift+Enter 直接放行给应用"),
                H("语音"),
                R("Ctrl + Alt + V", "开始 / 结束语音听写（离线识别，写到光标处）"),
                H("其他"),
                R("Ctrl + Alt + H", "打开 / 关闭本说明（也可点托盘图标）"),
                R("PageUp / PageDn", "翻页（或点候选窗右侧 < > 箭头）"),
                R("点击候选", "直接上屏"),
            };
            autoHide.Tick += delegate { autoHide.Stop(); Hide(); };
            EnsureLayout();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        void EnsureLayout()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    scale = g.DpiX / 96f;
            }
            catch { scale = 1f; }

            if (titleFont == null)
            {
                titleFont = new Font("Microsoft YaHei UI", 20f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
                hintFont = new Font("Microsoft YaHei UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                headFont = new Font("Microsoft YaHei UI", 13f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
                keyFont = new Font("Microsoft YaHei UI", 13.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
                descFont = new Font("Microsoft YaHei UI", 13.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            }

            float y = 64f * scale;
            rowY = new float[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                rowY[i] = y;
                y += rows[i].Header ? 36f * scale : 31f * scale;
            }
            cardW = (int)Math.Ceiling(620 * scale);
            cardH = (int)Math.Ceiling(y + 16f * scale);
            padX = 24f * scale;
            keyCol = 176f * scale;
        }

        public void ShowHelp(int autoHideMs)
        {
            EnsureLayout();
            Screen scr = Screen.FromHandle(GetForegroundWindow());
            Rectangle b = scr.WorkingArea;
            this.Size = new Size(cardW, cardH);
            int x = b.X + (b.Width - cardW) / 2;
            int y = b.Y + (b.Height - cardH) / 2;
            if (y < b.Y + 8) y = b.Y + 8;
            this.Location = new Point(x, y);
            using (GraphicsPath gp = RoundRect(new Rectangle(0, 0, cardW, cardH), (int)Math.Round(16 * scale)))
            {
                this.Region = new Region(gp);
            }
            if (!Visible) Show();
            TopMost = true;
            Invalidate();
            autoHide.Stop();
            autoHide.Interval = autoHideMs;
            autoHide.Start();
        }

        public void HideNow()
        {
            autoHide.Stop();
            Hide();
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            HideNow();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 完全自绘
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(BackColor);

            using (SolidBrush white = new SolidBrush(Color.FromArgb(248, 248, 248)))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(150, 150, 156)))
            using (SolidBrush accent = new SolidBrush(Color.FromArgb(126, 186, 255)))
            using (SolidBrush chipBg = new SolidBrush(Color.FromArgb(58, 58, 64)))
            using (SolidBrush rowBg = new SolidBrush(Color.FromArgb(215, 218, 222)))
            using (Pen sep = new Pen(Color.FromArgb(64, 64, 70), 1f))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;

                g.DrawString("小狼毫 · 输入法操作", titleFont, white, padX, 18f * scale);
                sf.Alignment = StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("再按 Ctrl+Alt+H 或点任意处关闭", hintFont, dim,
                    new RectangleF(0, 24f * scale, cardW - padX, 26f * scale), sf);
                sf.Alignment = StringAlignment.Near;

                float divY = 60f * scale;
                g.DrawLine(sep, padX, divY, cardW - padX, divY);

                for (int i = 0; i < rows.Length; i++)
                {
                    float y = rowY[i];
                    if (rows[i].Header)
                    {
                        float h = 14f * scale;
                        using (SolidBrush bar = new SolidBrush(Color.FromArgb(126, 186, 255)))
                            g.FillRectangle(bar, padX, y + 9f * scale, 3f * scale, h);
                        g.DrawString(rows[i].Key, headFont, accent, padX + 10f * scale, y + 6f * scale);
                    }
                    else
                    {
                        SizeF sz = g.MeasureString(rows[i].Key, keyFont);
                        float chipH = 23f * scale;
                        float chipW = sz.Width + 14f * scale;
                        RectangleF rc = new RectangleF(padX, y + (31f * scale - chipH) / 2f, chipW, chipH);
                        using (GraphicsPath gp = RoundRect(Rectangle.Round(rc), (int)Math.Round(6 * scale)))
                            g.FillPath(chipBg, gp);
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(rows[i].Key, keyFont, white, rc, sf);
                        sf.Alignment = StringAlignment.Near;
                        float tx = padX + keyCol;
                        g.DrawString(rows[i].Desc, descFont, rowBg,
                            new RectangleF(tx, y + 2f * scale, cardW - tx - padX, 27f * scale), sf);
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                autoHide.Dispose();
                if (titleFont != null) titleFont.Dispose();
                if (hintFont != null) hintFont.Dispose();
                if (headFont != null) headFont.Dispose();
                if (keyFont != null) keyFont.Dispose();
                if (descFont != null) descFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // 全局热键 Ctrl+Alt+H（隐藏消息窗口接收 WM_HOTKEY）
    class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action Pressed;
        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_NOREPEAT = 0x4000;
        const uint VK_H = 0x48;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        public bool Registered;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
            Registered = RegisterHotKey(Handle, 1, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_H);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                Action h = Pressed;
                if (h != null) h();
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Registered) { UnregisterHotKey(Handle, 1); Registered = false; }
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    // ImeHud.exe --help：单独预览速查卡片
    class HelpPreviewContext : ApplicationContext
    {
        HelpForm f = new HelpForm();
        public HelpPreviewContext()
        {
            f.VisibleChanged += delegate { if (!f.Visible) ExitThread(); };
            f.ShowHelp(6000);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) f.Dispose();
            base.Dispose(disposing);
        }
    }
}
