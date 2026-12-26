using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ClaudeDreamSkin
{
    internal static class Pal
    {
        public static readonly Color Bg = Color.FromArgb(27, 23, 20), Card = Color.FromArgb(38, 33, 29), Line = Color.FromArgb(66, 58, 50), Text = Color.FromArgb(245, 239, 228), Dim = Color.FromArgb(178, 166, 148), Gold = Color.FromArgb(232, 211, 162);
        public static Icon MakeIcon(int s, bool paused)
        {
            using (var b = new Bitmap(s, s)) using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; float c = s / 2f;
                using (var bg = new SolidBrush(Bg)) using (var fg = new SolidBrush(paused ? Dim : Gold)) using (var p = Renderer.Round(0, 0, s - 1, s - 1, s * .24f))
                {
                    g.FillPath(bg, p); var pts = new PointF[8]; // 四芒星
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4 - Math.PI / 2, r = i % 2 == 0 ? s * .38 : s * .12; pts[i] = new PointF((float)(c + r * Math.Cos(a)), (float)(c + r * Math.Sin(a))); }
                    g.FillPolygon(fg, pts);
                }
                return Icon.FromHandle(b.GetHicon());
            }
        }
    }

    internal sealed class Slider : Control
    {
        public readonly Param P; int v; bool drag; float hot; readonly Timer anim = new Timer { Interval = 15 };
        public event Action<Slider> Moved, Released;
        public Slider(Param p) { P = p; TabStop = true; AccessibleName = p.Label; AccessibleRole = AccessibleRole.Slider; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            anim.Tick += delegate { float t = Over ? 1 : 0; hot += (t - hot) * .3f; if (Math.Abs(t - hot) < .02f) { hot = t; anim.Stop(); } Invalidate(); }; }
        bool Over { get { return drag || Focused || ClientRectangle.Contains(PointToClient(MousePosition)); } }
        float K { get { return Font.Height / 16f; } }
        public int Value { get { return v; } set { v = Math.Max(P.Min, Math.Min(P.Max, value)); Invalidate(); } }
        void User(int n) { n = Math.Max(P.Min, Math.Min(P.Max, n)); if (n == v) return; Value = n; if (Moved != null) Moved(this); }
        void At(int x) { float pad = 9 * K; User((int)Math.Round(P.Min + (P.Max - P.Min) * (x - pad) / Math.Max(1, Width - 2 * pad))); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Focus(); drag = true; At(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag) At(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (drag) { drag = false; if (Released != null) Released(this); } anim.Start(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); anim.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); anim.Start(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); anim.Start(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); anim.Start(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Left) User(v - 1); else if (e.KeyCode == Keys.Right) User(v + 1); }
        protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (Released != null && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) Released(this); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float pad = 9 * K, y = Height / 2f, w = Width - 2 * pad, x = pad + w * (v - P.Min) / (P.Max - P.Min), r = (6 + 1.5f * hot) * K, t = 4 * K;
            using (var a = new SolidBrush(Pal.Line)) using (var p = Renderer.Round(pad, y - t / 2, w, t, t / 2)) g.FillPath(a, p);
            using (var a = new SolidBrush(Pal.Gold)) { if (x - pad > t) using (var p = Renderer.Round(pad, y - t / 2, x - pad, t, t / 2)) g.FillPath(a, p); }
            using (var a = new SolidBrush(Color.FromArgb(255, 252, 244))) g.FillEllipse(a, x - r, y - r, 2 * r, 2 * r);
            using (var a = new Pen(Pal.Gold, 1.5f * K)) g.DrawEllipse(a, x - r, y - r, 2 * r, 2 * r);
        }
    }

    internal sealed class SettingsForm : Form
    {
        readonly Store store; readonly App app; readonly ComboBox themes = new ComboBox(); readonly Dictionary<string, Label> vals = new Dictionary<string, Label>(); readonly List<Slider> sliders = new List<Slider>();
        readonly Button pause; readonly CheckBox auto = new CheckBox(), launch = new CheckBox(); readonly Label state = new Label(); bool loading; readonly float k;

        public SettingsForm(App a)
        {
            app = a; store = a.Store; SuspendLayout();
            Text = "Claude Dream Skin 设置"; Icon = Pal.MakeIcon(32, false); BackColor = Pal.Bg; ForeColor = Pal.Text; Font = new Font("Microsoft YaHei UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            // WinForms 的自动缩放在 PerMonitorV2 下会把标签放大两次，所以自己按系统 DPI 换算。
            AutoScaleMode = AutoScaleMode.None; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            ClientSize = new Size((int)(460 * k), (int)(612 * k));
            Add(new Label { Text = "主题", TextAlign = ContentAlignment.MiddleLeft }, 24, 19, 60, 30);
            themes.DropDownStyle = ComboBoxStyle.DropDownList; themes.FlatStyle = FlatStyle.Flat; themes.BackColor = Pal.Card; themes.ForeColor = Pal.Text; Add(themes, 88, 21, 212, 28);
            Add(Btn("更换图片…", delegate { app.ImportImage(this); }), 312, 19, 124, 30);
            // 预设只改两个决定文字对比度的参数，其余保持不变。
            Add(new Label { Text = "清晰度", TextAlign = ContentAlignment.MiddleLeft }, 24, 62, 60, 30);
            Add(Btn("清晰优先", delegate { Preset(15, 65); }), 88, 62, 108, 30); Add(Btn("均衡", delegate { Preset(24, 50); }), 208, 62, 108, 30); Add(Btn("沉浸", delegate { Preset(42, 30); }), 328, 62, 108, 30);
            int y = 108;
            foreach (var p in Param.All)
            {
                Add(new Label { Text = p.Label, TextAlign = ContentAlignment.MiddleLeft }, 24, y, 104, 30);
                var s = new Slider(p); s.Moved += Moved; s.Released += delegate { store.Save(); }; sliders.Add(s); Add(s, 128, y, 246, 30);
                var l = new Label { TextAlign = ContentAlignment.MiddleRight, ForeColor = Pal.Gold }; vals[p.Key] = l; Add(l, 376, y, 60, 30); y += 38;
            }
            Add(new Label { Text = "侧边栏宽度请与 Claude 对齐；窄窗口会自动忽略这一项。", ForeColor = Pal.Dim }, 24, y + 2, 412, 22); y += 32;
            auto.Text = "开机自启动并自动应用皮肤"; launch.Text = "登录时同时打开 Claude（只打开一次）";
            Add(auto, 24, y, 412, 26); Add(launch, 24, y + 28, 412, 26); y += 66;
            Add(pause = Btn("", delegate { app.SetPaused(!store.Paused); }), 24, y, 200, 34);
            Add(Btn("恢复本主题默认参数", delegate { store.ResetTuning(); store.Save(); app.Changed(); }), 236, y, 200, 34);
            state.ForeColor = Pal.Dim; Add(state, 24, y + 44, 412, 22);
            ResumeLayout(false); PerformLayout();
            themes.SelectedIndexChanged += delegate { if (!loading && themes.SelectedIndex >= 0) app.SetTheme(store.Themes[themes.SelectedIndex].Id); };
            auto.CheckedChanged += delegate { if (!loading) app.SetAutostart(auto.Checked); };
            launch.CheckedChanged += delegate { if (!loading) { store.LaunchClaude = launch.Checked; store.Save(); app.Changed(); } };
            LoadValues(); ActiveControl = pause;
        }
        void Add(Control c, int x, int y, int w, int h) { c.SetBounds((int)(x * k), (int)(y * k), (int)(w * k), (int)(h * k)); Controls.Add(c); }
        static Button Btn(string t, EventHandler h)
        {
            var b = new Button { Text = t, FlatStyle = FlatStyle.Flat, BackColor = Pal.Card, ForeColor = Pal.Text, UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Pal.Line; b.FlatAppearance.MouseOverBackColor = Color.FromArgb(58, 50, 42); b.FlatAppearance.MouseDownBackColor = Color.FromArgb(74, 64, 52); b.Click += h; return b;
        }
        void Preset(int glass, int chat) { store.Set("glass", glass); store.Set("chatOpacity", chat); store.Save(); app.Changed(); }
        void Moved(Slider s) { store.Set(s.P.Key, s.Value); vals[s.P.Key].Text = s.Value + s.P.Unit; app.Engine.Refresh(); }
        public void LoadValues()
        {
            loading = true;
            themes.Items.Clear(); foreach (var t in store.Themes) themes.Items.Add(t.Name);
            themes.SelectedIndex = store.Themes.IndexOf(store.Current);
            foreach (var s in sliders) { s.Value = store.Get(s.P.Key); vals[s.P.Key].Text = s.Value + s.P.Unit; }
            auto.Checked = Program.AutostartOn(); launch.Checked = store.LaunchClaude; pause.Text = store.Paused ? "恢复皮肤" : "暂停皮肤（恢复默认外观）";
            state.Text = store.Paused ? "皮肤已暂停，Claude 为默认外观。" : app.Engine.Count > 0 ? "皮肤正在运行。" : "正在等待 Claude 窗口。";
            loading = false;
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { store.Save(); if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } base.OnFormClosing(e); }
    }

    internal sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Pal.Card; } }
        public override Color ImageMarginGradientBegin { get { return Pal.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Pal.Card; } }
        public override Color ImageMarginGradientEnd { get { return Pal.Card; } }
        public override Color MenuItemSelected { get { return Color.FromArgb(62, 54, 45); } }
        public override Color MenuItemBorder { get { return Pal.Line; } }
        public override Color MenuBorder { get { return Pal.Line; } }
        public override Color SeparatorDark { get { return Pal.Line; } }
        public override Color SeparatorLight { get { return Pal.Card; } }
        public override Color CheckBackground { get { return Color.FromArgb(92, 80, 58); } }
        public override Color CheckSelectedBackground { get { return Color.FromArgb(112, 98, 70); } }
    }
}
