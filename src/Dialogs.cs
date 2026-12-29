using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    internal class Dialog : Form
    {
        protected Dialog(string title, int width, int height)
        {
            Text = title;
            Font = Ui.Font();
            BackColor = Ui.White;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Ui.S(width), Ui.S(height));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = MaximizeBox = false;
        }
        internal static string EditName(Form parent, string initial)
        {
            using (var form = new Dialog(initial == "" ? "新建按键层" : "重命名", 358, 150))
            {
                Ui.Label(form, "按键层名称", 22,14,310,26,14,true);
                var field = new TextBox { Text = initial, MaxLength = 16, Font = Ui.Font(16), Bounds = Ui.Box(24,47,310,28) };
                form.Controls.Add(field);
                form.CancelButton = Ui.Button(form, "取消", 155,96,82,34, () => form.Close());
                form.AcceptButton = Ui.Button(form, "确定", 246,96,88,34, () => {
                    if (field.Text.Trim().Length > 0) form.DialogResult = DialogResult.OK;
                    else field.Focus();
                },true);
                form.Shown += delegate { field.SelectAll(); field.Focus(); };
                return form.ShowDialog(parent) == DialogResult.OK ? field.Text.Trim() : null;
            }
        }
    }

    internal sealed class MappingDialog : Dialog
    {
        readonly ComboBox first, source, preset, target;
        readonly CheckBox exit;
        readonly string[] choices, outputs, actions;
        readonly CheckBox[] mods = new CheckBox[4];
        readonly Label preview;
        readonly Binding old;
        readonly Layer layer;
        readonly Profile profile;
        bool updating;

        internal MappingDialog(Profile profile, Layer layer, string key) :
            base("HHKB Layers", 466, 462)
        {
            this.profile = profile;
            this.layer = layer;
            old = layer.Maps.FirstOrDefault(b => b.Key == key);
            Ui.Label(this, old == null ? "添加映射" : "编辑映射", 24,16,412,40,21,true);
            Ui.Label(this, "层内按键", 25,68,92,28);
            choices = Key.Keyboard.Where(k => k != "Esc" && k != layer.Trigger).ToArray();
            string[] names = choices.Select(k => Key.Titles[k]).ToArray();
            first = Ui.Choice(this,new[] {"单键"}.Concat(names).ToArray(),122,69,143,"双键第一键");
            Ui.Label(this,"→",271,67,27,30,16,true,Ui.Muted);
            source = Ui.Choice(this,names,297,69,143,"层内按键");
            if (old!=null && old.First!="") first.SelectedIndex=Array.IndexOf(choices,old.First)+1;
            string start=old!=null ? old.Last : key ?? choices.FirstOrDefault(k=>layer.Maps.All(b=>b.Key!=k && b.First!=k));
            if (start!=null) source.SelectedIndex=Array.IndexOf(choices,start);
            Ui.Label(this,"左侧可选第一键。双键可依次按，也可在「子层设置」中设为子层。",25,103,415,27,13,false,Ui.Muted);
            Ui.Label(this, "常用操作", 25,143,92,28);
            var choicesForLayer = layer.Workflowy ? Key.OutlineHints.Keys.Concat(Key.Hints.Keys) : Key.Hints.Keys.AsEnumerable();
            actions = new[] { "" }.Concat(choicesForLayer).ToArray();
            preset = Ui.Choice(this, actions.Select(k => k == "" ? "自定义快捷键" : Key.Describe(k,layer.Workflowy) + "    " + Key.Display(k)).ToArray(),
                122,144,318,"常用操作");
            Ui.Panel(this, Ui.Line, 26,190,414,1);
            Ui.Label(this, "修饰键", 25,205,87,32);
            for (int i = 0; i < mods.Length; i++)
            {
                mods[i] = new CheckBox { Text = Key.Modifiers[i], Font = Ui.Font(),
                    Bounds = Ui.Box(123 + 79*i,205,74,32), ForeColor = Ui.Ink };
                Controls.Add(mods[i]);
                mods[i].CheckedChanged += delegate { RefreshChord(); };
            }
            Ui.Label(this, "目标按键", 25,251,92,28);
            outputs = new[] { "Win" }.Concat(Key.Keyboard).Concat(new[] {"ExitLayer"}).ToArray();
            target = Ui.Choice(this, outputs.Select(k => k == "Win" ? "Win（单按）" : Key.Titles[k]).ToArray(),122,252,318,"目标按键");
            exit = SwitchPicker.Check(this,"执行后退出当前层，方便打字",122,291,319,old!=null && old.ExitAfter);
            preview = Ui.Label(this, "", 25,339,415,34,15,true,Ui.Green);
            first.SelectedIndexChanged += delegate { RefreshChord(); };
            source.SelectedIndexChanged += delegate { RefreshChord(); };
            target.SelectedIndexChanged += delegate { RefreshChord(); };
            preset.SelectedIndexChanged += delegate {
                if (!updating && preset.SelectedIndex > 0) SetChord(actions[preset.SelectedIndex]);
            };
            if (old != null)
                Ui.Button(this,"删除映射",15,402,92,36, () => { layer.Maps.Remove(old); layer.PruneChildren(); DialogResult = DialogResult.OK; }).ForeColor = Ui.Red;
            CancelButton = Ui.Button(this,"取消",245,402,80,36, Close);
            AcceptButton = Ui.Button(this,"确定",338,402,102,36, SaveEdit,true);
            SetChord(old == null ? "Win+Ctrl+Left" : old.To);
        }

        void SetChord(string chord)
        {
            updating = true;
            string[] keys = chord.Split('+');
            target.SelectedIndex = Array.IndexOf(outputs, keys.Last());
            for (int i=0; i<mods.Length; i++) mods[i].Checked = keys.Length > 1 && keys.Contains(mods[i].Text);
            updating = false;
            RefreshChord();
        }
        string Chord()
        {
            return String.Join("+", mods.Where(m => m.Checked).Select(m => m.Text).Concat(new[] { outputs[target.SelectedIndex] }));
        }
        string InputKey()
        {
            return (first.SelectedIndex>0 ? choices[first.SelectedIndex-1]+" " : "") + choices[source.SelectedIndex];
        }
        void RefreshChord()
        {
            if (updating) return;
            updating = true;
            exit.Enabled = outputs[target.SelectedIndex]!="ExitLayer";
            foreach (var m in mods)
            {
                m.Enabled = target.SelectedIndex != 0 && exit.Enabled;
                if (!m.Enabled) m.Checked = false;
            }
            string chord = Chord();
            preset.SelectedIndex = Math.Max(0, Array.IndexOf(actions, chord));
            preview.Text = new Binding(InputKey(),chord).Caption + "     ⇒     " + Key.Display(chord);
            preview.ForeColor = chord=="Ctrl+Shift+Backspace" ? Ui.Red : Ui.Green;
            updating = false;
        }
        void SaveEdit()
        {
            if (source.SelectedIndex == -1) return;
            int index = old == null ? layer.Maps.Count : layer.Maps.IndexOf(old);
            if (old != null) layer.Maps.RemoveAt(index);
            layer.Maps.Insert(index, new Binding(InputKey(), Chord(),exit.Enabled && exit.Checked));
            var children=layer.Children.ToList();
            layer.PruneChildren();
            try { profile.Validate(); }
            catch (Exception e)
            {
                layer.Maps.RemoveAt(index);
                layer.Children=children;
                if (old != null) layer.Maps.Insert(index, old);
                MessageBox.Show(this, e.Message, "无法添加映射"); return;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
