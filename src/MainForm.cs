using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HHKB
{
    internal sealed class MainForm : Form
    {
        readonly string config;
        readonly Profile profile;
        Layer selected;
        WindowsInput input;
        readonly Label heading, status, tip, total, help;
        readonly UiButton scope, shortcut, vim, hints, children;
        readonly UiButton power, save, add, rename, remove, newMap, test, cycle;
        readonly Panel sidebar, maps;
        readonly ComboBox trigger, mode;
        readonly KeyboardView board;
        readonly LayerIndicator indicator = new LayerIndicator();
        readonly NotifyIcon tray;
        readonly Icon pausedIcon, readyIcon, activeIcon;
        readonly ContextMenuStrip menu;
        readonly ToolStripItem trayPower;
        readonly System.Windows.Forms.Timer refresh;
        bool syncing, dirty;
        Layout current, chromeState;
        int sequence, storedTabs;
        bool tabUnavailable;
        bool Running { get { return input != null; } }

        internal MainForm(Profile p, string file, bool preview = false)
        {
            config = file;
            profile = p;
            selected = profile.Layers[0];
            Text = "HHKB Layers 1.7";
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Font();
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Ui.White;
            ClientSize = Ui.Box(0,0,920,632).Size;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            DoubleBuffered = true;

            pausedIcon = MakeIcon(0);
            readyIcon = MakeIcon(1);
            activeIcon = MakeIcon(2);
            Icon = readyIcon;
            var mark = Ui.Panel(this,Ui.White,24,17,38,38);
            mark.Paint += (s,e) => Ui.Mark(e.Graphics,mark.Width,true);
            Ui.Label(this,"HHKB Layers",73,11,230,48,23,true);
            status = Ui.Label(this,"",311,17,342,36,14,true,Ui.Muted);
            status.TextAlign = ContentAlignment.MiddleRight;
            save = Ui.Button(this,"保存配置",674,17,100,37,() => SaveChanges(),false,true);
            power = Ui.Button(this,"启用映射",786,17,110,37,Toggle,true);
            Ui.Panel(this, Ui.Line,0,71,920,1);
            var bar = Ui.Panel(this,Ui.Pale,0,72,196,560);
            Ui.Panel(this,Ui.Line,196,72,1,560);
            Ui.Label(bar,"按键层",18,16,83,34,15,true);
            add = Ui.Button(bar,"＋ 新建",100,15,80,34,AddLayer);
            sidebar = Ui.Panel(bar,Ui.Pale,12,60,183,244);
            sidebar.AutoScroll = true;
            cycle = Ui.Button(bar,"循环设置",18,315,158,35,EditCycle,true);
            test = Ui.Button(bar,"试按键盘",18,360,158,35,Tryout,false,true);
            hints = Ui.Button(bar,"浮窗设置",18,404,158,35,EditIndicator,false,true);
            help = Ui.Label(bar,"",18,448,164,38,13,false,Ui.Muted);
            help.TextAlign = ContentAlignment.TopLeft;
            Ui.Label(bar,"Esc  退出当前层",18,482,168,23,13,true,Ui.Green);
            Ui.Button(bar,"最小化到托盘",18,511,158,34,ToTray,false,true);

            heading = Ui.Label(this,"",219,84,161,40,21,true);
            shortcut = Ui.Button(this,"切层组合键",386,87,173,34,EditShortcut,true);
            scope = Ui.Button(this,"应用与网页",570,87,153,34,EditRules,false,true);
            rename = Ui.Button(this,"重命名",731,87,90,32,Rename);
            remove = Ui.Button(this,"删除",830,87,64,32,DeleteLayer);
            remove.ForeColor = Ui.Red;
            Ui.Label(this,"直达键",219,132,70,30);
            trigger = SwitchPicker.Create(this,293,133,225,"直达键",selected.Trigger);
            Ui.Label(this,"直达方式",555,132,86,30);
            mode = Ui.Choice(this,new[] { "按住进入，松开退出", "单按切换，再按退出" },643,133,251,"激活方式");
            trigger.SelectedIndexChanged += delegate { ChangeTrigger(); };
            mode.SelectedIndexChanged += delegate {
                if (!syncing) { selected.Toggle = mode.SelectedIndex == 1; Changed(); }
            };
            tip = Ui.Label(this,"",219,170,675,30,13,false,Ui.Muted);
            board = new KeyboardView { Bounds = Ui.Box(219,207,676,184), Pick = Edit, Hint = Hint };
            Controls.Add(board);
            total = Ui.Label(this,"",219,402,138,31,15,true);
            children = Ui.Button(this,"子层设置",360,401,93,33,()=>EditChild(null),false,true);
            vim = Ui.Button(this,"套用 Vim",462,401,93,33,ApplyVim,false,true);
            Ui.Label(this,"点击键帽或下方映射进行编辑",564,403,219,30,13,false,Ui.Muted).TextAlign = ContentAlignment.MiddleRight;
            newMap = Ui.Button(this,"＋ 添加映射",790,401,107,33, () => Edit(null));
            Ui.Panel(this,Ui.Line,220,440,675,1);
            maps = Ui.Panel(this,Ui.White,219,450,680,165);
            maps.AutoScroll = true;
            menu = new ContextMenuStrip();
            menu.Items.Add("打开设置",null,(s,e) => Restore());
            trayPower = menu.Items.Add("启用映射",null,(s,e) => Toggle());
            menu.Items.Add("退出",null,(s,e) => Close());
            tray = new NotifyIcon { Icon = pausedIcon, ContextMenuStrip = menu };
            tray.DoubleClick += delegate { Restore(); };
            refresh = new System.Windows.Forms.Timer { Interval = 110 };
            refresh.Tick += delegate { CheckState(); };
            Bind();
            if (!preview)
            {
                tray.Visible = true;
                refresh.Start();
                Microsoft.Win32.SystemEvents.SessionSwitch += OnSession;
                Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
                FormClosed += delegate {
                    Microsoft.Win32.SystemEvents.SessionSwitch -= OnSession;
                    Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
                };
            }
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        static Icon MakeIcon(int state)
        {
            using (var bmp = new Bitmap(48,48))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    Ui.Mark(g,48,state > 0);
                    if (state == 2) g.FillEllipse(Brushes.Orange,28,0,20,20);
                }
                IntPtr handle = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
        static void ClearPanel(Panel panel)
        {
            while (panel.Controls.Count != 0) panel.Controls[0].Dispose();
        }
        void Bind()
        {
            syncing = true;
            heading.Text = selected.Name;
            vim.Visible = selected.Workflowy;
            shortcut.Text = selected.Shortcut == "" ? "＋ 切层组合键" : "组合键   " + Key.Display(selected.Shortcut);
            scope.Text = selected.Mode == MatchMode.Global ? "应用与网页" : "应用与网页  ·  " + selected.Rules.Count;
            trigger.SelectedIndex = Array.IndexOf(SwitchPicker.Keys,selected.Trigger);
            mode.SelectedIndex = selected.Trigger == "" ? -1 : selected.Toggle ? 1 : 0;
            board.Layer = selected;
            board.Invalidate();
            total.Text = "按键映射  ·  " + selected.Maps.Count;
            sidebar.SuspendLayout();
            int scroll = -sidebar.AutoScrollPosition.Y;
            sidebar.AutoScrollPosition = Point.Empty;
            ClearPanel(sidebar);
            UiButton chosen = null;
            for (int i = 0; i < profile.Layers.Count; i++)
            {
                Layer l = profile.Layers[i];
                var btn = Ui.Button(sidebar,l.Name,0,62*i,162,57,() => { selected = l; Bind(); });
                string hotkey = l.Trigger == "" ? "" : Key.Titles[l.Trigger] + (l.Toggle ? "  ·  切换" : "  ·  按住");
                if (l.Trigger == "Mouse4" || l.Trigger == "Mouse5")
                    hotkey = (l.Trigger == "Mouse4" ? "侧键 1" : "侧键 2") + (l.Toggle ? "  ·  切换" : "  ·  按住");
                btn.Subtitle = l.Maps.Count == 0 ? "空层，暂时跳过" :
                    l.Shortcut != "" ? Key.Display(l.Shortcut) :
                    l.Mode == MatchMode.Automatic ? "自动  ·  " + l.Rules.Count + " 个条件" :
                    profile.InCycle(l) ? "循环 " + (profile.Playable.ToList().IndexOf(l)+1) +
                        (l.Trigger == "" ? "" : "  ·  " + Key.Titles[l.Trigger]) :
                    hotkey.Length > 0 ? hotkey : "未启用";
                btn.Selected = selected == l;
                if (btn.Selected) chosen = btn;
            }
            sidebar.ResumeLayout(true);
            sidebar.AutoScrollPosition = new Point(0,scroll);
            if (chosen != null) sidebar.ScrollControlIntoView(chosen);
            maps.SuspendLayout();
            maps.AutoScrollPosition = Point.Empty;
            ClearPanel(maps);
            for (int i = 0; i < selected.Maps.Count; i++)
            {
                Binding b = selected.Maps[i];
                var btn = Ui.Button(maps, b.Caption + "  " + Key.Display(b.To),
                    i%2*337, i/2*33,320,30,() => Edit(b.Key));
                btn.Map = b;
                btn.Workflowy = selected.Workflowy;
            }
            if (selected.Maps.Count == 0) Ui.Label(maps,"点击上方的白色键帽，设置第一条映射。",2,8,500,32,14,false,Ui.Muted);
            maps.ResumeLayout(true);
            syncing = false;
            UpdateStatus();
        }

        void Changed()
        {
            dirty = true;
            Bind();
        }
        void ChangeTrigger()
        {
            if (syncing || trigger.SelectedIndex < 0) return;
            string before = selected.Trigger;
            selected.Trigger = SwitchPicker.Keys[trigger.SelectedIndex];
            try { profile.Validate(); }
            catch (Exception e)
            {
                selected.Trigger = before;
                Bind();
                MessageBox.Show(this,e.Message,"请更换触发键");
                return;
            }
            Changed();
        }

        void Hint(string key)
        {
            Binding b = selected.Maps.FirstOrDefault(x => x.Key == key);
            var child=selected.Children.FirstOrDefault(c=>c.Key==key);
            if (key == "Fn") tip.Text = "Fn 由键盘固件处理。若单按没有键码，Windows 无法将它用作触发键。";
            else if (key == "Esc") tip.Text = "Esc 用于退出当前层。没有激活层时，Esc 保持原功能。";
            else if (key == "Delete" && b == null) tip.Text = "若已把 Delete 拨成退格，请从「添加映射」中选择 Backspace。";
            else if (b != null) tip.Text = b.Caption + "    →    " + Key.Display(b.To) + "     " + b.Description(selected.Workflowy);
            else if (child!=null) tip.Text=Key.Titles[key]+" 进入「"+child.Name+"」子层，再按一次或按 Esc 返回。点击此键设置子层。";
            else if (key!=null && selected.Maps.Any(m=>m.First==key))
                tip.Text = String.Join("    ",selected.Maps.Where(m=>m.First==key).Select(m=>m.Caption+"  "+m.Description(selected.Workflowy)));
            else if (selected.Maps.Count == 0) tip.Text = "此层还没有映射，启用时会跳过。";
            else if (selected.Workflowy && selected.Maps.Any(m=>m.To=="Ctrl+Shift+Backspace"))
                tip.Text = (selected.Shortcut=="" ? "" : Key.Display(selected.Shortcut)+" 切层。") +
                    selected.Maps.First(m=>m.To=="Ctrl+Shift+Backspace").Caption + " 删除节点及子项。" +
                    (selected.Children.Count>0 ? Key.Titles[selected.Children[0].Key]+" 进出「"+selected.Children[0].Name+"」子层。" : "")+
                    (selected.TabMemory ? "切回原标签页恢复。" : selected.ChromeMemory ? "切回 Chrome 恢复原层。" : "Esc 返回上一级。");
            else if (selected.Shortcut != "") tip.Text = "按 " + Key.Display(selected.Shortcut) +
                " 进入或退出本层。Esc 恢复普通输入。" +
                (selected.TabMemory ? "切回原标签页恢复。" : selected.ChromeMemory ? "切回 Chrome 恢复原层。" : selected.Mode == MatchMode.Automatic ? "此层还启用了自动进入。" : "组合键在所有窗口生效。");
            else if (selected.Mode == MatchMode.Automatic)
                tip.Text = "匹配后自动进入，离开恢复原层。按 Esc 暂停本次匹配，方便打字。";
            else if (selected.Mode == MatchMode.Manual)
                tip.Text = selected.Trigger != "" || profile.InCycle(selected) ? "仅在匹配的应用或网页中响应直达键和循环键。"
                    : "请设置直达键、加入循环，或在「应用与网页」中改为自动进入。";
            else if (profile.InCycle(selected))
            {
                string a = profile.NextKey == "" ? "" : Key.Titles[profile.NextKey] + " 切到下一层";
                string bText = profile.PreviousKey == "" ? "" : Key.Titles[profile.PreviousKey] + " 切到上一层";
                tip.Text = String.Join("，",new[] { a,bText }.Where(s => s != "")) + "。Esc 返回普通输入。";
            }
            else if (selected.Trigger == "") tip.Text = "设置切层组合键、直达键、循环或自动进入。";
            else if (Key.Codes[selected.Trigger] >= Key.PadBase) tip.Text = "读取第一个 XInput 手柄，游戏仍会收到原按键。15 秒无操作后自动退出该层。";
            else if (Key.Codes[selected.Trigger] >= Key.Mouse1) tip.Text = "该侧键的原功能会被占用。15 秒无操作后自动退出该层。";
            else if (selected.Toggle) tip.Text = "单按 " + Key.Titles[selected.Trigger] + " 切换层，原功能停用。15 秒无操作后自动退出。";
            else tip.Text = "单按 " + Key.Titles[selected.Trigger] + " 松开后保留原功能。按住时，绿色按键执行映射。";
        }
        void AddLayer()
        {
            using (var dialog = new NewLayerDialog(profile,selected))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    selected = profile.Layers.Last();
                    Changed();
                }
        }
        void EditCycle()
        {
            using (var dialog = new CycleDialog(profile))
                if (dialog.ShowDialog(this) == DialogResult.OK) Changed();
        }
        void EditIndicator()
        {
            using (var dialog = new IndicatorDialog(profile,selected))
                if (dialog.ShowDialog(this) == DialogResult.OK) Changed();
        }
        void EditChild(string key)
        {
            if (!selected.Maps.Any(b=>b.First!=""))
            {
                MessageBox.Show(this,"请先点击「添加映射」，为双键选择第一键和第二键。再到这里将同一第一键的操作设为子层。","子层设置");
                return;
            }
            using (var dialog=new SubLayerDialog(profile,selected,key))
                if (dialog.ShowDialog(this)==DialogResult.OK) Changed();
        }
        void ApplyVim()
        {
            var draft=profile.Copy();
            var layer=draft.Layers[profile.Layers.IndexOf(selected)];
            var preset=Profile.WorkflowyVimLayer();
            layer.Maps=preset.Maps;
            layer.Children=preset.Children;
            try { draft.Validate(); }
            catch (InvalidDataException e) { Warn("无法套用 Vim",e.Message); return; }
            if (MessageBox.Show(this,"用 Vim 预设替换「"+selected.Name+"」的全部层内映射？切层组合键和应用条件会保留。\n\nX 将删除当前节点及子项。若有多选，可能同时删除多项。",
                "套用 Workflowy · Vim",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            selected.Maps=layer.Maps;
            selected.Children=layer.Children;
            Changed();
        }
        void EditRules()
        {
            using (var dialog = new MatchDialog(profile,selected))
                if (dialog.ShowDialog(this) == DialogResult.OK) Changed();
        }
        void EditShortcut()
        {
            using (var dialog = new ShortcutDialog(profile,selected))
                if (dialog.ShowDialog(this) == DialogResult.OK) Changed();
        }
        void Rename()
        {
            string name = Dialog.EditName(this,selected.Name);
            if (name != null && profile.Layers.Any(l => l != selected && l.Name == name))
            {
                MessageBox.Show(this,"这个名称已经在使用，请为按键层选择不同的名称。","重命名");
                return;
            }
            if (name != null) { selected.Name = name; Changed(); }
        }
        void DeleteLayer()
        {
            if (MessageBox.Show(this,"删除「" + selected.Name + "」和它的全部映射？","删除按键层",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            profile.Layers.Remove(selected);
            profile.Renumber();
            selected = profile.Layers[0];
            Changed();
        }
        void Edit(string key)
        {
            if (Running) { tip.Text = "请先暂停映射，再编辑按键。"; return; }
            if (key!=null && selected.Maps.Any(b=>b.First==key)) { EditChild(key); return; }
            using (var dialog = new MappingDialog(profile, selected, key))
                if (dialog.ShowDialog(this) == DialogResult.OK) Changed();
            Hint(null);
        }
        void Tryout()
        {
            try
            {
                using (var dialog = new TryoutDialog(profile,selected)) dialog.ShowDialog(this);
            }
            catch (InvalidOperationException ex) { Warn("请先配置按键层", ex.Message); }
        }
        bool SaveChanges()
        {
            try
            {
                if (dirty || !File.Exists(config)) profile.Save(config);
                dirty = false;
                UpdateStatus();
                return true;
            }
            catch (Exception ex) { Warn("保存失败", ex.Message); return false; }
        }
        void Toggle()
        {
            if (Running) { Pause(); return; }
            try
            {
                var next = new WindowsInput(profile);
                if (!SaveChanges()) { next.Dispose(); return; }
                try { next.Start(); }
                catch { next.Dispose(); throw; }
                input = next;
                UpdateStatus();
            }
            catch (Exception ex) { Warn("未启用映射", ex.Message); }
        }
        void Pause()
        {
            if (input != null) input.Dispose();
            input = null;
            current = chromeState = null;
            storedTabs=0;
            tabUnavailable=false;
            indicator.Hide();
            UpdateStatus();
        }
        void Warn(string title,string message)
        {
            Restore();
            MessageBox.Show(this,message,title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        void CheckState()
        {
            if (!Running) return;
            if (input.Error != null)
            {
                string msg = input.Error;
                Pause();
                Warn("映射已暂停",msg);
                return;
            }
            Layout active = input.Active;
            Layout parked = input.ChromeState;
            int first = input.Sequence;
            if (active != current || first != sequence || parked!=chromeState || storedTabs!=input.StoredTabs ||
                tabUnavailable!=input.TabUnavailable)
            {
                tabUnavailable=input.TabUnavailable;
                current = active;
                chromeState=parked;
                storedTabs=input.StoredTabs;
                sequence = first;
                if (active != null)
                {
                    if (profile.ShowIndicator) indicator.Display(active,profile,first);
                    if (selected != active.Source) { selected = active.Source; Bind(); return; }
                }
                else indicator.Hide();
                UpdateStatus();
            }
        }
        void UpdateStatus()
        {
            bool run = Running;
            if (!run) status.Text = dirty ? "●  已暂停   ·   未保存" : "●  已暂停";
            else if (current==null && chromeState!=null) status.Text = "●  Chrome 已暂存   " + chromeState.Name;
            else if (current==null && tabUnavailable) status.Text = "●  普通输入   ·   未识别 Chrome 标签页";
            else if (current==null && storedTabs!=0) status.Text = "●  普通输入   ·   已暂存 "+storedTabs+" 份标签页状态";
            else status.Text = current == null ? "●  已启用" : (current.Automatic ? "●  自动进入   " : "●  当前层   ") + current.Name;
            status.ForeColor = run ? Ui.Green : Ui.Muted;
            power.Text = run ? "暂停映射" : "启用映射";
            trayPower.Text = power.Text;
            tray.Text = "HHKB Layers    " + status.Text;
            tray.Icon = !run ? pausedIcon : current == null ? readyIcon : activeIcon;
            save.Enabled = !run && (dirty || !File.Exists(config));
            trigger.Enabled = cycle.Enabled = rename.Enabled = newMap.Enabled = test.Enabled = scope.Enabled = shortcut.Enabled = vim.Enabled = hints.Enabled = children.Enabled = !run;
            mode.Enabled = !run && selected.Trigger != "";
            cycle.Text = profile.CycleEnabled ? "循环设置  ·  " + profile.Playable.Count() + " 层" : "循环设置";
            add.Enabled = !run && profile.Layers.Count < 12;
            remove.Enabled = !run && profile.Layers.Count > 1;
            help.Text = run ? "暂停后可编辑映射。\n关闭窗口即退出。" :
                "启用时会保存配置。\n关闭窗口即退出。";
            Hint(null);
        }

        void OnSession(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) PauseAsync();
        }
        void OnPower(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) PauseAsync();
        }
        void PauseAsync()
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)Pause);
        }
        void ToTray() { Hide(); }
        void Restore() { Show(); WindowState = FormWindowState.Normal; Activate(); }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) ToTray();
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (dirty && e.CloseReason == CloseReason.UserClosing)
            {
                Restore();
                var choice = MessageBox.Show(this,"退出前保存按键映射？","HHKB Layers",MessageBoxButtons.YesNoCancel);
                if (choice == DialogResult.Cancel || (choice == DialogResult.Yes && !SaveChanges())) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (input != null) { input.Dispose(); input = null; }
                indicator.Dispose();
                refresh.Dispose();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                pausedIcon.Dispose(); readyIcon.Dispose(); activeIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
