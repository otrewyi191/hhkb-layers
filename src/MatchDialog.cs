using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HHKB
{
    internal sealed class MatchDialog : Dialog
    {
        readonly Profile profile;
        readonly Layer layer;
        readonly ComboBox mode, kind;
        readonly CheckBox remember;
        readonly ListBox rules;
        readonly TextBox value;
        readonly Label hint, summary;
        readonly UiButton select, detect, remove, add, accept;
        bool reading;

        internal MatchDialog(Profile profile, Layer layer) : base("应用与网页",602,layer.Workflowy ? 622 : 554)
        {
            this.profile = profile;
            this.layer = layer;
            Ui.Label(this,"应用与网页",21,12,192,41,21,true);
            Ui.Label(this,layer.Name,213,14,364,38,15,true,Ui.Green).TextAlign = ContentAlignment.MiddleRight;
            Ui.Label(this,"进入方式",23,67,103,30,14,true);
            mode = Ui.Choice(this,new[] { "不限制，手动切层", "仅在匹配时允许直达键和循环键进入", "匹配后自动进入，离开后恢复原层" },
                127,68,449,"进入方式");
            mode.SelectedIndex = (int)layer.Mode;
            summary = Ui.Label(this,"",23,105,553,29,13,false,Ui.Muted);
            mode.SelectedIndexChanged += delegate { Explain(); };
            Ui.Panel(this,Ui.Line,25,144,551,1);
            Ui.Label(this,"匹配条件",23,154,156,33,15,true);
            Ui.Label(this,"任意一条满足即可",334,154,243,33,13,false,Ui.Muted).TextAlign = ContentAlignment.MiddleRight;
            rules = new ListBox { Bounds = Ui.Box(25,193,551,114), IntegralHeight=false, HorizontalScrollbar=true,
                AccessibleName="匹配条件", BorderStyle=BorderStyle.FixedSingle, ForeColor=Ui.Ink, Font=Ui.Font(15) };
            Controls.Add(rules);
            foreach (var rule in layer.Rules) rules.Items.Add(new WindowRule(rule.Kind,rule.Value));
            kind = Ui.Choice(this,WindowRule.Labels,25,322,149,"条件类型");
            value = new TextBox { Bounds=Ui.Box(185,322,304,30), Font=Ui.Font(15), MaxLength=512, AccessibleName="条件值" };
            Controls.Add(value);
            add = Ui.Button(this,"添加",499,318,77,35,AddRule,true);
            select = Ui.Button(this,"选择 EXE",25,362,102,34,ChooseProgram,false,true);
            detect = Ui.Button(this,"3 秒识别",137,362,105,34,CaptureTarget,false,true);
            remove = Ui.Button(this,"移除选中项",455,362,120,34,RemoveRule);
            remove.ForeColor = Ui.Red;
            remove.Enabled = false;
            rules.SelectedIndexChanged += delegate { remove.Enabled = !reading && rules.SelectedIndex >= 0; };
            kind.SelectedIndexChanged += delegate { value.Clear(); Explain(); };
            hint = Ui.Label(this,"",23,404,554,45,13,false,Ui.Muted);
            Ui.Label(this,"优先级从高到低为网页路径、域名、标题、进程。同分时取列表靠前的层。",23,449,554,30,13,false,Ui.Muted);
            int bottom=493;
            if (layer.Workflowy)
            {
                Ui.Panel(this,Ui.Line,25,487,551,1);
                remember=SwitchPicker.Check(this,"离开 Chrome 时暂停此层，切回时恢复之前的主层或子层",25,496,552,layer.RememberChrome);
                Ui.Label(this,"Chrome 的所有窗口和标签页共享状态。只在本次启用期间记忆。",23,524,555,27,13,false,Ui.Muted);
                remember.CheckedChanged+=delegate { Explain(); };
                bottom+=68;
            }
            CancelButton = Ui.Button(this,"取消",372,bottom,88,37,Close);
            accept = Ui.Button(this,"确定",473,bottom,103,37,Save,true);
            AcceptButton = accept;
            value.KeyDown += (sender,args) => {
                if (args.KeyCode == Keys.Enter) { args.SuppressKeyPress = true; AddRule(); }
            };
            Explain();
        }

        void Explain()
        {
            summary.Text = new[] { "已保存的条件将保留，但不会参与匹配。", "直达或循环进入后，切出匹配范围时退出。切层组合键始终全局生效。",
                "按 Esc 暂停本次自动进入。用组合键选中的层优先，切换窗口仍会保留。" }[mode.SelectedIndex];
            if (remember!=null && remember.Checked)
                summary.Text = new[] { "手动切层。Chrome 记忆只看进程名，无需添加匹配条件。",
                    "直达键和循环键仍受匹配条件限制。组合键进入时可记住 Chrome 状态。",
                    "自动进入的层切回时需重新匹配。组合键进入的层直接恢复。" }[mode.SelectedIndex];
            select.Enabled = kind.SelectedIndex == 0 && !reading;
            hint.ForeColor = Ui.Muted;
            hint.Text = new[] {
                "输入进程名（例如 Code.exe），或点击「3 秒识别」后切换到目标软件。只保存文件名。",
                "输入域名或路径，如 github.com/team。域名含子域名，路径按完整段匹配。识别仅填写域名，无法读取地址栏时可使用标题条件。",
                "匹配窗口标题中出现的文字，忽略大小写。建议输入稳定、独特的关键词。",
                "匹配独立的标题片段。例如「项目 - Workflowy - Chrome」中的 Workflowy。"
            }[kind.SelectedIndex];
        }
        void Error(string text) { hint.ForeColor=Ui.Red; hint.Text=text; }
        void RemoveRule()
        {
            if (rules.SelectedIndex >= 0) rules.Items.RemoveAt(rules.SelectedIndex);
        }
        void ChooseProgram()
        {
            using (var dialog = new OpenFileDialog { Filter = "应用程序 (*.exe)|*.exe", RestoreDirectory = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) value.Text = Path.GetFileName(dialog.FileName);
        }
        async void CaptureTarget()
        {
            if (reading) return;
            reading = true;
            kind.Enabled = mode.Enabled = add.Enabled = select.Enabled = remove.Enabled = detect.Enabled =
                accept.Enabled = value.Enabled = false;
            try
            {
                for (int i=3;i>0;i--)
                {
                    hint.Text = "请切换到目标窗口，" + i + " 秒后读取。识别结束后请切回本窗口。";
                    hint.ForeColor = Ui.Green;
                    await Task.Delay(1000);
                    if (IsDisposed) return;
                }
                IntPtr handle = Native.GetForegroundWindow();
                string app = Native.ProcessFile(handle);
                if (app.Length == 0) { Error("没有识别到其他应用。请重试或手动填写。"); return; }
                string found = app;
                if (kind.SelectedIndex == (int)MatchKind.Website)
                {
                    if (!ForegroundMonitor.IsBrowser(app))
                    { Error("当前软件不支持读取地址栏。请使用应用进程或标题条件。"); return; }
                    var lookup = Task.Run(() => new AddressBar().Read(handle));
                    if (await Task.WhenAny(lookup,Task.Delay(2200)) != lookup || lookup.Result == null)
                    {
                        if (!IsDisposed) Error("无法读取地址栏。请点一下网页正文后重试，或手动填写域名、改用标题条件。");
                        return;
                    }
                    found = lookup.Result.IdnHost;
                }
                else if (kind.SelectedIndex != (int)MatchKind.Application) found = Native.Caption(handle);
                if (IsDisposed) return;
                if (Native.GetForegroundWindow() != handle || found.Length == 0)
                { Error("窗口已变化或内容不可用，请重试。"); return; }
                value.Text = found;
                hint.Text = "已填入识别结果。请检查内容后点击「添加」。";
            }
            finally
            {
                if (!IsDisposed)
                {
                    reading = false;
                    kind.Enabled = mode.Enabled = add.Enabled = detect.Enabled = accept.Enabled = value.Enabled = true;
                    select.Enabled = kind.SelectedIndex == 0;
                    remove.Enabled = rules.SelectedIndex >= 0;
                }
            }
        }
        void AddRule()
        {
            try
            {
                var rule = new WindowRule((MatchKind)kind.SelectedIndex,value.Text);
                if (rules.Items.Cast<WindowRule>().Any(r => r.Kind == rule.Kind && r.Value == rule.Value))
                { Error("这条条件已经在列表中。"); return; }
                rules.SelectedIndex = rules.Items.Add(rule);
                value.Clear();
                if (mode.SelectedIndex == 0) mode.SelectedIndex = (int)MatchMode.Automatic;
                Explain();
            }
            catch (Exception e) { Error(e.Message); }
        }
        void Save()
        {
            if (reading) return;
            if (value.Text.Trim().Length > 0)
            {
                AddRule();
                if (value.Text.Length > 0) return;
            }
            var draft = profile.Copy();
            Layer change = draft.Layers[profile.Layers.IndexOf(layer)];
            change.Mode = (MatchMode)mode.SelectedIndex;
            if (remember!=null) change.RememberChrome=remember.Checked;
            change.Rules = rules.Items.Cast<WindowRule>().ToList();
            try { draft.Validate(); }
            catch (InvalidDataException e) { Error(e.Message); return; }
            layer.Mode = change.Mode;
            layer.RememberChrome = change.RememberChrome;
            layer.Rules = change.Rules;
            DialogResult = DialogResult.OK;
        }
    }
}
