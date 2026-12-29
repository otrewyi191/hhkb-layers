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
        readonly ComboBox source, preset, target;
        readonly string[] choices, outputs, actions;
        readonly CheckBox[] mods = new CheckBox[4];
        readonly Label preview;
        readonly Binding old;
        readonly Layer layer;
        readonly Profile profile;
        bool updating;

        internal MappingDialog(Profile profile, Layer layer, string key) :
            base("HHKB Layers", 466, 396)
        {
            this.profile = profile;
            this.layer = layer;
            old = layer.Maps.FirstOrDefault(b => b.Key == key);
            Ui.Label(this, old == null ? "添加映射" : "编辑映射", 24,16,412,40,21,true);
            Ui.Label(this, "层内按键", 25,68,92,28);
            choices = Key.Keyboard.Where(k => k != "Esc" && k != layer.Trigger &&
                (k == key || layer.Maps.All(b => b.Key != k))).ToArray();
            source = Ui.Choice(this, choices.Select(k => Key.Titles[k]).ToArray(),122,69,318,"层内按键");
            if (key != null) source.SelectedIndex = Array.IndexOf(choices, key);
            Ui.Label(this, "常用操作", 25,115,92,28);
            var choicesForLayer = layer.Workflowy ? Key.OutlineHints.Keys.Concat(Key.Hints.Keys) : Key.Hints.Keys.AsEnumerable();
            actions = new[] { "" }.Concat(choicesForLayer).ToArray();
            preset = Ui.Choice(this, actions.Select(k => k == "" ? "自定义快捷键" : Key.Describe(k,layer.Workflowy) + "    " + Key.Display(k)).ToArray(),
                122,116,318,"常用操作");
            Ui.Panel(this, Ui.Line, 26,166,414,1);
            Ui.Label(this, "修饰键", 25,181,87,32);
            for (int i = 0; i < mods.Length; i++)
            {
                mods[i] = new CheckBox { Text = Key.Modifiers[i], Font = Ui.Font(),
                    Bounds = Ui.Box(123 + 79*i,181,74,32), ForeColor = Ui.Ink };
                Controls.Add(mods[i]);
                mods[i].CheckedChanged += delegate { RefreshChord(); };
            }
            Ui.Label(this, "目标按键", 25,227,92,28);
            outputs = new[] { "Win" }.Concat(Key.Keyboard).ToArray();
            target = Ui.Choice(this, outputs.Select(k => k == "Win" ? "Win（单按）" : Key.Titles[k]).ToArray(),122,228,318,"目标按键");
            preview = Ui.Label(this, "", 25,273,410,34,15,true,Ui.Green);
            source.SelectedIndexChanged += delegate { RefreshChord(); };
            target.SelectedIndexChanged += delegate { RefreshChord(); };
            preset.SelectedIndexChanged += delegate {
                if (!updating && preset.SelectedIndex > 0) SetChord(actions[preset.SelectedIndex]);
            };
            if (old != null)
                Ui.Button(this,"删除映射",15,336,92,36, () => { layer.Maps.Remove(old); DialogResult = DialogResult.OK; }).ForeColor = Ui.Red;
            CancelButton = Ui.Button(this,"取消",245,336,80,36, Close);
            AcceptButton = Ui.Button(this,"确定",338,336,102,36, SaveEdit,true);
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
        void RefreshChord()
        {
            if (updating) return;
            updating = true;
            foreach (var m in mods)
            {
                m.Enabled = target.SelectedIndex != 0;
                if (!m.Enabled) m.Checked = false;
            }
            string chord = Chord();
            preset.SelectedIndex = Math.Max(0, Array.IndexOf(actions, chord));
            preview.Text = source.SelectedIndex < 0 ? "所有可用按键都已有映射" : source.Text + "     →     " + Key.Display(chord);
            updating = false;
        }
        void SaveEdit()
        {
            if (source.SelectedIndex == -1) return;
            int index = old == null ? layer.Maps.Count : layer.Maps.IndexOf(old);
            if (old != null) layer.Maps.RemoveAt(index);
            layer.Maps.Insert(index, new Binding(choices[source.SelectedIndex], Chord()));
            try { profile.Validate(); }
            catch (Exception e)
            {
                layer.Maps.RemoveAt(index);
                if (old != null) layer.Maps.Insert(index, old);
                MessageBox.Show(this, e.Message, "无法添加映射"); return;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
