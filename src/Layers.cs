using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Serialization;

namespace HHKB
{
    // Windows virtual-key codes, with a separate range for non-keyboard triggers.
    internal static class Key
    {
        internal const int Mouse1 = 256, Mouse2 = 257, PadBase = 512;
        internal static readonly Dictionary<string, int> Codes = new Dictionary<string, int>();
        internal static readonly Dictionary<string, string> Titles = new Dictionary<string, string>();
        internal static readonly List<string> Keyboard = new List<string>();
        internal static readonly List<string> Triggers = new List<string>();
        internal static readonly string[] Modifiers = { "Win", "Ctrl", "Alt", "Shift" };
        internal static readonly Dictionary<string, string> Hints = new Dictionary<string, string> {
            { "Win+Ctrl+Left", "左侧桌面" }, { "Win+Ctrl+Right", "右侧桌面" },
            { "Win+Tab", "任务视图" }, { "Win", "开始菜单" }, { "Win+E", "文件资源管理器" },
            { "Win+R", "运行" }, { "Win+D", "显示桌面" }, { "Win+V", "剪贴板历史" },
            { "Win+Shift+S", "屏幕截图" }, { "Win+I", "设置" }, { "Win+S", "搜索" },
            { "Win+Left", "窗口左贴靠" }, { "Win+Right", "窗口右贴靠" },
            { "Win+Up", "最大化" }, { "Win+Down", "还原或最小化" },
            { "Ctrl+Shift+Tab", "上个标签页" }, { "Ctrl+Tab", "下个标签页" },
            { "Alt+Left", "后退" }, { "Alt+Right", "前进" },
            { "Left", "向左" }, { "Right", "向右" }, { "Up", "向上" }, { "Down", "向下" },
            { "Home", "行首" }, { "End", "行尾" }, { "PageUp", "上一页" }, { "PageDown", "下一页" },
            { "Delete", "删除" }, { "Ctrl+C", "复制" }, { "Ctrl+V", "粘贴" }, { "Ctrl+X", "剪切" },
            { "Ctrl+Z", "撤销" }, { "Ctrl+Y", "重做" }, { "Ctrl+A", "全选" }, { "Ctrl+S", "保存" },
            { "Ctrl+Left", "前一个词" }, { "Ctrl+Right", "后一个词" }
        };
        // Workflowy's commands are context-specific. Never relabel Tab or Ctrl+Enter in other layers.
        internal static readonly Dictionary<string, string> OutlineHints = new Dictionary<string, string> {
            { "Ctrl+Alt+Up", "上一同级节点" }, { "Ctrl+Alt+Down", "下一同级节点" },
            { "Shift+Tab", "减少缩进" }, { "Tab", "增加缩进" },
            { "Alt+Shift+Up", "节点上移" }, { "Alt+Shift+Down", "节点下移" },
            { "Alt+Comma", "返回上层" }, { "Alt+Period", "聚焦当前节点" },
            { "Ctrl+Up", "折叠子项" }, { "Ctrl+Down", "展开子项" },
            { "Ctrl+Enter", "完成 / 取消完成" }, { "Shift+Enter", "编辑备注" },
            { "Ctrl+Semicolon", "跳转到节点" }, { "Alt+T", "转到今天" },
            { "Ctrl+Alt+M", "移动到其他位置" }, { "Alt+Shift+L", "复制节点链接" },
            { "Ctrl+O", "显隐已完成项" }, { "Alt+W", "命令面板" },
            { "Ctrl+Slash", "快捷键面板" }, { "Alt+Shift+M", "复制为镜像" }
        };
        internal static string Describe(string chord, bool outline)
        {
            string hint;
            if (outline && OutlineHints.TryGetValue(chord,out hint)) return hint;
            return Hints.TryGetValue(chord,out hint) ? hint : "";
        }

        static void Add(string id, Keys vk, string label = null)
        {
            Codes.Add(id, (int)vk);
            Titles.Add(id, label ?? id);
            Keyboard.Add(id);
        }

        static void Device(string id, int code, string label)
        {
            Codes.Add(id, code);
            Titles.Add(id, label);
            Triggers.Add(id);
        }

