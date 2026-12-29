using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    internal static class SwitchPicker
    {
        internal static readonly string[] Keys = new[] { "" }.Concat(Key.Triggers).ToArray();
        internal static ComboBox Create(Control parent, int x, int y, int width, string title, string initial)
        {
            var box = Ui.Choice(parent,Keys.Select(k => k == "" ? "未设置" : Key.Titles[k]).ToArray(),x,y,width,title);
            box.SelectedIndex = Array.IndexOf(Keys,initial);
            return box;
        }
        internal static CheckBox Check(Control parent, string text, int x, int y, int w, bool check)
        {
            var box = new CheckBox { Text = text, Bounds = Ui.Box(x,y,w,29), ForeColor = Ui.Ink, Checked = check };
            parent.Controls.Add(box);
            return box;
        }
    }

    internal sealed class NewLayerDialog : Dialog
    {
        readonly Profile profile;
        readonly TextBox name;
        readonly ComboBox template, direct, mode;
        readonly CheckBox include;
        readonly Layer[] templates;
        internal NewLayerDialog(Profile p, Layer selected) : base("新建按键层",464,376)
        {
            profile = p;
            var defaults = Profile.Defaults();
            templates = new[] { new Layer(), Profile.WindowsLayer(), Profile.BrowserLayer(),
                defaults.Layers[0], defaults.Layers[1], Profile.WorkflowyLayer(), selected.Copy() };
            templates.Last().Mode = MatchMode.Global;
            templates.Last().Rules.Clear();
            Ui.Label(this,"新建按键层",22,14,403,38,21,true);
            Ui.Label(this,"名称",23,67,98,30);
            name = new TextBox { Bounds = Ui.Box(124,68,314,30), Font = Ui.Font(15), MaxLength = 16 };
            Controls.Add(name);
            Ui.Label(this,"初始映射",23,114,98,30);
            template = Ui.Choice(this,new[] { "空白层", "窗口管理", "浏览器", "桌面与导航", "文本编辑", "Workflowy 大纲", "复制当前层的映射" },
                124,115,314,"初始映射");
            int previous = 0;
            template.SelectedIndexChanged += delegate {
                if (name.Text.Length == 0 || name.Text == templates[previous].Name)
                    name.Text = templates[template.SelectedIndex].Name;
                previous = template.SelectedIndex;
            };
            Ui.Label(this,"直达键",23,161,98,30);
            direct = SwitchPicker.Create(this,124,162,314,"直达键","");
            Ui.Label(this,"激活方式",23,208,98,30);
            mode = Ui.Choice(this,new[] { "按住进入，松开退出", "单按切换，再按退出" },124,209,314,"激活方式");
            mode.Enabled = false;
            direct.SelectedIndexChanged += delegate { mode.Enabled = direct.SelectedIndex > 0; };
            include = SwitchPicker.Check(this,"加入循环末尾",25,250,410,p.CycleEnabled);
            string normalTip = p.CycleEnabled ? "只用循环键时，直达键可以留空。空白层会暂时跳过。" :
                "可稍后在「循环设置」中指定循环键。空白层会暂时跳过。";
            var tip = Ui.Label(this,normalTip,22,278,423,25,13,false,Ui.Muted);
            template.SelectedIndexChanged += delegate {
                bool outline = templates[template.SelectedIndex].Mode == MatchMode.Automatic;
                tip.Text = outline ? "默认自动进入。创建后可在「应用与网页」中调整。" : normalTip;
                if (outline && direct.SelectedIndex == 0 && !p.Layers.Any(l=>l.Trigger=="Mouse4") &&
                    p.NextKey!="Mouse4" && p.PreviousKey!="Mouse4")
                {
                    direct.SelectedIndex = Array.IndexOf(SwitchPicker.Keys,"Mouse4");
                    include.Checked = false;
                }
            };
            CancelButton = Ui.Button(this,"取消",240,318,84,36,Close);
            AcceptButton = Ui.Button(this,"创建",335,318,103,36,Save,true);
        }
        void Save()
        {
            Layer layer = templates[template.SelectedIndex].Copy();
            layer.Name = name.Text.Trim();
            layer.Trigger = SwitchPicker.Keys[direct.SelectedIndex];
            layer.Toggle = mode.SelectedIndex == 1;
            layer.CycleOrder = include.Checked ? profile.CycleLayers.Count()+1 : 0;
            if (layer.Name == "" || profile.Layers.Any(l => l.Name == layer.Name))
            {
                MessageBox.Show(this,"请填写一个与现有层不同的名称。","新建按键层");
                name.SelectAll(); name.Focus(); return;
            }
            profile.Layers.Add(layer);
            try { profile.Validate(); }
            catch (InvalidDataException e)
            {
                profile.Layers.Remove(layer);
                MessageBox.Show(this,e.Message,"无法创建"); return;
            }
            DialogResult = DialogResult.OK;
        }
    }

    internal sealed class CycleDialog : Dialog
    {
        readonly Profile profile;
        readonly List<Layer> order;
        readonly CheckedListBox checklist;
        readonly ComboBox next, previous, timeout;
        readonly CheckBox includeBase, indicator;
        readonly int[] seconds = { 15, 30, 60, 0 };
        readonly UiButton up, down;
        readonly Label notice;
        internal CycleDialog(Profile p) : base("循环设置",556,544)
        {
            profile = p;
            Ui.Label(this,"循环切层",21,12,490,40,21,true);
            Ui.Label(this,"每按一次切换一层。只设置一个方向也可以，两个都留空则关闭循环。",22,51,520,27,13,false,Ui.Muted);
            Ui.Label(this,"下一层",22,85,224,27,14,true);
            Ui.Label(this,"上一层",288,85,225,27,14,true);
            next = SwitchPicker.Create(this,25,116,239,"下一层",p.NextKey);
            previous = SwitchPicker.Create(this,291,116,239,"上一层",p.PreviousKey);
            notice = Ui.Label(this,"",23,150,510,28,13,false,Ui.Muted);
            next.SelectedIndexChanged += delegate { Advisory(); };
            previous.SelectedIndexChanged += delegate { Advisory(); };
            Advisory();
            Ui.Label(this,"勾选要循环的层，按从上到下的顺序切换",22,188,505,27,14,true);
            checklist = new CheckedListBox { CheckOnClick = true, IntegralHeight = false,
                Bounds = Ui.Box(25,222,384,145), Font = Ui.Font(16), BorderStyle = BorderStyle.FixedSingle,
                ForeColor = Ui.Ink, AccessibleName = "参与循环的层" };
            Controls.Add(checklist);
            order = p.CycleLayers.Concat(p.Layers.Where(l => l.CycleOrder == 0)).ToList();
            foreach (Layer layer in order)
                checklist.Items.Add(layer.Name + (layer.Maps.Count == 0 ? "   ·   空层，暂时跳过" : ""),layer.CycleOrder > 0);
            up = Ui.Button(this,"↑  上移",427,222,103,36,() => MoveItem(-1),false,true);
            down = Ui.Button(this,"↓  下移",427,267,103,36,() => MoveItem(1),false,true);
            Ui.Button(this,"全选",427,317,103,34,() => {
                for (int i=0; i<order.Count; i++) checklist.SetItemChecked(i,true);
            });
            checklist.SelectedIndexChanged += delegate {
                up.Enabled = checklist.SelectedIndex > 0;
                down.Enabled = checklist.SelectedIndex >= 0 && checklist.SelectedIndex < order.Count-1;
            };
            checklist.SelectedIndex = 0;
            includeBase = SwitchPicker.Check(this,"末尾加入普通输入",25,378,241,p.IncludeBase);
            indicator = SwitchPicker.Check(this,"显示循环层和自动层浮窗",290,378,245,p.ShowIndicator);
            Ui.Label(this,"无映射操作后自动退出",22,419,190,30);
            timeout = Ui.Choice(this,new[] {"15 秒","30 秒","60 秒","不自动退出"},214,420,193,"自动退出时间");
            timeout.SelectedIndex = Array.IndexOf(seconds,p.CycleSeconds);
            Ui.Label(this,"Esc 随时返回普通输入",22,482,238,36,13,false,Ui.Muted);
            CancelButton = Ui.Button(this,"取消",329,482,82,37,Close);
            AcceptButton = Ui.Button(this,"确定",427,482,103,37,Save,true);
        }

        void Advisory()
        {
            var keys = new[] { SwitchPicker.Keys[next.SelectedIndex], SwitchPicker.Keys[previous.SelectedIndex] };
            if (keys.Any(k => k != "" && profile.Layers.Any(l => l.Trigger == k)))
                notice.Text = "所选按键已有直达功能，保存时可将它改为循环键。";
            else if (keys.Any(k => k != "" && Key.Codes[k] < Key.PadBase))
                notice.Text = "键盘或鼠标循环键会占用原功能，请选择不常用的键。";
            else if (keys.All(k => k == "")) notice.Text = "循环已关闭，已勾选的层和排序可以保留。";
            else notice.Text = "手柄按键仍会传给游戏。层内映射不会反过来触发切层。";
        }
        void MoveItem(int delta)
        {
            int i = checklist.SelectedIndex, j = i+delta;
            if (i < 0 || j < 0 || j >= order.Count) return;
            Layer item = order[i];
            object label = checklist.Items[i];
            bool enabled = checklist.GetItemChecked(i);
            order.RemoveAt(i); order.Insert(j,item);
            checklist.Items.RemoveAt(i); checklist.Items.Insert(j,label);
            checklist.SetItemChecked(j,enabled);
            checklist.SelectedIndex = j;
        }
        void Save()
        {
            var draft = profile.Copy();
            draft.NextKey = SwitchPicker.Keys[next.SelectedIndex];
            draft.PreviousKey = SwitchPicker.Keys[previous.SelectedIndex];
            draft.IncludeBase = includeBase.Checked;
            draft.ShowIndicator = indicator.Checked;
            draft.CycleSeconds = seconds[timeout.SelectedIndex];
            int count = 0;
            var conflicts = new List<string>();
            for (int i=0; i<order.Count; i++)
            {
                Layer layer = draft.Layers[profile.Layers.IndexOf(order[i])];
                layer.CycleOrder = checklist.GetItemChecked(i) ? ++count : 0;
                if (layer.Trigger != "" && (layer.Trigger == draft.NextKey || layer.Trigger == draft.PreviousKey))
                {
                    conflicts.Add("「" + layer.Name + "」的 " + Key.Titles[layer.Trigger]);
                    layer.Trigger = "";
                }
            }
            if (draft.CycleEnabled && count == 0)
            {
                MessageBox.Show(this,"请勾选至少一层，或清空两个按键以关闭循环。","循环设置"); return;
            }
            try { draft.Validate(); }
            catch (InvalidDataException e) { MessageBox.Show(this,e.Message,"请调整循环设置"); return; }
            if (conflicts.Count > 0 && MessageBox.Show(this,"将 " + String.Join("、",conflicts) +
                " 从直达键改为循环键？原有层内映射会保留。","更改按键用途",MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            profile.NextKey = draft.NextKey;
            profile.PreviousKey = draft.PreviousKey;
            profile.IncludeBase = draft.IncludeBase;
            profile.ShowIndicator = draft.ShowIndicator;
            profile.CycleSeconds = draft.CycleSeconds;
            for (int i = 0; i < profile.Layers.Count; i++)
            {
                profile.Layers[i].CycleOrder = draft.Layers[i].CycleOrder;
                profile.Layers[i].Trigger = draft.Layers[i].Trigger;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
