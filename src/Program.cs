using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Claude Dream Skin")]
[assembly: System.Reflection.AssemblyProduct("Claude Dream Skin")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace ClaudeDreamSkin
{
    internal sealed class App : ApplicationContext
    {
        public readonly Store Store; public readonly Engine Engine; readonly NotifyIcon tray = new NotifyIcon(); readonly ContextMenuStrip menu = new ContextMenuStrip(); SettingsForm form; readonly Control ui = new Control();

        public App(Store s, bool autostart)
        {
            Store = s; IntPtr force = ui.Handle; Engine = new Engine(s);
            Engine.Problem += m => { tray.ShowBalloonTip(6000, "Claude Dream Skin", m, ToolTipIcon.Warning); };
            menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false }; menu.ForeColor = Pal.Text; menu.Font = new Font("Microsoft YaHei UI", 9f);
            menu.Opening += delegate { BuildMenu(); }; BuildMenu();
            tray.ContextMenuStrip = menu; tray.DoubleClick += delegate { ShowSettings(); }; UpdateTray(); tray.Visible = true;
            foreach (var n in new[] { "show", "exit", "pause", "resume" }) Listen(n);
            Engine.Start();
            // 每次登录最多打开一次；失败也不重试。
            if (autostart && s.LaunchClaude && Engine.Count == 0) OpenClaude();
        }
        void Listen(string name)
        {
            var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Program.EventName(name));
            var t = new Thread(() => { while (true) { ev.WaitOne(); try { ui.BeginInvoke((Action)(() => Command(name))); } catch (InvalidOperationException) { return; } } }) { IsBackground = true }; t.Start();
        }
        void Command(string n) { if (n == "show") ShowSettings(); else if (n == "exit") Quit(); else SetPaused(n == "pause"); }

        ToolStripMenuItem Item(string t, Action a, bool check = false) { var i = new ToolStripMenuItem(t) { Checked = check, ForeColor = Pal.Text }; if (a != null) i.Click += delegate { a(); }; return i; }
        void BuildMenu()
        {
            menu.Items.Clear();
            menu.Items.Add(Item("打开设置…", ShowSettings));
            menu.Items.Add(Item(Store.Paused ? "恢复皮肤" : "暂停皮肤（恢复默认外观）", () => SetPaused(!Store.Paused)));
            menu.Items.Add(new ToolStripSeparator());
            var th = Item("切换主题", null); foreach (var t in Store.Themes) { string id = t.Id; th.DropDownItems.Add(Item(t.Name, () => SetTheme(id), t == Store.Current)); }
            menu.Items.Add(th);
            menu.Items.Add(Item("更换背景图片…", () => ImportImage(null)));
            menu.Items.Add(Item("恢复本主题默认参数", () => { Store.ResetTuning(); Store.Save(); Changed(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("开机自启动", () => SetAutostart(!Program.AutostartOn()), Program.AutostartOn()));
            menu.Items.Add(Item("打开 Claude", OpenClaude));
            menu.Items.Add(Item("打开主题文件夹", () => Process.Start("explorer.exe", "\"" + Path.Combine(Store.Root, "themes") + "\"")));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("退出并恢复默认外观", Quit));
        }
        void UpdateTray() { var old = tray.Icon; tray.Icon = Pal.MakeIcon(32, Store.Paused); if (old != null) old.Dispose(); tray.Text = "Claude Dream Skin" + (Store.Paused ? "（已暂停）" : Store.Current == null ? "（没有主题）" : " · " + Cut(Store.Current.Name)); }
        static string Cut(string s) { return s.Length > 30 ? s.Substring(0, 30) + "…" : s; }
        public void Changed() { UpdateTray(); Engine.Refresh(); if (form != null) form.LoadValues(); }
        public void SetPaused(bool p) { Store.Paused = p; Store.Save(); Store.Log(p ? "已暂停" : "已恢复"); Changed(); }
        public void SetTheme(string id) { Store.ThemeId = id; Store.Save(); Changed(); }
        public void SetAutostart(bool on) { try { Program.SetAutostart(on); } catch (Exception e) { MessageBox.Show("无法修改开机自启动：" + e.Message, "Claude Dream Skin"); } Changed(); }
        public void ShowSettings() { if (form == null) form = new SettingsForm(this); form.LoadValues(); form.Show(); if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal; form.Activate(); }
        public void ImportImage(IWin32Window owner)
        {
            using (var d = new OpenFileDialog { Title = "选择背景图片", Filter = "图片|*.jpg;*.jpeg;*.png;*.bmp" })
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return;
                try { Store.Import(d.FileName); Changed(); } catch (Exception e) { MessageBox.Show("这张图片无法使用：" + e.Message, "Claude Dream Skin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
        void OpenClaude() { try { Process.Start("explorer.exe", "shell:AppsFolder\\" + Store.Family + "!Claude"); } catch (Exception e) { Store.Log("打开 Claude 失败: " + e.Message); } }
        public void Quit() { Store.Save(); Cleanup(); ExitThread(); }
        public void Cleanup() { Engine.Dispose(); tray.Visible = false; }
    }

    internal static class Program
    {
        public const string Version = "1.0.0"; const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "ClaudeDreamSkin";
        public static string Instance = ""; // 自检实例使用独立名称，与正式实例互不影响
        public static string EventName(string n) { return "Local\\ClaudeDreamSkin" + Instance + "." + n; }
        public static bool AutostartOn() { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; }
        public static void SetAutostart(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --autostart"); else k.DeleteValue(RunName, false);
        }
        static bool Signal(string n) { try { using (var e = EventWaitHandle.OpenExisting(EventName(n))) return e.Set(); } catch (WaitHandleCannotBeOpenedException) { return false; } }

        [STAThread]
        static int Main(string[] a)
        {
            // exe 位于 <安装目录>\app\ 下，数据在其上一级。
            string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), ".."));
            string cmd = a.Length > 0 ? a[0] : "";
            int tp = Array.IndexOf(a, "--test-pid"); if (tp >= 0) { Engine.TestPid = uint.Parse(a[tp + 1]); Instance = "Test"; }
            if (cmd == "--autostart-on") { SetAutostart(true); return 0; }
            if (cmd == "--autostart-off") { SetAutostart(false); return 0; }
            if (cmd == "--pause" || cmd == "--resume" || cmd == "--exit") { if (Signal(cmd.Substring(2))) return 0; if (cmd != "--exit") return 2; Engine.RestoreStale(new Store(root)); return 0; }
            if (cmd == "--restore") { Signal("exit"); using (var m = new Mutex(false, EventName("Main"))) { try { if (m.WaitOne(8000)) m.ReleaseMutex(); } catch (AbandonedMutexException) { } } Engine.RestoreStale(new Store(root)); return 0; }
            if (cmd == "--watchdog")
            {
                // 主程序被强行结束时，把 Claude 窗口恢复成不透明。只恢复，不重启任何程序。
                try { using (var p = Process.GetProcessById(int.Parse(a[1]))) p.WaitForExit(); } catch (ArgumentException) { }
                Engine.RestoreStale(new Store(root)); return 0;
            }
            bool mine; using (var mutex = new Mutex(true, EventName("Main"), out mine))
            {
                if (!mine) { try { mine = mutex.WaitOne(0); } catch (AbandonedMutexException) { mine = true; } }
                if (!mine) { if (cmd != "--autostart") Signal("show"); return 0; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var store = new Store(root); App app = null;
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => { store.Log("异常退出: " + e.Exception); if (app != null) app.Cleanup(); Application.ExitThread(); };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => store.Log("未处理异常: " + e.ExceptionObject);
                try
                {
                    Engine.RestoreStale(store);
                    string wargs = "--watchdog " + Process.GetCurrentProcess().Id + (tp >= 0 ? " --test-pid " + Engine.TestPid : "");
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, wargs) { UseShellExecute = false }); } catch (Exception e) { store.Log("看门狗未启动: " + e.Message); }
                    store.Log("启动 " + Version + (cmd == "--autostart" ? "（开机自启动）" : ""));
                    app = new App(store, cmd == "--autostart");
                    if (cmd == "--settings") app.ShowSettings();
                    Application.Run(app); store.Log("已退出"); return 0;
                }
                catch (Exception e) { store.Log("启动失败: " + e); return 1; }
                finally { if (app != null) app.Cleanup(); try { mutex.ReleaseMutex(); } catch (ApplicationException) { } }
            }
        }
    }
}
