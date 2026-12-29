using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    // A layer shortcut can use a regular prefix (Tab + W), or a modifier chord.
    internal static class LayerShortcuts
    {
        internal static readonly Dictionary<string,Keys> Modifiers = new Dictionary<string,Keys> {
            { "Ctrl", Keys.Control }, { "Ctrl+Shift", Keys.Control | Keys.Shift },
            { "Ctrl+Alt", Keys.Control | Keys.Alt }, { "Ctrl+Alt+Shift", Keys.Control | Keys.Alt | Keys.Shift }
        };
        internal static readonly string[] Endings = Key.Keyboard.Where(k=>k!="Esc").ToArray();
        internal static readonly string[] Prefixes = new[] { "Tab", "CapsLock", "Space", "Menu" }
            .Concat(Modifiers.Keys).Concat(Endings).Distinct().ToArray();
        internal static string Prefix(string shortcut) { return shortcut.Substring(0,shortcut.LastIndexOf('+')); }
        internal static string Ending(string shortcut) { return shortcut.Substring(shortcut.LastIndexOf('+')+1); }

        internal static void Validate(List<Layer> layers, HashSet<string> triggers)
        {
            var owners = new Dictionary<string,string>();
            foreach (var layer in layers)
            {
                string chord = layer.Shortcut;
                if (String.IsNullOrEmpty(chord)) { layer.Shortcut = ""; continue; }
                if (chord.IndexOf('+') <= 0 || !Prefixes.Contains(Prefix(chord)) ||
                    !Endings.Contains(Ending(chord)) || Prefix(chord)==Ending(chord))
                    throw new InvalidDataException("「" + layer.Name + "」切层组合键无效，请选择两个不同的键。");
                if (Prefix(chord).Contains("Alt") && Ending(chord)=="Delete")
                    throw new InvalidDataException("不能使用系统保留的 Ctrl + Alt + Delete。");
                if (triggers.Contains(Prefix(chord)))
                    throw new InvalidDataException("前置键 " + Key.Display(Prefix(chord)) + " 已作为直达键或循环键，请先更换或清空。");
                if (owners.ContainsKey(chord))
                    throw new InvalidDataException(Key.Display(chord) + " 已分配给「" + owners[chord] + "」，请选择其他组合。");
                owners.Add(chord,layer.Name);
            }
        }
    }

    internal sealed class ShortcutDialog : Dialog
    {
        readonly Layer layer;
        readonly Profile profile;
        readonly ComboBox first, second;
        readonly Label preview, note;
        readonly CheckBox manual;
        readonly UiButton apply;

        internal ShortcutDialog(Profile profile, Layer layer) : base("切层组合键",534,375)
        {
            this.profile = profile;
            this.layer = layer;
            Ui.Label(this,"切层组合键",23,13,220,39,21,true);
            Ui.Label(this,layer.Name,213,14,295,38,15,true,Ui.Green).TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            Ui.Label(this,"按住前置键，再按第二键。重复这个组合或按 Esc 退出。",24,57,488,27,14,false,Ui.Muted);
            Ui.Label(this,"前置键",24,99,218,24,14,true);
            Ui.Label(this,"第二键",298,99,211,24,14,true);
            first = Ui.Choice(this,LayerShortcuts.Prefixes.Select(Key.Display).ToArray(),26,130,210,"前置键");
            Ui.Label(this,"＋",238,126,57,32,18,true,Ui.Muted).TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            second = Ui.Choice(this,LayerShortcuts.Endings.Select(Key.Display).ToArray(),299,130,209,"第二键");
            string initial = layer.Shortcut;
            if (initial.Length == 0)
            {
                initial = "Tab+" + "WDEMBQRTYUIOPASFGHJKLZXCVN".First(c =>
                    profile.Layers.All(l => l.Shortcut != "Tab+" + c));
            }
            first.SelectedIndex = Array.IndexOf(LayerShortcuts.Prefixes,LayerShortcuts.Prefix(initial));
            second.SelectedIndex = Array.IndexOf(LayerShortcuts.Endings,LayerShortcuts.Ending(initial));
            var field = Ui.Panel(this,Ui.Pale,26,179,482,49);
            preview = Ui.Label(field,"",6,0,470,49,17,true,Ui.Green);
            preview.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            note = Ui.Label(this,"",24,231,488,50,13,false,Ui.Muted);
            manual = SwitchPicker.Check(this,"同时停用自动进入，保留应用条件供直达键使用",26,278,480,
                layer.Mode == MatchMode.Automatic && layer.Shortcut == "");
            manual.Visible = layer.Mode == MatchMode.Automatic;
            Ui.Button(this,"清除绑定",15,320,105,35,() => {
                layer.Shortcut = "";
                DialogResult = DialogResult.OK;
            }).Enabled = layer.Shortcut != "";
            CancelButton = Ui.Button(this,"取消",302,320,92,35,Close);
            apply = Ui.Button(this,"确定",405,320,103,35,SaveShortcut,true);
            AcceptButton = apply;
            first.SelectedIndexChanged += delegate { Explain(); };
            second.SelectedIndexChanged += delegate { Explain(); };
            Explain();
        }

        string Chord()
        {
            return LayerShortcuts.Prefixes[first.SelectedIndex] + "+" + LayerShortcuts.Endings[second.SelectedIndex];
        }

        void Explain()
        {
            string hotkey = Chord();
            preview.Text = Key.Display(hotkey) + "    →    " + layer.Name;
            var copy = profile.Copy();
            copy.Layers[profile.Layers.IndexOf(layer)].Shortcut = hotkey;
            try
            {
                copy.Validate();
                bool modifier = LayerShortcuts.Modifiers.ContainsKey(LayerShortcuts.Prefix(hotkey));
                note.Text = (layer.TabMemory ? "在 Chrome 中仅对当前标签页生效，切回原标签页恢复。\n" :
                    layer.ChromeMemory ? "在 Chrome 中激活后，切出暂停，切回恢复。\n" :
                    "组合键全局生效，不依赖窗口识别，不会超时退出。\n") +
                    (modifier ? "组合键会取代应用原来的快捷键，请避开常用操作。" :
                    "单按前置键会在松开时生效，建议选择 Tab 等不常连打的键。");
                note.ForeColor = Ui.Muted;
                apply.Enabled = true;
            }
            catch (InvalidDataException e)
            {
                note.Text = e.Message;
                note.ForeColor = Ui.Red;
                apply.Enabled = false;
            }
        }
        void SaveShortcut()
        {
            if (!apply.Enabled) return;
            layer.Shortcut = Chord();
            if (manual.Checked) layer.Mode = MatchMode.Manual;
            DialogResult = DialogResult.OK;
        }
    }
}
