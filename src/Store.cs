using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace ClaudeDreamSkin
{
    internal static class Json
    {
        public static Dictionary<string, object> Read(string path)
        {
            var o = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
            if (o == null) throw new InvalidDataException("不是有效的 JSON 对象: " + path);
            return o;
        }
        public static void Write(string path, object o)
        {
            var sb = new StringBuilder(); Emit(sb, o, 0); sb.Append("\r\n");
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) { File.Copy(tmp, path, true); File.Delete(tmp); } else File.Move(tmp, path);
        }
        static void Emit(StringBuilder sb, object o, int d)
        {
            var map = o as IDictionary<string, object>;
            if (map != null)
            {
                sb.Append("{"); int i = 0;
                foreach (var kv in map)
                {
                    sb.Append(i++ > 0 ? ",\r\n" : "\r\n").Append(' ', d * 2 + 2).Append(new JavaScriptSerializer().Serialize(kv.Key)).Append(": ");
                    Emit(sb, kv.Value, d + 1);
                }
                if (i > 0) sb.Append("\r\n").Append(' ', d * 2);
                sb.Append("}"); return;
            }
            var list = o as System.Collections.IList;
            if (list != null && !(o is string))
            {
                sb.Append("["); for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(", "); Emit(sb, list[i], d + 1); }
                sb.Append("]"); return;
            }
            sb.Append(new JavaScriptSerializer().Serialize(o));
        }
        public static double Num(Dictionary<string, object> m, string k, double def, double lo, double hi)
        {
            object v; if (m == null || !m.TryGetValue(k, out v) || v == null) return def;
            try { double x = Convert.ToDouble(v, CultureInfo.InvariantCulture); return double.IsNaN(x) ? def : Math.Max(lo, Math.Min(hi, x)); } catch (Exception) { return def; }
        }
        public static string Str(Dictionary<string, object> m, string k, string def) { object v; return m != null && m.TryGetValue(k, out v) && v is string ? (string)v : def; }
        public static bool Bool(Dictionary<string, object> m, string k, bool def) { object v; return m != null && m.TryGetValue(k, out v) && v is bool ? (bool)v : def; }
        public static Dictionary<string, object> Map(Dictionary<string, object> m, string k) { object v; return m != null && m.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
    }

    internal sealed class Param
    {
        public string Key, Label, Unit; public int Min, Max, Def;
        public Param(string k, string l, string u, int min, int max, int def) { Key = k; Label = l; Unit = u; Min = min; Max = max; Def = def; }
        public static readonly Param[] All = {
            new Param("glass", "界面通透度", "%", 0, 80, 24),
            new Param("brightness", "背景亮度", "%", 30, 160, 100),
            new Param("imageOpacity", "背景不透明度", "%", 0, 100, 100),
            new Param("blur", "背景模糊", " px", 0, 40, 0),
            new Param("sidebarOpacity", "侧边栏遮罩", "%", 0, 100, 62),
            new Param("chatOpacity", "聊天区遮罩", "%", 0, 100, 50),
            new Param("sidebarWidth", "侧边栏宽度", " px", 0, 480, 288),
            new Param("shiftX", "画面水平位置", "%", 0, 100, 72)
        };
    }

    internal sealed class Theme
    {
        public string Id, Name, Dir, Image; public Color Accent, Base;
        public double FocusX, FocusY, TargetY;
        public Dictionary<string, int> Defaults = new Dictionary<string, int>();
        public string ImagePath { get { return Path.Combine(Dir, Image); } }

        public static Theme Load(string dir)
        {
            var m = Json.Read(Path.Combine(dir, "theme.json"));
            var t = new Theme();
            t.Dir = dir; t.Id = Path.GetFileName(dir);
            t.Name = Json.Str(m, "name", t.Id);
            // 图片必须在主题目录内，不接受路径。
            t.Image = Path.GetFileName(Json.Str(m, "image", "background.jpg"));
            t.Accent = Col(Json.Str(m, "accent", ""), Color.FromArgb(232, 211, 162));
            t.Base = Col(Json.Str(m, "base", ""), Color.FromArgb(21, 17, 14));
            t.FocusX = Json.Num(m, "focusX", .5, 0, 1); t.FocusY = Json.Num(m, "focusY", .5, 0, 1);
            t.TargetY = Json.Num(m, "targetY", .5, 0, 1);
            var tune = Json.Map(m, "tuning");
            foreach (var p in Param.All)
                t.Defaults[p.Key] = p.Key == "shiftX" ? (int)Math.Round(100 * Json.Num(m, "targetX", .5, 0, 1)) : (int)Json.Num(tune, p.Key, p.Def, p.Min, p.Max);
            if (!File.Exists(t.ImagePath)) throw new FileNotFoundException("主题图片不存在", t.ImagePath);
            return t;
        }
        static Color Col(string s, Color d) { try { return s.StartsWith("#") && s.Length == 7 ? ColorTranslator.FromHtml(s) : d; } catch (Exception) { return d; } }
    }

    internal sealed class Store
    {
        public readonly string Root; public string ThemeId = "phoebe"; public bool Paused, LaunchClaude; public string Family = "Claude_pzs8sxrjxfjjc";
        readonly Dictionary<string, Dictionary<string, int>> tuning = new Dictionary<string, Dictionary<string, int>>();
        public List<Theme> Themes = new List<Theme>();

        public Store(string root) { Root = root; Directory.CreateDirectory(Path.Combine(root, "logs")); Load(); }
        string ConfigPath { get { return Path.Combine(Root, "config.json"); } }
        public string StatePath { get { return Path.Combine(Root, "state.json"); } }

        void Load()
        {
            if (File.Exists(ConfigPath))
            {
                try
                {
                    var m = Json.Read(ConfigPath);
                    ThemeId = Json.Str(m, "theme", ThemeId); Paused = Json.Bool(m, "paused", false);
                    LaunchClaude = Json.Bool(m, "launchClaudeOnLogin", false); Family = Json.Str(m, "packageFamily", Family);
                    var t = Json.Map(m, "tuning");
                    if (t != null) foreach (var id in t.Keys)
                        {
                            var src = t[id] as Dictionary<string, object>; if (src == null) continue;
                            var d = new Dictionary<string, int>();
                            foreach (var p in Param.All) if (src.ContainsKey(p.Key)) d[p.Key] = (int)Json.Num(src, p.Key, p.Def, p.Min, p.Max);
                            tuning[id] = d;
                        }
                }
                catch (Exception e)
                {
                    Log("配置损坏，已备份并改用默认值: " + e.Message);
                    try { File.Copy(ConfigPath, ConfigPath + ".bad", true); } catch (Exception) { }
                }
            }
            Reload();
        }
        public void Reload()
        {
            Themes.Clear(); string dir = Path.Combine(Root, "themes");
            if (Directory.Exists(dir)) foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.Ordinal))
                    try { Themes.Add(Theme.Load(d)); } catch (Exception e) { Log("跳过主题 " + Path.GetFileName(d) + ": " + e.Message); }
        }
        public Theme Current { get { return Themes.FirstOrDefault(t => t.Id == ThemeId) ?? Themes.FirstOrDefault(); } }
        public int Get(string key)
        {
            var t = Current; if (t == null) return Param.All.First(p => p.Key == key).Def;
            Dictionary<string, int> d; int v; return tuning.TryGetValue(t.Id, out d) && d.TryGetValue(key, out v) ? v : t.Defaults[key];
        }
        public void Set(string key, int v)
        {
            var t = Current; if (t == null) return; Dictionary<string, int> d;
            if (!tuning.TryGetValue(t.Id, out d)) tuning[t.Id] = d = new Dictionary<string, int>(); d[key] = v;
        }
        public void ResetTuning() { var t = Current; if (t != null) tuning.Remove(t.Id); }
        public void Save()
        {
            var tu = new Dictionary<string, object>();
            foreach (var kv in tuning) tu[kv.Key] = kv.Value.ToDictionary(x => x.Key, x => (object)x.Value);
            var m = new Dictionary<string, object>();
            m["theme"] = ThemeId; m["paused"] = Paused; m["launchClaudeOnLogin"] = LaunchClaude; m["packageFamily"] = Family; m["tuning"] = tu;
            try { Json.Write(ConfigPath, m); } catch (Exception e) { Log("保存配置失败: " + e.Message); }
        }
        public Theme Import(string file)
        {
            var fi = new FileInfo(file);
            if (fi.Length > 60L * 1024 * 1024) throw new InvalidDataException("图片超过 60 MB");
            using (var b = Renderer.LoadImage(file)) { if (b.Width < 320 || b.Height < 200) throw new InvalidDataException("图片太小，至少需要 320×200"); }
            string id = "custom-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string dir = Path.Combine(Root, "themes", id); Directory.CreateDirectory(dir);
            string img = "background" + fi.Extension.ToLowerInvariant();
            File.Copy(file, Path.Combine(dir, img));
            var m = new Dictionary<string, object>();
            m["id"] = id; m["name"] = Path.GetFileNameWithoutExtension(file); m["image"] = img;
            m["accent"] = "#E8D3A2"; m["base"] = "#15110E"; m["focusX"] = .5; m["focusY"] = .4; m["targetX"] = .5; m["targetY"] = .4;
            Json.Write(Path.Combine(dir, "theme.json"), m);
            Reload(); ThemeId = id; Save(); return Current;
        }
        public void Log(string s)
        {
            try
            {
                string p = Path.Combine(Root, "logs", "skin.log");
                if (File.Exists(p) && new FileInfo(p).Length > 512 * 1024) { File.Copy(p, p + ".1", true); File.Delete(p); }
                File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ", CultureInfo.InvariantCulture) + s + "\r\n", Encoding.UTF8);
            }
            catch (Exception) { }
        }
    }
}
