using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// 真机窗口测试：自己开一个测试窗口，用独立的皮肤实例套上皮肤，逐项核对。
// 不接触真实的 Claude 窗口，截图也只截测试窗口自身的范围。
static class WindowTest
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; public override string ToString() { return L + "," + T + " " + (R - L) + "x" + (B - T); } }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint k, out byte a, out uint f);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")] static extern uint Dpi0(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);

    static readonly StringBuilder log = new StringBuilder(); static int bad; static Form form; static Control ui; static string exe, outDir; static int me;
    static readonly Color Face = Color.FromArgb(38, 38, 36);
    static void Say(string s) { log.AppendLine(s); Console.WriteLine(s); }
    static void Check(string name, bool ok, string detail) { if (!ok) bad++; Say((ok ? "[通过] " : "[失败] ") + name + (detail == "" ? "" : "  (" + detail + ")")); }
    static void UI(Action a) { ui.Invoke(a); }
    static uint Dpi(IntPtr h) { try { return Dpi0(h); } catch (EntryPointNotFoundException) { return 96; } }
    static RECT Frame(IntPtr h) { RECT r; try { if (DwmGetWindowAttribute(h, 9, out r, 16) == 0 && r.R > r.L) return r; } catch (Exception) { } GetWindowRect(h, out r); return r; }

    static List<IntPtr> Backs()
    {
        // 只统计自检实例的背景窗口；正式实例的不算。
        var l = new List<IntPtr>(); var pids = Skins().Select(p => (uint)p.Id).ToArray();
        EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (pids.Contains(p) && IsWindowVisible(h)) { var s = new StringBuilder(80); GetWindowText(h, s, 80); if (s.ToString() == "Claude Dream Skin Backdrop") l.Add(h); } return true; }, IntPtr.Zero); return l;
    }
    static Process[] Skins()
    {
        return Process.GetProcessesByName("ClaudeDreamSkin").Where(p => { try { return string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }).ToArray();
    }
    static long Wait(Func<bool> f, int ms) { var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { if (f()) return w.ElapsedMilliseconds; Thread.Sleep(10); } return f() ? w.ElapsedMilliseconds : -1; }
    static IntPtr H { get { IntPtr h = IntPtr.Zero; UI(() => h = form.Handle); return h; } }
    static bool Layered(IntPtr h) { return (GetLong(h, -20).ToInt64() & 0x80000) != 0; }
    static string Why = "";
    static bool Aligned(IntPtr h)
    {
        var b = Backs(); if (b.Count != 1) { Why = "背景窗口数 " + b.Count; return false; }
        RECT a = Frame(h), c; GetWindowRect(b[0], out c); int d = new[] { Math.Abs(a.L - c.L), Math.Abs(a.T - c.T), Math.Abs(a.R - c.R), Math.Abs(a.B - c.B) }.Max();
        bool below = GetWindow(h, 2) == b[0]; Why = "窗口 " + a + "，背景 " + c + "，正下方=" + below + "，DPI " + Dpi(h); return d <= 4 && below;
    }
    static void Good(string name) { IntPtr h = H; long t = Wait(() => Aligned(h), 3000); Check(name, t >= 0, Why + (t >= 0 ? "，" + t + " ms" : "")); }
    static void Gone(string name) { long t = Wait(() => Backs().Count == 0, 3000); Check(name, t >= 0, t >= 0 ? t + " ms 内消失" : "仍有背景残留"); }
    static Bitmap Grab(IntPtr h) { var r = Frame(h); var b = new Bitmap(r.R - r.L, r.B - r.T); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, b.Size); return b; }
    static double Tint(Bitmap b) { double s = 0; int n = 0; for (int y = b.Height / 4; y < b.Height * 3 / 4; y += 9) for (int x = b.Width / 2; x < b.Width - 30; x += 9) { var c = b.GetPixel(x, y); s += Math.Abs(c.R - Face.R) + Math.Abs(c.G - Face.G) + Math.Abs(c.B - Face.B); n++; } return s / Math.Max(1, n); }
    static void NewForm(Rectangle r)
    {
        UI(() =>
        {
            form = new Form { Text = "Claude Dream Skin 自动测试（稍后自动关闭）", BackColor = Face, StartPosition = FormStartPosition.Manual, Bounds = r, Icon = SystemIcons.Application, AutoScaleMode = AutoScaleMode.None };
            form.Controls.Add(new Label { Text = "正在自动测试，请勿操作这个窗口\r\nClear text 清晰度示例 0123456789", ForeColor = Color.FromArgb(250, 249, 245), Font = new Font("Microsoft YaHei UI", 13f), AutoSize = true, Location = new Point(320, 40) }); form.Show(); form.Activate();
        });
    }
    static void Start() { Process.Start(new ProcessStartInfo(exe, "--run --test-pid " + me) { UseShellExecute = false }); }
    static void Cmd(string c) { using (var p = Process.Start(new ProcessStartInfo(exe, c + " --test-pid " + me) { UseShellExecute = false })) p.WaitForExit(15000); }
    static Process MainSkin() { return Skins().OrderBy(p => p.StartTime).FirstOrDefault(); }

    static void Run()
    {
        Say("Claude Dream Skin 真机测试 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); Say("系统 " + Environment.OSVersion.Version);
        foreach (var s in Screen.AllScreens) Say("显示器 " + s.Bounds + (s.Primary ? " 主屏" : ""));
        var wa = Screen.PrimaryScreen.WorkingArea; var r0 = new Rectangle(wa.X + 60, wa.Y + 50, Math.Min(1100, wa.Width - 160), Math.Min(720, wa.Height - 130));
        NewForm(r0); Thread.Sleep(600); IntPtr h = H; Start();
        Check("启动后自动套上皮肤", Wait(() => Layered(h) && Aligned(h), 15000) >= 0, Why); Thread.Sleep(900);
        uint k, f; byte al; GetLayeredWindowAttributes(h, out k, out al, out f); Check("窗口透明度已生效", al > 100 && al < 255, "alpha " + al + "/255");
        double on = 0; try { using (var b = Grab(h)) { on = Tint(b); b.Save(Path.Combine(outDir, "test-window.png")); } Check("屏幕上能看到背景透出", on > 6, "平均色差 " + on.ToString("0.0")); } catch (Exception e) { Say("[跳过] 截图: " + e.Message); }

        int worst = 0, over = 0; // 连续拖动
        for (int i = 0; i < 60; i++)
        {
            int n = i; UI(() => form.Location = new Point(r0.X + n * 3, r0.Y + n)); Thread.Sleep(16); var b = Backs(); if (b.Count != 1) { over++; continue; }
            RECT a = Frame(h), c; GetWindowRect(b[0], out c); worst = Math.Max(worst, Math.Abs(a.L - c.L));
        }
        Say("       连续移动时背景最大偏差 " + worst + " px，漏帧 " + over); Good("移动停止后背景对齐");
        for (int i = 0; i < 30; i++) { int n = i; UI(() => form.Size = new Size(r0.Width - n * 8, r0.Height - n * 5)); Thread.Sleep(16); } Good("连续缩放后背景对齐");
        UI(() => form.WindowState = FormWindowState.Maximized); Good("最大化"); UI(() => form.WindowState = FormWindowState.Normal); Good("还原");
        for (int i = 1; i <= 3; i++) { UI(() => form.WindowState = FormWindowState.Minimized); Gone("最小化后无残留 #" + i); UI(() => form.WindowState = FormWindowState.Normal); Good("从最小化恢复 #" + i); }
        UI(() => form.Hide()); Gone("隐藏到托盘后无残留"); UI(() => { form.Show(); form.Activate(); }); Good("重新显示");

        var bk = Backs(); if (bk.Count == 1) { ShowWindow(bk[0], 0); Thread.Sleep(50); Good("背景被外部隐藏后自动补回"); }
        Form other = null; UI(() => { other = new Form { Text = "遮挡测试", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(r0.X + 200, r0.Y + 120, 420, 300) }; other.Show(); other.Activate(); }); Thread.Sleep(400);
        Good("切到其他窗口时仍在正下方"); UI(() => form.Activate()); Good("切回时仍在正下方"); UI(() => other.Close());

        foreach (var s in Screen.AllScreens) { var q = s.WorkingArea; SetWindowPos(h, IntPtr.Zero, q.X + q.Width / 10, q.Y + q.Height / 10, q.Width * 7 / 10, q.Height * 7 / 10, 0x14); Thread.Sleep(500); Good("显示器 " + s.DeviceName.Replace("\\\\.\\", "") + " " + s.Bounds.Width + "x" + s.Bounds.Height); }
        if (Screen.AllScreens.Length > 1) { SetWindowPos(h, IntPtr.Zero, r0.X, r0.Y, r0.Width, r0.Height, 0x14); Good("移回主屏"); } else Say("[未测] 只检测到一台显示器，跨屏移动没有实机测试");

        Cmd("--pause"); Gone("暂停后背景消失"); Check("暂停后恢复原窗口样式", Wait(() => !Layered(h), 3000) >= 0, "");
        Cmd("--resume"); Good("恢复皮肤");
        int before = Skins().Length; Start(); Start(); Thread.Sleep(1800); Check("重复启动不会多开", Skins().Length == before, before + " → " + Skins().Length + " 个进程（主程序+看门狗）");
        var m = MainSkin(); var c0 = m.TotalProcessorTime; Thread.Sleep(5000); m.Refresh(); Say("       空闲 5 秒 CPU " + (m.TotalProcessorTime - c0).TotalMilliseconds.ToString("0") + " ms，内存 " + m.PrivateMemorySize64 / 1048576 + " MB");

        UI(() => form.Close()); Gone("应用关闭后无残留"); Check("应用关闭后皮肤继续待命", Skins().Length == before, "");
        NewForm(r0); h = H; Check("应用重新打开后自动恢复皮肤", Wait(() => Layered(h) && Aligned(h), 6000) >= 0, Why);
        MainSkin().Kill(); Gone("皮肤被强行结束后无残留"); Check("看门狗把窗口还原为不透明", Wait(() => !Layered(h), 6000) >= 0, "");
        Wait(() => Skins().Length == 0, 5000); Start(); Check("之后可以正常再次启动", Wait(() => Layered(h) && Aligned(h), 10000) >= 0, Why);
        Cmd("--restore"); Gone("一键恢复后背景消失"); Check("一键恢复后窗口样式还原", Wait(() => !Layered(h), 3000) >= 0, ""); Check("一键恢复后程序已退出", Wait(() => Skins().Length == 0, 6000) >= 0, "");
        try { UI(() => form.Refresh()); Thread.Sleep(400); using (var b = Grab(h)) Check("恢复后画面与原来一致", Tint(b) < 2, "平均色差 " + Tint(b).ToString("0.0")); } catch (Exception) { }
    }

    [STAThread]
    static int Main(string[] a)
    {
        exe = Path.GetFullPath(a[0]); outDir = Path.GetFullPath(a[1]); me = Process.GetCurrentProcess().Id; Console.OutputEncoding = Encoding.UTF8;
        Application.EnableVisualStyles(); ui = new Control(); IntPtr force = ui.Handle;
        new Thread(() =>
        {
            try { Run(); } catch (Exception e) { bad++; Say("[失败] 测试中断: " + e); }
            finally
            {
                foreach (var p in Skins()) try { p.Kill(); } catch (Exception) { } // 只结束自检实例
                Say(bad == 0 ? "结果: 全部通过" : "结果: " + bad + " 项失败"); File.WriteAllText(Path.Combine(outDir, "window-test.txt"), log.ToString(), new UTF8Encoding(true)); ui.BeginInvoke((Action)Application.Exit);
            }
        }) { IsBackground = true }.Start();
        Application.Run(); return bad == 0 ? 0 : 1;
    }
}
