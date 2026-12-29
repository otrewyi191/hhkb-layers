using System;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    // Foreground-only preview. Uses ordinary window messages, no hooks or simulated input.
    internal sealed class TryoutDialog : Dialog
    {
        readonly Engine engine;
        readonly Label layer, display, detail;
        readonly Timer idle;
        readonly UiButton outline;
        readonly Layer outlineLayer;
        static bool IsPreviewable(Layer l) { return l.Maps.Count != 0; }

        internal TryoutDialog(Profile profile, Layer selected = null) : base("试按键盘",490,(profile.CycleEnabled ? 354 : 280) +
            (profile.Layers.Any(IsPreviewable) ? 54 : 0))
        {
            engine = new Engine(profile, ShowResult);
            Ui.Label(this,"试按键盘",22,13,265,40,21,true);
            layer = Ui.Label(this,"普通按键",235,15,229,35,14,true,Ui.Green);
            layer.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            Ui.Label(this,"仅在此窗口预览键盘映射，不发送快捷键。",22,56,447,27,14,false,Ui.Muted);
            var field = Ui.Panel(this,Ui.Pale,24,98,442,92);
            display = Ui.Label(field,"等待按键",6,6,430,45,21,true,Ui.Green);
            detail = Ui.Label(field,"先按触发键，再按层内按键",8,49,426,34,14,false,Ui.Muted);
            display.TextAlign = detail.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            if (profile.CycleEnabled)
            {
                detail.Text = "先点下方的切层按钮，再按 A 或 D 试试";
                SimulateButton("上一层",profile.PreviousKey,24);
                SimulateButton("下一层",profile.NextKey,252);
                Ui.Label(this,"按钮只模拟循环键。实际鼠标和手柄需启用映射后使用。",22,257,448,26,13,false,Ui.Muted);
            }
            else Ui.Label(this,"单按 Fn 若没有变化，通常是键盘未发送独立键码。",22,201,448,26,13,false,Ui.Muted);
            Ui.Label(this,"Esc 退出当前层，再按一次关闭试按窗口。",22,profile.CycleEnabled ? 294 : 231,448,26,13,false,Ui.Muted);
            outlineLayer = selected != null && IsPreviewable(selected) ? selected : profile.Layers.FirstOrDefault(IsPreviewable);
            if (outlineLayer != null)
            {
                detail.Text = outlineLayer.Shortcut == "" ? "点击下方的模拟按钮，再按层内按键" :
                    "按 " + Key.Display(outlineLayer.Shortcut) + " 进入或退出，再试层内按键";
                outline = Ui.Button(this,"模拟进入 " + outlineLayer.Name + " 层",23,profile.CycleEnabled ? 346 : 266,443,38,SimulateOutline,true);
                outline.TabStop = false;
            }
            idle = new Timer { Interval = 200 };
            idle.Tick += delegate { engine.Expire(Environment.TickCount); UpdateLayer(); };
            idle.Start();
        }
        void SimulateOutline()
        {
            ActiveControl = null;
            bool exit = engine.Current != null && engine.Current.Source == outlineLayer;
            engine.Reset();
            if (!exit)
            {
                engine.Preview(outlineLayer);
                display.Text = outlineLayer.Name;
                detail.Text = "按层内按键预览动作。模拟时不检查前台窗口。";
            }
            UpdateLayer();
        }
        void SimulateButton(string title,string id,int x)
        {
            var enabled = id != "" && engine.Triggers.Contains(Key.Codes[id]);
            var button = Ui.Button(this,title + "   " + (enabled ? Key.Titles[id] : "未启用"),x,205,214,38,() => {
                ActiveControl = null;
                int code = Key.Codes[id];
                engine.Down(code,false,false,Environment.TickCount);
                engine.Up(code);
                UpdateLayer();
            },enabled,!enabled);
            button.Enabled = enabled;
            button.TabStop = false;
        }

        void ShowResult(Stroke stroke)
        {
            string info = Key.Describe(stroke.Chord,previewOutline);
            display.Text = Key.Display(stroke.Chord);
            detail.Text = info.Length == 0 ? "将发送的按键" : info;
            if (engine.Current == null && (stroke.ExitAfter || (previewOutline && info.Length != 0))) detail.Text += "   ·   已退层，可输入文字";
        }
        bool previewOutline;
        int sequence;
        void UpdateLayer()
        {
            previewOutline = engine.Current != null && engine.Current.Source.Workflowy;
            if (outline != null) outline.Text = engine.Current != null && engine.Current.Source == outlineLayer ?
                "退出 " + outlineLayer.Name + " 模拟" : "模拟进入 " + outlineLayer.Name + " 层";
            string name = engine.Current == null ? "普通按键" : engine.Current.Name;
            if (sequence!=engine.Sequence)
            {
                sequence=engine.Sequence;
                if (sequence!=0)
                {
                    var options=engine.Current.Source.Maps.Where(b=>b.First!="" && Key.Codes[b.First]==sequence);
                    display.Text=Key.Titles[options.First().First]+"  →  …";
                    detail.Text=String.Join("    ",options.Select(b=>Key.Titles[b.Last]+" "+b.Description(previewOutline)));
                }
                else if (display.Text.EndsWith("→  …"))
                {
                    display.Text=name;
                    detail.Text="等待按键";
                }
            }
            if (layer.Text == name) return;
            layer.Text = name;
            if (engine.Current != null && engine.Current.Parent!=null)
            {
                display.Text = name;
                detail.Text = "再按 " + Key.Titles[engine.Current.Child.Key] + " 或 Esc 返回 " + engine.Current.Parent.Name;
            }
            else if (engine.Current != null && engine.Current.ByShortcut)
            {
                display.Text = name;
                detail.Text = "再按 " + Key.Display(engine.Current.Source.Shortcut) + " 或 Esc 退出";
            }
            else if (engine.Current != null && engine.Current.Position > 0)
            {
                display.Text = name;
                detail.Text = "已进入第 " + engine.Current.Position + " 个循环层，请按层内按键";
            }
            else if (engine.Current == null && detail.Text != "将发送的按键" && !detail.Text.EndsWith("已退层，可输入文字"))
            {
                display.Text = "普通输入";
                detail.Text = "当前没有激活的层";
            }
        }
        internal string PreviewText { get { return display.Text; } }
        protected override bool ProcessKeyPreview(ref Message m)
        {
            if (HandleMessage(m)) return true;
            return base.ProcessKeyPreview(ref m);
        }
        public override bool PreProcessMessage(ref Message m)
        {
            if (HandleMessage(m)) return true;
            return base.PreProcessMessage(ref m);
        }

        bool HandleMessage(Message m)
        {
            // Leave Alt accelerators and system-owned shortcuts to Windows.
            if (m.Msg != 0x100 && m.Msg != 0x101 &&
                !((m.Msg == 0x104 || m.Msg == 0x105) && (ModifierKeys & Keys.Control) != 0)) return false;
            int code = (int)m.WParam;
            bool up = m.Msg == 0x101 || m.Msg == 0x105;
            if (up) engine.Up(code);
            else
            {
                if (code == (int)Keys.Escape && engine.Current == null)
                {
                    if ((m.LParam.ToInt64() & (1L<<30)) == 0) Close();
                    return true;
                }
                bool repeat = (m.LParam.ToInt64() & (1L<<30)) != 0;
                if (!repeat)
                {
                    string id = Key.Keyboard.FirstOrDefault(k => Key.Codes[k] == code);
                    display.Text = id == null ? ((Keys)code).ToString() : Key.Titles[id];
                    detail.Text = engine.Triggers.Contains(code) ? "触发键" : "原按键";
                }
                bool pending=engine.Sequence!=0;
                engine.Down(code, ModifierKeys, repeat, Environment.TickCount);
                if (pending && engine.Sequence==0 && detail.Text=="原按键" && engine.Current!=null)
                {
                    display.Text="组合已取消";
                    detail.Text="未匹配双键，未执行单键动作";
                }
            }
            UpdateLayer();
            return true;
        }
        protected override void OnDeactivate(EventArgs e)
        {
            if (engine != null)
            {
                engine.Reset();
                UpdateLayer();
                display.Text = "等待按键";
                detail.Text = "先按触发键，再按层内按键";
            }
            base.OnDeactivate(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && idle != null) idle.Dispose();
            base.Dispose(disposing);
        }
    }
}