        static Key()
        {
            Add("Tab", Keys.Tab);
            Add("Space", Keys.Space);
            Add("CapsLock", Keys.CapsLock);
            Add("Left", Keys.Left, "←");
            Add("Right", Keys.Right, "→");
            Add("Up", Keys.Up, "↑");
            Add("Down", Keys.Down, "↓");
            Add("Home", Keys.Home); Add("End", Keys.End);
            Add("PageUp", Keys.PageUp, "PgUp"); Add("PageDown", Keys.PageDown, "PgDn");
            Add("Insert", Keys.Insert); Add("Delete", Keys.Delete);
            Add("Backspace", Keys.Back); Add("Enter", Keys.Return);
            Add("Esc", Keys.Escape);
            for (char c = 'A'; c <= 'Z'; c++) Add(c.ToString(), (Keys)c);
            for (char c = '0'; c <= '9'; c++) Add(c.ToString(), (Keys)c);
            for (int i = 0; i < 24; i++) Add("F" + (1 + i), Keys.F1 + i);
            Add("Minus", Keys.OemMinus, "-"); Add("Equal", Keys.Oemplus, "=");
            Add("LBracket", Keys.OemOpenBrackets, "["); Add("RBracket", Keys.OemCloseBrackets, "]");
            Add("Backslash", Keys.OemPipe, "\\"); Add("Grave", Keys.Oemtilde, "`");
            Add("Semicolon", Keys.OemSemicolon, ";"); Add("Quote", Keys.OemQuotes, "'");
            Add("Comma", Keys.Oemcomma, ","); Add("Period", Keys.OemPeriod, ".");
            Add("Slash", Keys.OemQuestion, "/");
            Add("Menu", Keys.Apps); Add("ScrollLock", Keys.Scroll);
            Add("VolumeUp", Keys.VolumeUp, "音量＋"); Add("VolumeDown", Keys.VolumeDown, "音量－");
            Add("Mute", Keys.VolumeMute, "静音"); Add("Play", Keys.MediaPlayPause, "播放 / 暂停");
            Add("Next", Keys.MediaNextTrack, "下一首"); Add("Prev", Keys.MediaPreviousTrack, "上一首");

            Codes.Add("Win", (int)Keys.LWin); Codes.Add("Ctrl", (int)Keys.LControlKey);
            Codes.Add("Alt", (int)Keys.LMenu); Codes.Add("Shift", (int)Keys.LShiftKey);
            foreach (string mod in Modifiers) Titles.Add(mod, mod);

            Triggers.AddRange(new[] { "Tab", "CapsLock", "Space", "Menu", "F13", "F14" });
            Device("Mouse4", Mouse1, "鼠标侧键 1 · 后退");
            Device("Mouse5", Mouse2, "鼠标侧键 2 · 前进");
            Device("PadLB", PadBase + 0x100, "手柄 LB");
            Device("PadRB", PadBase + 0x200, "手柄 RB");
            Device("PadBack", PadBase + 0x20, "手柄 Back");
            Device("PadLS", PadBase + 0x40, "手柄 左摇杆按下");
            Device("PadRS", PadBase + 0x80, "手柄 右摇杆按下");
            foreach (string name in Keyboard)
                if (name != "Esc" && !Triggers.Contains(name)) Triggers.Add(name);
        }

        internal static string Display(string chord)
        {
            return String.Join(" + ", chord.Split('+').Select(x => Titles[x]));
        }

        internal static bool IsModifier(int code)
        {
            return (code >= 0x10 && code <= 0x12) || (code >= 0xA0 && code <= 0xA5)
                || code == 0x5B || code == 0x5C;
        }
    }

    public sealed class Binding
    {
        [XmlAttribute] public string Key;
        [XmlAttribute] public string To;
        public Binding() { }
        public Binding(string key, string to) { Key = key; To = to; }
    }

    public sealed class Layer
    {
        [XmlAttribute] public string Name;
        [XmlAttribute] public string Trigger = "";
        [XmlAttribute] public string Shortcut = "";
        [XmlAttribute] public bool Toggle;
        [XmlAttribute] public int CycleOrder;
        [XmlAttribute] public bool Workflowy;
        [XmlAttribute] public MatchMode Mode;
        [XmlElement("Match")] public List<WindowRule> Rules = new List<WindowRule>();
        // 1.2 stored a single checkbox. Keep its original manual activation behavior.
        [XmlAttribute] public bool WorkflowyOnly;
        public bool ShouldSerializeWorkflowyOnly() { return false; }
        [XmlElement("Map")] public List<Binding> Maps = new List<Binding>();

        internal Layer Copy()
        {
            var copy = (Layer)MemberwiseClone();
            copy.Maps = Maps.Select(b => new Binding(b.Key,b.To)).ToList();
            copy.Rules = Rules.Select(r => new WindowRule(r.Kind,r.Value)).ToList();
            return copy;
        }
        internal int MatchScore(WindowContext context)
        {
            if (Mode == MatchMode.Global) return 0;
            int best = 0;
            foreach (var rule in Rules) best = Math.Max(best,rule.Score(context));
            return best;
        }
    }

