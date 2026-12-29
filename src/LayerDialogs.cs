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
                defaults.Layers[0], defaults.Layers[1], Profile.WorkflowyVimLayer(), Profile.WorkflowyLayer(), selected.Copy() };
            templates.Last().Mode = MatchMode.Global;
            templates.Last().Shortcut = "";
            templates.Last().Rules.Clear();
            Ui.Label(this,"新建按键层",22,14,403,38,21,true);
            Ui.Label(this,"名称",23,67,98,30);
            name = new TextBox { Bounds = Ui.Box(124,68,314,30), Font = Ui.Font(15), MaxLength = 16 };
            Controls.Add(name);
            Ui.Label(this,"初始映射",23,114,98,30);
            template = Ui.Choice(this,new[] { "空白层", "窗口管理", "浏览器", "桌面与导航", "文本编辑", "Workflowy · Vim", "Workflowy · 经典", "复制当前层的映射" },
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
            Ui.Label(this,"可留空直达键，创建后点击「切层组合键」设置快捷键。",22,278,423,25,13,false,Ui.Muted);
            template.SelectedIndexChanged += delegate {
                if (templates[template.SelectedIndex].Workflowy && direct.SelectedIndex == 0) include.Checked = false;
            };
            CancelButton = Ui.Button(this,"取消",240,318,84,36,Close);
            AcceptButton = Ui.Button(this,"创建",335,318,103,36,Save,true);
        }
        void Save()
        {
            Layer layer = templates[template.SelectedIndex].Copy();
            layer.Mode = MatchMode.Global;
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

    internal sealed class SubLayerDialog : Dialog
    {
        readonly Profile profile;
        readonly Layer layer;
        readonly string[] groups, keys;
        readonly ComboBox group, toggle;
        readonly CheckBox sticky;
        readonly TextBox title;
        readonly Label commands;
        internal SubLayerDialog(Profile profile, Layer layer, string key) : base("子层设置",496,425)
        {
            this.profile=profile;
            this.layer=layer;
            Ui.Label(this,"子层设置",22,12,216,40,21,true);
            Ui.Label(this,layer.Name,236,13,232,38,15,true,Ui.Green).TextAlign=ContentAlignment.MiddleRight;
            Ui.Label(this,"把同一第一键的双键操作放进子层，进入后只需按第二键。",23,54,457,28,13,false,Ui.Muted);
            groups=layer.Maps.Select(m=>m.First).Where(k=>k!="").Distinct().ToArray();
            keys=LayerShortcuts.Endings;
            Ui.Label(this,"双键组",23,96,99,29,14,true);
            group=Ui.Choice(this,groups.Select(k=>Key.Titles[k]+"    ·    "+
                String.Join(" / ",layer.Maps.Where(b=>b.First==k).Select(b=>Key.Titles[b.Last]))).ToArray(),130,96,339,"双键组");
            sticky=SwitchPicker.Check(this,"单按进入子层，再按一次或按 Esc 返回",25,139,443,false);
            Ui.Label(this,"第一键",23,183,103,29);
            toggle=Ui.Choice(this,keys.Select(k=>Key.Titles[k]).ToArray(),130,183,339,"第一键");
            Ui.Label(this,"子层名称",23,227,103,29);
            title=new TextBox { Bounds=Ui.Box(130,227,339,30), Font=Ui.Font(15), MaxLength=12, AccessibleName="子层名称" };
            Controls.Add(title);
            var panel=Ui.Panel(this,Ui.Pale,25,272,444,66);
            commands=Ui.Label(panel,"",10,3,424,60,13,false,Ui.Green);
            CancelButton=Ui.Button(this,"取消",265,365,92,36,Close);
            AcceptButton=Ui.Button(this,"确定",367,365,102,36,Save,true);
            sticky.CheckedChanged+=delegate { title.Enabled=sticky.Checked; };
            group.SelectedIndex=Math.Max(0,Array.IndexOf(groups,key ?? layer.Children.Select(c=>c.Key).FirstOrDefault()));
            group.SelectedIndexChanged+=delegate { LoadGroup(); };
            LoadGroup();
        }
        void LoadGroup()
        {
            string key=groups[group.SelectedIndex];
            var child=layer.Children.FirstOrDefault(c=>c.Key==key);
            sticky.Checked=title.Enabled=child!=null;
            title.Text=child!=null ? child.Name : Key.Titles[key]+" 操作";
            toggle.SelectedIndex=Array.IndexOf(keys,key);
            commands.Text=String.Join("     ",layer.Maps.Where(b=>b.First==key)
                .Select(b=>Key.Titles[b.Last]+"  "+b.Description(layer.Workflowy)));
        }
        void Save()
        {
            string before=groups[group.SelectedIndex], after=keys[toggle.SelectedIndex];
            if (before!=after && groups.Contains(after))
            {
                MessageBox.Show(this,"这个第一键已有操作，请换一个按键。","子层设置"); return;
            }
            var draft=profile.Copy();
            var changed=draft.Layers[profile.Layers.IndexOf(layer)];
            changed.Children.RemoveAll(c=>c.Key==before);
            if (sticky.Checked) changed.Children.Add(new SubLayer {Key=after,Name=title.Text.Trim()});
            foreach(var m in changed.Maps.Where(b=>b.First==before)) m.Key=after+" "+m.Last;
            try { draft.Validate(); }
            catch(InvalidDataException e) { MessageBox.Show(this,e.Message,"请调整子层设置"); return; }
            layer.Children=changed.Children;
            layer.Maps=changed.Maps;
            DialogResult=DialogResult.OK;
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
            indicator = SwitchPicker.Check(this,"显示当前层浮窗",302,378,232,p.ShowIndicator);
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
