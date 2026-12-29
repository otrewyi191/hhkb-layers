using System.Drawing;
using System.Windows.Forms;

namespace HHKB
{
    // Keep the active cycle visible without taking focus or intercepting clicks.
    internal sealed class LayerIndicator : Form
    {
        readonly Label label;
        internal LayerIndicator()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Ui.Ink;
            Opacity = 0.92;
            label = Ui.Label(this,"",12,0,260,38,14,true,Ui.White);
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
        internal void Display(Layout layout, int count)
        {
            label.Text = (layout.ByShortcut ? Key.Display(layout.Source.Shortcut) :
                layout.Automatic ? "自动" : layout.Position + " / " + count) +
                "    " + layout.Name + "     ·    Esc 退出";
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            label.Width = TextRenderer.MeasureText(label.Text,label.Font).Width + Ui.S(6);
            ClientSize = new Size(label.Width + Ui.S(24),label.Height);
            Location = new Point(area.Right - Width - Ui.S(22),area.Bottom - Height - Ui.S(22));
            if (!Visible) Show();
        }
    }
}