    [XmlRoot("HHKBLayers")]
    public sealed class Profile
    {
        [XmlAttribute] public string NextKey = "";
        [XmlAttribute] public string PreviousKey = "";
        [XmlAttribute] public bool IncludeBase = true;
        [XmlAttribute] public bool ShowIndicator = true;
        [XmlAttribute] public int CycleSeconds = 15;
        [XmlElement("Layer")] public List<Layer> Layers = new List<Layer>();

        internal bool CycleEnabled { get { return NextKey != "" || PreviousKey != ""; } }
        internal IEnumerable<Layer> CycleLayers
        {
            get { return Layers.Where(l => l.CycleOrder > 0).OrderBy(l => l.CycleOrder); }
        }
        internal IEnumerable<Layer> Playable
        {
            get { return CycleLayers.Where(l => l.Maps.Count != 0); }
        }
        internal bool InCycle(Layer l) { return CycleEnabled && l.CycleOrder > 0; }
        internal void Renumber()
        {
            int order = 0;
            foreach (var l in CycleLayers.ToList()) l.CycleOrder = ++order;
            if (order == 0) NextKey = PreviousKey = "";
        }
        internal Profile Copy()
        {
            var copy = (Profile)MemberwiseClone();
            copy.Layers = Layers.Select(l => l.Copy()).ToList();
            return copy;
        }
        internal static Layer WindowsLayer()
        {
            return new Layer { Name = "窗口管理", Maps = {
                new Binding("A","Win+Left"), new Binding("D","Win+Right"),
                new Binding("W","Win+Up"), new Binding("S","Win+Down"),
                new Binding("Q","Win+Tab"), new Binding("E","Win+D")
            } };
        }
        internal static Layer BrowserLayer()
        {
            return new Layer { Name = "浏览器", Maps = {
                new Binding("A","Ctrl+Shift+Tab"), new Binding("D","Ctrl+Tab"),
                new Binding("Q","Alt+Left"), new Binding("E","Alt+Right"),
                new Binding("W","PageUp"), new Binding("S","PageDown")
            } };
        }

        internal static Layer WorkflowyLayer()
        {
            return new Layer { Name = "Workflowy", Workflowy = true, Mode = MatchMode.Automatic, Rules = {
                new WindowRule(MatchKind.Application,"Workflowy.exe"), new WindowRule(MatchKind.Website,"workflowy.com")
            }, Maps = {
                new Binding("W","Ctrl+Alt+Up"), new Binding("S","Ctrl+Alt+Down"),
                new Binding("A","Shift+Tab"), new Binding("D","Tab"),
                new Binding("R","Alt+Shift+Up"), new Binding("F","Alt+Shift+Down"),
                new Binding("Q","Alt+Comma"), new Binding("E","Alt+Period"),
                new Binding("Z","Ctrl+Up"), new Binding("X","Ctrl+Down"),
                new Binding("C","Ctrl+Enter"), new Binding("V","Shift+Enter"),
                new Binding("G","Ctrl+Semicolon"), new Binding("T","Alt+T")
            } };
        }

        internal static Profile Defaults()
        {
            return new Profile { Layers = {
                new Layer { Name = "桌面与导航", Trigger = "Tab", Maps = {
                    new Binding("A", "Win+Ctrl+Left"), new Binding("D", "Win+Ctrl+Right"),
                    new Binding("Q", "Win+Tab"), new Binding("Space", "Win"),
                    new Binding("E", "Win+E"), new Binding("R", "Win+R"),
                    new Binding("H", "Left"), new Binding("J", "Down"),
                    new Binding("K", "Up"), new Binding("L", "Right")
                } },
                new Layer { Name = "文本编辑", Trigger = "", Maps = {
                    new Binding("A", "Home"), new Binding("D", "End"),
                    new Binding("W", "PageUp"), new Binding("S", "PageDown"),
                    new Binding("H", "Ctrl+Left"), new Binding("L", "Ctrl+Right"),
                    new Binding("C", "Ctrl+C"), new Binding("V", "Ctrl+V")
                } }
            } };
        }

        internal static Profile Portable()
        {
            var p = Defaults();
            p.NextKey = "Mouse5";
            p.Layers[0].Trigger = "";
            p.Layers.Add(WindowsLayer());
            string[] shortcuts = { "Tab+D", "Tab+E", "Tab+M" };
            for (int i=0; i<p.Layers.Count; i++)
            {
                p.Layers[i].CycleOrder = i+1;
                p.Layers[i].Shortcut = shortcuts[i];
            }
            var wf = WorkflowyLayer();
            wf.Mode = MatchMode.Global;
            wf.Shortcut = "Tab+W";
            p.Layers.Insert(0,wf);
            return p;
        }

