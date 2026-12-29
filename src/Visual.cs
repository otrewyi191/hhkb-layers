using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    internal static class Ui
    {
        internal static readonly Color Ink = Color.FromArgb(26, 42, 49), Muted = Color.FromArgb(91, 108, 116),
            Line = Color.FromArgb(224, 230, 229), Pale = Color.FromArgb(244, 247, 246),
            Green = Color.FromArgb(0, 108, 91), Mint = Color.FromArgb(213, 243, 233),
            Amber = Color.FromArgb(255, 218, 156), Gold = Color.FromArgb(113, 68, 8),
            White = Color.White, Red = Color.FromArgb(165, 55, 51);
        internal static float Scale = 1;
        static readonly Dictionary<int, Font> type = new Dictionary<int, Font>();
        internal static int S(float value) { return (int)Math.Round(value * Scale); }
        internal static Rectangle Box(float x, float y, float w, float h)
        {
            return Rectangle.FromLTRB(S(x), S(y), S(x + w), S(y + h));
        }
        internal static Font Font(int size = 14, bool bold = false)
        {
            int key = bold ? -size : size;
            if (!type.ContainsKey(key)) type[key] = new Font("Microsoft YaHei UI", size * Scale,
                bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return type[key];
        }
        internal static void Fill(Graphics g, Color color, Rectangle r, int radius)
        {
            int d = Math.Min(Math.Min(r.Width, r.Height), Math.Max(2, radius * 2));
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }
        internal static void Text(Graphics g, string text, Font f, Color c, Rectangle r, bool center = false)
        {
            TextRenderer.DrawText(g, text, f, r, c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
        internal static Label Label(Control p, string text, int x, int y, int w, int h, int size = 14, bool bold = false, Color? c = null)
        {
            var l = new Label { Text = text, UseMnemonic = false, Font = Font(size, bold), ForeColor = c ?? Ink,
                AutoEllipsis = true, Bounds = Box(x,y,w,h), TextAlign = ContentAlignment.MiddleLeft };
            p.Controls.Add(l);
            return l;
        }
        internal static Panel Panel(Control p, Color color, int x, int y, int w, int h)
        {
            var panel = new Panel { BackColor = color, Bounds = Box(x,y,w,h) };
            p.Controls.Add(panel);
            return panel;
        }
        internal static UiButton Button(Control p, string title, int x, int y, int w, int h, Action action,
            bool primary = false, bool outline = false)
        {
            var b = new UiButton { Text = title, Font = Font(14, primary), Bounds = Box(x,y,w,h),
                Primary = primary, Outline = outline, ForeColor = primary ? White : Green };
            b.Click += delegate { action(); };
            p.Controls.Add(b);
            return b;
        }
        internal static ComboBox Choice(Control p, string[] list, int x, int y, int w, string title)
        {
            var box = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Standard,
                Bounds = Box(x,y,w,32), Font = Font(15), ForeColor = Ink, BackColor = White,
                MaxDropDownItems = 14, IntegralHeight = false, DropDownHeight = S(305), AccessibleName = title
            };
            box.Items.AddRange(list);
            if (box.Items.Count > 0) box.SelectedIndex = 0;
            p.Controls.Add(box);
            return box;
        }
        internal static void Mark(Graphics g, int size, bool active)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Fill(g, active ? Green : Ink, new Rectangle(0, 0, size, size), size / 4);
            using (var pen = new Pen(White, size * .069f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawPolygon(pen, new[] { new PointF(size*.21f, size*.39f), new PointF(size*.5f,size*.24f),
                    new PointF(size*.79f,size*.39f), new PointF(size*.5f,size*.54f) });
                pen.Color = active ? Color.FromArgb(159, 241, 208) : Amber;
                g.DrawLines(pen, new[] { new PointF(size*.21f,size*.59f), new PointF(size*.5f,size*.74f),
                    new PointF(size*.79f,size*.59f) });
            }
        }
    }

    internal class UiButton : Button
    {
        internal bool Primary, Outline, Hovered;
        internal string Subtitle;
        internal bool Selected;
        internal Binding Map;
        internal bool Workflowy;
        internal UiButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
        }
        protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var area = ClientRectangle;
            bool over = Enabled && Hovered;
            Color background = Selected ? Ui.Mint : Primary ? (over ? Color.FromArgb(0,85,71) : Ui.Green)
                : over ? (Parent.BackColor == Ui.White ? Ui.Pale : Ui.White) : Parent.BackColor;
            if (Outline)
            {
                Ui.Fill(g, Ui.Line, area, Ui.S(7));
                area.Inflate(-1,-1);
            }
            Ui.Fill(g, background, area, Ui.S(7));
            if (Subtitle != null)
            {
                Ui.Text(g, Text, Ui.Font(15,true), Selected ? Ui.Green : Ui.Ink, Ui.Box(13,5,132,24));
                Ui.Text(g, Subtitle, Ui.Font(12), Selected ? Ui.Green : Ui.Muted, Ui.Box(13,29,136,22));
            }
            else if (Map != null)
            {
                string label = Map.Caption;
                int w = Math.Max(32, Math.Min(115, label.Length * 8 + 16));
                Ui.Fill(g, Ui.Mint, Ui.Box(4,3,w,24), Ui.S(5));
                Ui.Text(g, label, Ui.Font(12,true), Ui.Green, Ui.Box(4,2,w,24), true);
                string hint = Map.Description(Workflowy);
                string display = Key.Display(Map.To);
                if (Key.Describe(Map.To,Workflowy)=="" || Map.To=="ExitLayer") display="";
                Ui.Text(g, hint, Ui.Font(13), Map.To=="Ctrl+Shift+Backspace" ? Ui.Red : Ui.Ink, Ui.Box(w+12,0, (display.Length == 0 ? 300 : 151)-w,30));
                Ui.Text(g, display, Ui.Font(12), Ui.Muted, Ui.Box(166,0,151,30));
            }
            else Ui.Text(g, Text, Font, Enabled ? ForeColor : Ui.Muted, area, true);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(area,-3,-3));
        }
    }

    internal sealed class KeyboardView : Control
    {
        static readonly Dictionary<string,string> ShortLabels = new Dictionary<string,string> {
            { "Ctrl+Alt+Up", "上项" }, { "Ctrl+Alt+Down", "下项" },
            { "Shift+Tab", "左移" }, { "Tab", "右移" },
            { "Alt+Shift+Up", "上移" }, { "Alt+Shift+Down", "下移" },
            { "Alt+Comma", "上层" }, { "Alt+Period", "聚焦" },
            { "Ctrl+Up", "折叠" }, { "Ctrl+Down", "展开" },
            { "Ctrl+Enter", "完成" }, { "Shift+Enter", "备注" },
            { "Ctrl+Semicolon", "跳转" }, { "Alt+T", "今天" },
            { "Ctrl+Shift+Backspace", "删除" }, { "Ctrl+Z", "撤销" },
            { "Left", "←" }, { "Down", "↓" }, { "Up", "↑" }, { "Right", "→" },
            { "Home", "行首" }, { "ExitLayer", "打字" },
            { "Ctrl+Left", "前词" }, { "Ctrl+Right", "后词" }, { "Alt+Shift+L","链接" }
        };
        readonly Dictionary<string, Rectangle> caps = new Dictionary<string, Rectangle>();
        string hover;
        internal Layer Layer;
        internal Action<string> Pick;
        internal Action<string> Hint;
        internal KeyboardView()
        {
            DoubleBuffered = true;
            TabStop = false;
            BackColor = Ui.White;
            Row(0, "Esc 1 2 3 4 5 6 7 8 9 0 Minus Equal Backslash Grave");
            Row(1, "Tab:1.5 Q W E R T Y U I O P LBracket RBracket Delete:1.5");
            Row(2, "Control:1.75 A S D F G H J K L Semicolon Quote Enter:2.25");
            Row(3, "Shift:2.25 Z X C V B N M Comma Period Slash ShiftR:1.75 Fn");
            Row(4, "_:1.5 Alt:1.25 Win:1.25 Space:6 WinR:1.25 AltR:1.25");
        }
        void Row(int index, string keys)
        {
            float x = 8;
            foreach (string s in keys.Split(' '))
            {
                string[] a = s.Split(':');
                float width = 44 * (a.Length == 1 ? 1 : Single.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture));
                if (a[0] != "_") caps.Add(a[0], Ui.Box(x+2,9+index*34,width-4,30));
                x += width;
            }
        }
        bool Available(string id)
        {
            return id != null && Key.Keyboard.Contains(id) && id != "Esc" && id != Layer.Trigger;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            string id = caps.FirstOrDefault(x => x.Value.Contains(e.Location)).Key;
            if (id == hover) return;
            hover = id;
            Cursor = Available(id) ? Cursors.Hand : Cursors.Default;
            Hint(id);
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            hover = null;
            Hint(null);
            Invalidate();
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            string id = caps.FirstOrDefault(x => x.Value.Contains(e.Location)).Key;
            if (Available(id) && e.Button == MouseButtons.Left) Pick(id);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Fill(g, Color.FromArgb(235, 239, 238), ClientRectangle, Ui.S(12));
            if (Layer == null) return;
            foreach (var key in caps)
            {
                var r = key.Value;
                string id = key.Key;
                var binding = Layer.Maps.FirstOrDefault(m => m.Key == id);
                bool leader = Layer.Maps.Any(m=>m.First==id);
                bool mapped = binding != null || leader;
                bool deletion = binding!=null && binding.To=="Ctrl+Shift+Backspace";
                bool trigger = Layer.Trigger == id;
                bool over = id == hover && Available(id);
                bool disabled = !Available(id) && !trigger;
                string text = id == "Win" || id == "WinR" ? "◇" : id == "ShiftR" ? "Shift" :
                    id == "AltR" ? "Alt" : Key.Titles.ContainsKey(id) ? Key.Titles[id] : id;
                Ui.Fill(g, mapped ? Color.FromArgb(1, 81, 72) : trigger ? Color.FromArgb(211,166,94) :
                    Color.FromArgb(199,208,206), r, Ui.S(5));
                r.Height -= Ui.S(2);
                Ui.Fill(g, over ? Ui.Ink : trigger ? Ui.Amber : deletion ? Ui.Red : leader ? Ui.Ink : mapped ? Ui.Green :
                    disabled ? Color.FromArgb(219,225,224) : Ui.White, r, Ui.S(5));
                string action=Layer.Children.Any(c=>c.Key==id) ? "子层" : "双键";
                if (leader || (Layer.Workflowy && mapped && ShortLabels.TryGetValue(binding.To,out action)))
                {
                    var top = new Rectangle(r.X,r.Y,r.Width,r.Height/2);
                    Ui.Text(g,text,Ui.Font(11,true),Ui.White,top,true);
                    top.Offset(0,r.Height/2-1);
                    Ui.Text(g,action,Ui.Font(10),Ui.Mint,top,true);
                    continue;
                }
                Ui.Text(g, text, Ui.Font(text.Length > 3 ? 12 : 13, trigger || mapped),
                    over ? Ui.White : trigger ? Ui.Gold : mapped ? Ui.White : disabled ? Ui.Muted : Ui.Ink, r, true);
            }
        }
    }
}
