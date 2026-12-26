using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ClaudeDreamSkin
{
    // 紧贴在 Claude 窗口正后方的背景窗口：不抢焦点、不进任务栏、鼠标穿透。
    internal sealed class Backdrop : NativeWindow, IDisposable
    {
        public Backdrop()
        {
            CreateHandle(new CreateParams { Caption = "Claude Dream Skin Backdrop", Style = unchecked((int)0x80000000), Width = 1, Height = 1,
                ExStyle = (int)(Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE) });
        }
        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
        const uint Place = Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
        // 放到 target 正下方。先排好层级再显示；若系统没有照做，绝不让背景盖住 Claude。
        public void PutBelow(IntPtr target, int x, int y)
        {
            Native.SetWindowPos(Handle, target, x, y, 0, 0, Place);
            if (Covers(target)) { Native.SetWindowPos(Handle, new IntPtr(1), x, y, 0, 0, Place); Native.SetWindowPos(Handle, target, x, y, 0, 0, Place); }
            if (Covers(target)) { Hide(); throw new InvalidOperationException("无法把背景放到 Claude 窗口后面"); }
            if (!Native.IsWindowVisible(Handle)) Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Place | Native.SWP_NOMOVE | 4 | Native.SWP_SHOWWINDOW);
            if (Covers(target)) { Native.SetWindowPos(Handle, new IntPtr(1), x, y, 0, 0, Place); if (Covers(target)) { Hide(); throw new InvalidOperationException("无法把背景放到 Claude 窗口后面"); } }
        }
        public void Hide() { Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Place | Native.SWP_NOMOVE | 4 | Native.SWP_HIDEWINDOW); }
        bool Covers(IntPtr target)
        {
            IntPtr h = Handle; for (int i = 0; i < 4000 && h != IntPtr.Zero; i++) { h = Native.GetWindow(h, Native.GW_HWNDNEXT); if (h == target) return true; }
            return false;
        }
        public bool Draw(Bitmap b, int x, int y)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                bmp = b.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, bmp);
                var pos = new Native.POINT(x, y); var size = new Native.SIZE(b.Width, b.Height); var zero = new Native.POINT(0, 0);
                var bf = new Native.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
                return Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref zero, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(mem, old); if (bmp != IntPtr.Zero) Native.DeleteObject(bmp);
                Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    internal sealed class Skinned
    {
        public IntPtr H; public uint Pid; public bool HadLayered, HadAlpha; public byte OldAlpha = 255; public uint OldKey, OldFlags;
        public Backdrop Back; public Bitmap Last; public int X, Y, W, HH, Rim, Reapplied; public float Dpi; public bool Dirty = true, Shown, Applied;
    }

    internal sealed class Engine : IDisposable
    {
        readonly Store store; readonly Dictionary<IntPtr, Skinned> wins = new Dictionary<IntPtr, Skinned>();
        readonly HashSet<IntPtr> failed = new HashSet<IntPtr>(); readonly Dictionary<uint, bool> pids = new Dictionary<uint, bool>();
        readonly Dictionary<uint, IntPtr[]> hooks = new Dictionary<uint, IntPtr[]>(); IntPtr fgHook;
        readonly Timer scan = new Timer { Interval = 1000 }, settle = new Timer { Interval = 110 }, pulse = new Timer { Interval = 100 };
        readonly Native.WinEventProc cb; Bitmap source; string sourceKey; int ticks; string lastStatus; bool closing;
        public event Action<string> Problem;
        public int Count { get { return wins.Count; } }

        public Engine(Store s)
        {
            store = s; cb = OnEvent;
            fgHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, cb, 0, 0, 0);
            scan.Tick += delegate { Scan(); };
            // 事件可能丢失（例如 Claude 被强行结束），所以再用极轻的轮询兜底，避免背景残留。
            pulse.Tick += delegate { Pulse(); };
            settle.Tick += delegate { settle.Stop(); foreach (var w in wins.Values.ToArray()) if (w.Dirty) Guard(w, () => Sync(w, true)); Status(); };
        }
        public void Start() { Scan(); scan.Start(); pulse.Start(); }

        static bool Showable(IntPtr h) { return Native.IsWindowVisible(h) && !Native.IsIconic(h) && !Native.Cloaked(h); }
        void Pulse()
        {
            if (closing || wins.Count == 0) return;
            foreach (var w in wins.Values.ToArray())
            {
                if (!Native.IsWindow(w.H)) { Forget(w.H); Status(); continue; }
                bool show = Showable(w.H); if (show != w.Shown) { Guard(w, () => Sync(w, false)); continue; }
                if (!show) continue;
                // 背景被其他工具隐藏或最小化时立即补回，否则会透出桌面。
                if (Native.IsIconic(w.Back.Handle)) Native.ShowWindow(w.Back.Handle, 4);
                if (!Native.IsWindowVisible(w.Back.Handle)) { Guard(w, () => Sync(w, false)); continue; }
                var r = Native.Frame(w.H);
                if (r.L - w.Rim != w.X || r.T - w.Rim != w.Y || r.W + 2 * w.Rim != w.W || r.H + 2 * w.Rim != w.HH || Native.GetWindow(w.H, Native.GW_HWNDNEXT) != w.Back.Handle) Guard(w, () => Sync(w, false));
            }
        }

        bool IsClaude(uint pid)
        {
            bool v; if (pids.TryGetValue(pid, out v)) return v;
            return pids[pid] = TestPid != 0 ? TestPid == pid : string.Equals(Native.PackageFamily(pid), store.Family, StringComparison.OrdinalIgnoreCase);
        }
        public static uint TestPid; // 自检实例只处理测试窗口，不碰真实的 Claude

        bool Eligible(IntPtr h, out uint pid)
        {
            pid = 0; if (!Native.IsWindowVisible(h) || Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return false;
            if ((Native.GetWindowLongPtr(h, Native.GWL_STYLE).ToInt64() & Native.WS_THICKFRAME) == 0 || (Native.ExStyle(h) & Native.WS_EX_TOOLWINDOW) != 0) return false;
            Native.GetWindowThreadProcessId(h, out pid); if (!IsClaude(pid)) return false;
            if (TestPid != pid && Native.ClassName(h) != "Chrome_WidgetWin_1") return false;
            if (Native.IsIconic(h)) return true;
            var r = Native.Frame(h); float d = Native.Scale(h); return r.W >= 480 * d && r.H >= 360 * d;
        }

        void Scan()
        {
            if (closing) return;
            if (++ticks % 10 == 0) pids.Clear(); // 进程号会被复用，定期重新识别
            foreach (var h in wins.Keys.Where(x => !Native.IsWindow(x)).ToArray()) Forget(h);
            failed.RemoveWhere(x => !Native.IsWindow(x));
            if (!store.Paused && store.Current != null)
            {
                var found = new List<KeyValuePair<IntPtr, uint>>();
                Native.EnumWindows((h, l) => { uint p; if (!wins.ContainsKey(h) && !failed.Contains(h) && Eligible(h, out p)) found.Add(new KeyValuePair<IntPtr, uint>(h, p)); return true; }, IntPtr.Zero);
                foreach (var f in found) Attach(f.Key, f.Value);
                foreach (var w in wins.Values.ToArray()) Guard(w, () => { Sync(w, true); Verify(w); });
            }
            foreach (var p in hooks.Keys.Where(p => !wins.Values.Any(w => w.Pid == p)).ToArray()) { foreach (var k in hooks[p]) Native.UnhookWinEvent(k); hooks.Remove(p); }
            Status();
        }

        void Attach(IntPtr h, uint pid)
        {
            var w = new Skinned { H = h, Pid = pid }; w.HadLayered = (Native.ExStyle(h) & Native.WS_EX_LAYERED) != 0;
            if (w.HadLayered) w.HadAlpha = Native.GetLayeredWindowAttributes(h, out w.OldKey, out w.OldAlpha, out w.OldFlags);
            wins[h] = w; w.Back = new Backdrop();
            if (!hooks.ContainsKey(pid)) hooks[pid] = new[] {
                Native.SetWinEventHook(Native.EVENT_OBJECT_DESTROY, Native.EVENT_OBJECT_UNCLOAKED, IntPtr.Zero, cb, pid, 0, 0),
                Native.SetWinEventHook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, cb, pid, 0, 0) };
            SaveState();
            // 先画好背景再调透明度；任何一步失败都会回到官方外观。
            Guard(w, () => { Sync(w, true); ApplyAlpha(w); });
            if (wins.ContainsKey(h)) store.Log("已应用皮肤到 Claude 窗口 " + w.W + "x" + w.HH);
        }

        byte Alpha { get { return (byte)Math.Round(255 * (1 - store.Get("glass") / 100.0)); } }
        void ApplyAlpha(Skinned w)
        {
            long ex = Native.ExStyle(w.H);
            w.Applied = true;
            if ((ex & Native.WS_EX_LAYERED) == 0) Native.SetWindowLongPtr(w.H, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_LAYERED));
            if (!Native.SetLayeredWindowAttributes(w.H, 0, Alpha, Native.LWA_ALPHA)) throw new InvalidOperationException("系统拒绝设置窗口透明度，错误码 " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        }
        void Verify(Skinned w)
        {
            uint k, f; byte a; bool ok = (Native.ExStyle(w.H) & Native.WS_EX_LAYERED) != 0 && Native.GetLayeredWindowAttributes(w.H, out k, out a, out f) && a == Alpha;
            if (ok) return;
            if (++w.Reapplied > 3) throw new InvalidOperationException("Claude 反复重置窗口样式，已停止尝试");
            ApplyAlpha(w);
        }

        public static void RestoreWindow(IntPtr h, bool hadLayered, bool hadAlpha, uint key, byte alpha, uint flags)
        {
            if (!Native.IsWindow(h)) return;
            if (hadLayered) { if (hadAlpha) Native.SetLayeredWindowAttributes(h, key, alpha, flags); return; }
            Native.SetLayeredWindowAttributes(h, 0, 255, Native.LWA_ALPHA);
            Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(Native.ExStyle(h) & ~Native.WS_EX_LAYERED));
            Native.RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x1 | 0x4 | 0x80 | 0x400);
        }
        void Forget(IntPtr h)
        {
            Skinned w; if (!wins.TryGetValue(h, out w)) return; wins.Remove(h);
            if (w.Applied) RestoreWindow(h, w.HadLayered, w.HadAlpha, w.OldKey, w.OldAlpha, w.OldFlags);
            w.Back.Dispose(); if (w.Last != null) w.Last.Dispose(); SaveState();
        }
        public void DetachAll() { settle.Stop(); foreach (var h in wins.Keys.ToArray()) Forget(h); Status(); }

        void Guard(Skinned w, Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                store.Log("已对该窗口停用皮肤: " + e.GetType().Name + " " + e.Message);
                failed.Add(w.H); try { Forget(w.H); } catch (Exception x) { store.Log("恢复窗口时出错: " + x.Message); }
                if (Problem != null) Problem("皮肤未能应用，Claude 已保持默认外观。\n" + e.Message);
            }
        }

        // full=false 时只做廉价的拉伸，保证拖动缩放跟手；停下后再精细重绘。
        void Sync(Skinned w, bool full)
        {
            if (!Native.IsWindow(w.H)) return;
            bool show = Showable(w.H);
            if (!show) { if (w.Shown) { w.Back.Hide(); w.Shown = false; } return; }
            var r = Native.Frame(w.H); if (r.W < 50 || r.H < 50) return;
            float dpi = Native.Scale(w.H); bool max = Native.IsZoomed(w.H);
            int rim = max ? 0 : Math.Max(1, (int)Math.Round(dpi)), bw = r.W + 2 * rim, bh = r.H + 2 * rim, x = r.L - rim, y = r.T - rim;
            bool changed = bw != w.W || bh != w.HH || rim != w.Rim || dpi != w.Dpi;
            if (changed || w.Dirty)
            {
                if (full || w.Last == null)
                {
                    var b = Renderer.Render(Source(), store.Current, Look.From(store), bw, bh, dpi, rim, Environment.OSVersion.Version.Build >= 22000 ? 8 * dpi : 0);
                    if (w.Last != null) w.Last.Dispose(); w.Last = b; w.Dirty = false;
                    if (!w.Back.Draw(b, x, y)) throw new InvalidOperationException("背景窗口绘制失败");
                }
                else
                {
                    w.Dirty = true; settle.Stop(); settle.Start();
                    if (changed) using (var t = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                        {
                            using (var g = Graphics.FromImage(t)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy; g.DrawImage(w.Last, 0, 0, bw, bh); }
                            w.Back.Draw(t, x, y);
                        }
                }
                w.W = bw; w.HH = bh; w.Rim = rim; w.Dpi = dpi;
            }
            // 固定在 Claude 正下方，不激活、不改变 Claude 自己的层级。
            w.Back.PutBelow(w.H, x, y); w.X = x; w.Y = y; w.Shown = true;
        }

        void OnEvent(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
        {
            if (closing || idObject != 0) return; Skinned w; if (!wins.TryGetValue(h, out w)) return;
            if (ev == Native.EVENT_OBJECT_DESTROY) { if (!Native.IsWindow(h)) Forget(h); return; }
            // 最小化动画一开始就撤下背景，不等窗口真正变成图标。
            if (ev == Native.EVENT_SYSTEM_MINIMIZESTART) { w.Back.Hide(); w.Shown = false; return; }
            if (ev == Native.EVENT_SYSTEM_FOREGROUND || ev == Native.EVENT_SYSTEM_MINIMIZEEND || ev == Native.EVENT_OBJECT_SHOW || ev == Native.EVENT_OBJECT_HIDE || ev == Native.EVENT_OBJECT_REORDER
                || ev == Native.EVENT_OBJECT_LOCATIONCHANGE || ev == Native.EVENT_OBJECT_CLOAKED || ev == Native.EVENT_OBJECT_UNCLOAKED) Guard(w, () => Sync(w, false));
        }

        Bitmap Source()
        {
            var t = store.Current; if (t == null) throw new InvalidOperationException("没有可用的主题");
            if (source == null || sourceKey != t.ImagePath) { var b = Renderer.LoadImage(t.ImagePath); if (source != null) source.Dispose(); source = b; sourceKey = t.ImagePath; }
            return source;
        }
        // 设置变化后调用。
        public void Refresh()
        {
            failed.Clear();
            if (store.Paused) { DetachAll(); return; }
            foreach (var w in wins.Values.ToArray()) { w.Dirty = true; w.Reapplied = 0; Guard(w, () => ApplyAlpha(w)); }
            if (wins.Count == 0) Scan(); else if (!settle.Enabled) settle.Start();
        }

        void SaveState()
        {
            var l = wins.Values.Select(w => (object)new Dictionary<string, object> { { "hwnd", w.H.ToInt64() }, { "pid", (long)w.Pid }, { "hadLayered", w.HadLayered }, { "hadAlpha", w.HadAlpha }, { "alpha", (int)w.OldAlpha }, { "key", (long)w.OldKey }, { "flags", (long)w.OldFlags } }).ToArray();
            try { Json.Write(store.StatePath, new Dictionary<string, object> { { "windows", l } }); } catch (Exception e) { store.Log("保存状态失败: " + e.Message); }
        }
        // 上次异常退出后遗留的透明窗口，由看门狗或下一次启动恢复。
        public static int RestoreStale(Store s)
        {
            int n = 0; if (!File.Exists(s.StatePath)) return 0;
            try
            {
                object o; if (Json.Read(s.StatePath).TryGetValue("windows", out o) && o is object[])
                    foreach (var m in ((object[])o).OfType<Dictionary<string, object>>())
                    {
                        var h = new IntPtr(Convert.ToInt64(m["hwnd"])); uint pid; Native.GetWindowThreadProcessId(h, out pid);
                        if (pid == 0 || pid != Convert.ToUInt32(m["pid"])) continue;
                        if (TestPid != 0 ? TestPid != pid : !string.Equals(Native.PackageFamily(pid), s.Family, StringComparison.OrdinalIgnoreCase)) continue;
                        RestoreWindow(h, (bool)m["hadLayered"], (bool)m["hadAlpha"], Convert.ToUInt32(m["key"]), Convert.ToByte(m["alpha"]), Convert.ToUInt32(m["flags"])); n++;
                    }
                File.Delete(s.StatePath);
            }
            catch (Exception e) { s.Log("恢复遗留窗口失败: " + e.Message); }
            return n;
        }

        void Status()
        {
            var l = new List<object>();
            foreach (var w in wins.Values)
            {
                uint k, f; byte a; bool g = Native.GetLayeredWindowAttributes(w.H, out k, out a, out f);
                l.Add(new Dictionary<string, object> { { "width", w.W - 2 * w.Rim }, { "height", w.HH - 2 * w.Rim }, { "scale", Math.Round(w.Dpi, 2) }, { "maximized", Native.IsZoomed(w.H) }, { "shown", w.Shown },
                    { "alphaWanted", (int)Alpha }, { "alphaActual", g ? (int)a : -1 }, { "backdropDirectlyBelow", Native.GetWindow(w.H, Native.GW_HWNDNEXT) == w.Back.Handle } });
            }
            var m = new Dictionary<string, object> { { "version", Program.Version }, { "pid", System.Diagnostics.Process.GetCurrentProcess().Id }, { "running", !closing }, { "paused", store.Paused },
                { "theme", store.Current == null ? "" : store.Current.Id }, { "autostart", Program.AutostartOn() }, { "failedWindows", failed.Count }, { "windows", l } };
            string s = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(m); if (s == lastStatus) return; lastStatus = s;
            m["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            try { Json.Write(Path.Combine(store.Root, "status.json"), m); } catch (Exception) { }
        }
        public void Dispose()
        {
            if (closing) return; closing = true; scan.Stop(); pulse.Stop(); DetachAll();
            foreach (var a in hooks.Values) foreach (var k in a) Native.UnhookWinEvent(k); hooks.Clear();
            if (fgHook != IntPtr.Zero) Native.UnhookWinEvent(fgHook);
            try { File.Delete(store.StatePath); } catch (Exception) { }
            if (source != null) source.Dispose();
        }
    }
}