        internal void Validate()
        {
            if (Layers.Count < 1 || Layers.Count > 12) throw new InvalidDataException("请保留 1 至 12 个按键层。");
            if (CycleEnabled && !CycleLayers.Any()) throw new InvalidDataException("请勾选至少一个循环层。");
            if (!new[] {0, 15, 30, 60}.Contains(CycleSeconds))
                throw new InvalidDataException("循环层自动退出时间应为 0、15、30 或 60 秒。");
            var triggers = new HashSet<string>();
            var orders = new HashSet<int>();
            foreach (string key in new[] {NextKey, PreviousKey})
                if (key != "" && (!Key.Triggers.Contains(key) || !triggers.Add(key)))
                    throw new InvalidDataException("下一层和上一层须选择不同的有效按键。");
            foreach (Layer layer in Layers)
            {
                if (String.IsNullOrWhiteSpace(layer.Name) || layer.Name.Length > 16)
                    throw new InvalidDataException("层名称应为 1 至 16 个字符。");
                if (layer.WorkflowyOnly && layer.Rules.Count == 0)
                {
                    layer.Mode = MatchMode.Manual;
                    layer.Rules.Add(new WindowRule(MatchKind.Application,"Workflowy.exe"));
                    layer.Rules.Add(new WindowRule(MatchKind.TitleSegment,"Workflowy"));
                }
                layer.WorkflowyOnly = false;
                if (layer.Mode != MatchMode.Global && layer.Rules.Count == 0)
                    throw new InvalidDataException("请为「" + layer.Name + "」添加至少一个匹配条件。");
                foreach (var rule in layer.Rules) rule.Validate();
                if (layer.CycleOrder < 0 || layer.CycleOrder > 12 ||
                    (layer.CycleOrder > 0 && !orders.Add(layer.CycleOrder)))
                    throw new InvalidDataException("请检查循环顺序，序号不能重复或超出范围。");
                if (String.IsNullOrEmpty(layer.Trigger)) { layer.Trigger = ""; continue; }
                if (layer.Trigger == NextKey || layer.Trigger == PreviousKey)
                    throw new InvalidDataException("「" + layer.Name + "」的直达键与循环键相同，请更换其中一个或清除直达键。");
                if (!Key.Triggers.Contains(layer.Trigger) || !triggers.Add(layer.Trigger))
                    throw new InvalidDataException("触发键无效或重复，请为每层使用不同的触发键。");
            }
            LayerShortcuts.Validate(Layers,triggers);
            foreach (Layer layer in Layers)
            {
                var used = new HashSet<string>();
                foreach (Binding b in layer.Maps)
                {
                    if (!Key.Keyboard.Contains(b.Key) || b.Key == "Esc" || !used.Add(b.Key))
                        throw new InvalidDataException(layer.Name + " 中有无效或重复的按键。");
                    if (triggers.Contains(b.Key) && (layer.Trigger.Length > 0 || layer.Shortcut.Length > 0 || InCycle(layer) || layer.Mode == MatchMode.Automatic))
                        throw new InvalidDataException("按键 " + Key.Titles[b.Key] + " 在「" + layer.Name + "」已有映射，不能同时用作触发键。");
                    string[] parts = (b.To ?? "").Split('+');
                    if ((b.To != "Win" && !Key.Keyboard.Contains(parts.Last())) ||
                        parts.Take(parts.Length - 1).Any(x => !Key.Modifiers.Contains(x)) ||
                        parts.Distinct().Count() != parts.Length)
                        throw new InvalidDataException("无效的目标组合键 " + b.To);
                    if ((parts.Contains("Win") && parts.Contains("L")) ||
                        (parts.Contains("Ctrl") && parts.Contains("Alt") && parts.Contains("Delete")))
                        throw new InvalidDataException("不支持 Win + L 或 Ctrl + Alt + Delete。");
                }
            }
        }

        internal static Profile Read(string file)
        {
            using (var reader = XmlReader.Create(file, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 200000 }))
            {
                var profile = (Profile)new XmlSerializer(typeof(Profile)).Deserialize(reader);
                profile.Validate();
                profile.Renumber();
                return profile;
            }
        }

        internal void Save(string file)
        {
            Validate();
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var writer = XmlWriter.Create(temp, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                    new XmlSerializer(typeof(Profile)).Serialize(writer, this);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
