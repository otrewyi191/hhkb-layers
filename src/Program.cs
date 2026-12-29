using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("HHKB Layers")]
[assembly: AssemblyDescription("Portable keyboard layers for Windows")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace HHKB
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (var guard = new Mutex(true, @"Local\HHKBLayers.App", out first))
            {
                if (!first)
                {
                    MessageBox.Show("HHKB Layers 正在运行。如需打开新版，请先右键托盘中的旧版图标并选择「退出」，再打开 1.2。","HHKB Layers 1.2");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    var area = Screen.PrimaryScreen.WorkingArea;
                    Ui.Scale = Math.Min(g.DpiX / 96f, Math.Min((area.Width-26)/920f, (area.Height-60)/632f));
                }
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"layers.xml");
                Profile profile;
                try { profile = File.Exists(file) ? Profile.Read(file) : Profile.Defaults(); }
                catch (Exception ex)
                {
                    MessageBox.Show("未能读取配置，映射未启用。请修正配置，或将 layers.xml 改名后重新打开。\n\n" +
                        ex.Message + "\n" + file, "HHKB Layers", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                using (var form = new MainForm(profile,file)) Application.Run(form);
            }
        }
    }
}
