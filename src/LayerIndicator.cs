using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    // Topmost, click-through and never activated. Drawing and paging stay on the UI thread.
    internal sealed class LayerIndicator : Form
    {
        readonly Timer pages = new Timer { Interval=5500 };
        readonly Color mint=Color.FromArgb(156,240,211), subdued=Color.FromArgb(189,207,209);
        readonly Color tile=Color.FromArgb(48,71,78), line=Color.FromArgb(64,85,90);
        string name, mode, first, escape;
        internal sealed class Hint
        {
            internal string Caption, Description;
            internal bool Group, Danger;
        }
        int columns, capacity, page;
        Hint[] entries = new Hint[0];
        internal int EntryCount { get { return entries.Length; } }
        internal int PageCount { get { return capacity==0 ? 1 : Math.Max(1,(entries.Length+capacity-1)/capacity); } }
        internal LayerIndicator()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Ui.Ink;
            DoubleBuffered = true;
            pages.Tick += delegate { page=(page+1)%PageCount; Invalidate(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00080000 | 0x20;
                return cp;
            }
        }
        static int Measure(string text, Font font)
        {
            return TextRenderer.MeasureText(text,font,Size.Empty,TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        }
        internal static IEnumerable<Hint> Items(Layer layer,SubLayer child,int sequence)
        {
            var shown=new HashSet<string>();
            foreach (var b in layer.Maps)
            {
                if (child!=null && b.First!=child.Key) continue;
                if (sequence!=0 && (b.First=="" || Key.Codes[b.First]!=sequence)) continue;
                var nested=child==null ? layer.Children.FirstOrDefault(c=>c.Key==b.First) : null;
                if (nested!=null)
                {
                    if (shown.Add(nested.Key)) yield return new Hint { Caption=Key.Titles[nested.Key],
                        Description=nested.Name+"子层", Group=true };
                    continue;
                }
                yield return new Hint { Caption=child==null ? b.Caption : Key.Titles[b.Last],
                    Description=b.Description(layer.Workflowy), Group=child==null && b.First!="",
                    Danger=b.To=="Ctrl+Shift+Backspace" };
            }
        }
        internal void Configure(Layer layer, string entry, bool hints, int opacity, int sequence, Rectangle area, SubLayer child=null)
        {
            pages.Stop();
            page=0;
            name=layer.Name+(child==null ? "" : " › "+child.Name);
            escape=child==null ? "Esc 退出" : Key.Titles[child.Key]+" / Esc 返回";
            mode=child==null ? entry : Key.Titles[child.Key];
            entries = hints ? Items(layer,child,sequence).ToArray() : new Hint[0];
            first=sequence!=0 && entries.Length>0 ? Key.Titles[layer.Maps.First(b=>b.First!="" && Key.Codes[b.First]==sequence).First] : "";
            if (first!="") mode=first+"  →  等待第二键";
            Opacity=opacity/100.0;
            int maxWidth=Math.Max(1,area.Width-Ui.S(44));
            int maxHeight=Math.Max(1,area.Height-Ui.S(44));
            int maxRows=Math.Max(1,Math.Min(12,(maxHeight-Ui.S(85))/Ui.S(28)));
            int cell=Ui.S(166);
            foreach (var b in entries)
                cell=Math.Max(cell,KeyWidth(b)+Measure(b.Description,Ui.Font(13))+Ui.S(27));
            columns=entries.Length>1 && maxWidth>=2*cell+Ui.S(32) ? 2 : 1;
            capacity=columns*maxRows;
            int rows=Math.Min(maxRows,(entries.Length+columns-1)/columns);
            int head=Measure(name,Ui.Font(16,true))+Measure(mode,Ui.Font(13,true))+Measure(escape,Ui.Font(12))+Ui.S(83);
            int width=Math.Max(head,rows==0 ? Ui.S(275) : Math.Max(Ui.S(344),columns*cell+Ui.S(32)));
            int height=rows==0 ? Ui.S(44) : Ui.S(57+28*rows+(PageCount>1 ? 25 : 0));
            ClientSize=new Size(Math.Min(width,maxWidth),Math.Min(height,maxHeight));
            Location=new Point(area.Right-Width-Ui.S(22),area.Bottom-Height-Ui.S(22));
            Invalidate();
            if (PageCount>1 && Visible) pages.Start();
        }
        internal void Display(Layout layout, Profile profile, int sequence)
        {
            string entry = layout.ByShortcut ? Key.Display(layout.Source.Shortcut) :
                layout.Automatic ? "自动" : layout.Position>0 ? layout.Position+" / "+profile.Playable.Count() :
                Key.Titles[layout.Source.Trigger];
            Configure(layout.Source,entry,profile.ShowHints,profile.IndicatorOpacity,sequence,
                Screen.FromPoint(Cursor.Position).WorkingArea,layout.Child);
            if (!Visible) Show();
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && PageCount>1) pages.Start(); else pages.Stop();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) pages.Dispose();
            base.Dispose(disposing);
        }
        int KeyWidth(Hint b)
        {
            return Math.Max(Ui.S(30),Measure(b.Caption,Ui.Font(12,true))+Ui.S(15));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int pad=Ui.S(16), w=ClientSize.Width, h=ClientSize.Height;
            int right=w-pad-Measure(escape,Ui.Font(12))-Ui.S(3);
            int badge=Math.Max(Ui.S(30),Math.Min(right/2,Measure(mode,Ui.Font(13,true))+Ui.S(17)));
            Ui.Fill(g,first=="" ? tile : Ui.Amber,new Rectangle(pad,Ui.S(10),badge,Ui.S(24)),Ui.S(6));
            Ui.Text(g,mode,Ui.Font(13,true),first=="" ? mint : Ui.Gold,new Rectangle(pad,0,badge,Ui.S(44)),true);
            int left=pad+badge+Ui.S(11);
            Ui.Text(g,name,Ui.Font(16,true),Ui.White,new Rectangle(left,0,Math.Max(1,right-left),Ui.S(44)));
            Ui.Text(g,escape,Ui.Font(12),subdued,new Rectangle(right,0,w-right-pad,Ui.S(44)),true);
            if (entries.Length==0) return;
            using (var pen=new Pen(line)) g.DrawLine(pen,pad,Ui.S(44),w-pad,Ui.S(44));
            int colWidth=(w-2*pad)/columns;
            int count=Math.Min(capacity,entries.Length-page*capacity);
            for (int i=0;i<count;i++)
            {
                var b=entries[page*capacity+i];
                bool danger=b.Danger;
                int x=pad+(i%columns)*colWidth, y=Ui.S(51+28*(i/columns));
                int key=Math.Min(KeyWidth(b),colWidth/2);
                var cap=new Rectangle(x,y,key,Ui.S(22));
                Ui.Fill(g,danger ? Color.FromArgb(98,58,56) : tile,cap,Ui.S(5));
                var accent=danger ? Color.FromArgb(255,180,165) : b.Group ? Ui.Amber : mint;
                Ui.Text(g,b.Caption,Ui.Font(12,true),accent,cap,true);
                Ui.Text(g,b.Description,Ui.Font(13),danger ? accent : Ui.White,
                    new Rectangle(x+key+Ui.S(10),y,Math.Max(1,colWidth-key-Ui.S(14)),cap.Height));
            }
            if (PageCount>1)
                Ui.Text(g,"快捷键   "+(page+1)+" / "+PageCount+"    ·    自动翻页",Ui.Font(12),subdued,
                    new Rectangle(0,h-Ui.S(30),w,Ui.S(23)),true);
        }
    }

    internal sealed class IndicatorDialog : Dialog
    {
        readonly CheckBox show, hints;
        readonly TrackBar slider;
        readonly Label amount;
        readonly LayerIndicator preview = new LayerIndicator();
        readonly Layer layer;
        readonly UiButton sample;
        internal IndicatorDialog(Profile profile, Layer layer) : base("浮窗设置",464,365)
        {
            this.layer=layer;
            Ui.Label(this,"浮窗设置",22,13,405,40,21,true);
            Ui.Label(this,"在屏幕右下角显示当前层，退出该层后自动隐藏。",23,57,417,26,14,false,Ui.Muted);
            show=SwitchPicker.Check(this,"显示当前层浮窗",26,96,409,profile.ShowIndicator);
            hints=SwitchPicker.Check(this,"同时显示快捷键和操作",26,131,409,profile.ShowHints);
            Ui.Label(this,"不透明度",24,178,112,28,14,true);
            amount=Ui.Label(this,"",360,178,78,28,14,true,Ui.Green);
            amount.TextAlign=ContentAlignment.MiddleRight;
            slider=new TrackBar { Minimum=40, Maximum=100, Value=profile.IndicatorOpacity, TickFrequency=10,
                SmallChange=1, LargeChange=10, AccessibleName="不透明度", Bounds=Ui.Box(19,207,426,44) };
            Controls.Add(slider);
            Ui.Label(this,"双键按下第一键后，浮窗只显示可接的操作。",23,249,420,26,13,false,Ui.Muted);
            sample=Ui.Button(this,"预览浮窗",25,303,107,37,() => {
                if (preview.Visible) preview.Hide(); else { PreparePreview(); preview.Show(); }
                UpdateOptions();
            },false,true);
            CancelButton=Ui.Button(this,"取消",244,303,83,37,Close);
            AcceptButton=Ui.Button(this,"确定",338,303,101,37,() => {
                profile.ShowIndicator=show.Checked;
                profile.ShowHints=hints.Checked;
                profile.IndicatorOpacity=slider.Value;
                DialogResult=DialogResult.OK;
            },true);
            show.CheckedChanged+=delegate { UpdateOptions(); };
            hints.CheckedChanged+=delegate { UpdateOptions(); };
            slider.ValueChanged+=delegate { UpdateOptions(); };
            UpdateOptions();
        }
        void PreparePreview()
        {
            string entry=layer.Shortcut=="" ? "预览" : Key.Display(layer.Shortcut);
            preview.Configure(layer,entry,hints.Checked,slider.Value,0,Screen.FromControl(this).WorkingArea);
        }
        void UpdateOptions()
        {
            amount.Text=slider.Value+"%";
            hints.Enabled=slider.Enabled=sample.Enabled=show.Checked;
            if (!show.Checked) preview.Hide();
            sample.Text=preview.Visible ? "收起预览" : "预览浮窗";
            if (preview.Visible) PreparePreview();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) preview.Dispose();
            base.Dispose(disposing);
        }
    }
}
