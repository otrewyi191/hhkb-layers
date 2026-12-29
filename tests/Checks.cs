using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HHKB
{
    internal static class Checks
    {
        static int count;
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr handle, int message, IntPtr code, IntPtr flags);
        static void WindowKey(Form target, int key, bool up = false)
        {
            // Post messages to the invisible, local preview window only.
            if (!PostMessage(target.Handle, up ? 0x101 : 0x100, new IntPtr(key), new IntPtr(1)))
                throw new InvalidOperationException("Cannot reach preview window");
            Application.DoEvents();
        }
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Failed: " + reason);
            count++;
        }
        static void Invalid(Action action, string reason)
        {
            bool failed = false;
            try { action(); }
            catch (InvalidDataException) { failed = true; }
            Check(failed,reason);
        }
        static void IconFile()
        {
            using (var bmp = new Bitmap(128,128))
            using (var bytes = new MemoryStream())
            using (var writer = new BinaryWriter(File.Create("obj/App.ico")))
            {
                using (var g = Graphics.FromImage(bmp)) Ui.Mark(g,128,true);
                bmp.Save(bytes,ImageFormat.Png);
                writer.Write(new byte[] {0,0,1,0,1,0,128,128,0,0,1,0,32,0});
                writer.Write((int)bytes.Length);
                writer.Write(22);
                writer.Write(bytes.ToArray());
            }
        }
        static void Preview(Form f, string name)
        {
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-30000,-30000);
            f.Opacity = 0;
            f.ShowInTaskbar = false;
            f.Show();
            f.PerformLayout();
            using (var bitmap = new Bitmap(f.Width,f.Height))
            {
                f.DrawToBitmap(bitmap, new Rectangle(Point.Empty,bitmap.Size));
                using (var cropped = bitmap.Clone(new Rectangle(f.PointToScreen(Point.Empty).X-f.Left,
                    f.PointToScreen(Point.Empty).Y-f.Top, f.ClientSize.Width,f.ClientSize.Height),bitmap.PixelFormat))
                    cropped.Save("obj/" + name + ".png",ImageFormat.Png);
            }
            f.Hide();
        }
        static void Press(Engine engine, int code)
        {
            if (!engine.Down(code,false,false,5) || !engine.Up(code)) throw new Exception("Lost key " + code);
        }
        static void CycleChecks()
        {
            var p = Profile.Defaults();
            p.Layers[0].Trigger = "";
            p.Layers.Add(Profile.WindowsLayer());
            for (int i=0;i<3;i++) p.Layers[i].CycleOrder = i+1;
            p.NextKey = "Mouse5";
            p.Save("obj/Mouse5.xml");
            p = Profile.Read("obj/Mouse5.xml");
            Check(p.Playable.Count()==3 && p.NextKey=="Mouse5" && p.IncludeBase && p.ShowIndicator, "cycle XML");
            using (var main = new MainForm(p,"obj/preview.xml",true)) Preview(main,"cycle-main");
            using (var settings = new CycleDialog(p)) Preview(settings,"cycle");
            using (var creation = new NewLayerDialog(p,p.Layers[0])) Preview(creation,"new");
            using (var dlg = new TryoutDialog(p))
            {
                dlg.StartPosition = FormStartPosition.Manual;
                dlg.Location = new Point(-30000,-30000);
                dlg.Opacity = 0;
                dlg.Show();
                var step = dlg.Controls.OfType<UiButton>().Single(b => b.Text.StartsWith("下一层"));
                foreach (string chord in new[] { "Win+Ctrl+Left","Home","Win+Left","A" })
                {
                    step.PerformClick();
                    WindowKey(dlg,'A');
                    Check(dlg.PreviewText == Key.Display(chord),"cycle simulator "+chord);
                    WindowKey(dlg,'A',true);
                }
                step.PerformClick();
                step.PerformClick();
                WindowKey(dlg,'D');
                Preview(dlg,"cycle-test");
            }
            var edited = p.Copy();
            using (var settings = new CycleDialog(edited))
            {
                settings.StartPosition = FormStartPosition.Manual;
                settings.Location = new Point(-30000,-30000);
                settings.Opacity = 0; settings.Show();
                var list = settings.Controls.OfType<CheckedListBox>().Single();
                list.SetItemChecked(2,false);
                settings.Controls.OfType<UiButton>().Single(b=>b.Text.Contains("下移")).PerformClick();
                settings.Controls.OfType<ComboBox>().Single(b=>b.AccessibleName=="上一层").SelectedIndex =
                    Array.IndexOf(SwitchPicker.Keys,"Mouse4");
                settings.AcceptButton.PerformClick();
                Check(edited.Playable.SequenceEqual(new[] {edited.Layers[1],edited.Layers[0]}) &&
                    edited.PreviousKey=="Mouse4","settings reorder and uncheck");
            }
            using (var creation = new NewLayerDialog(edited,edited.Layers[0]))
            {
                creation.StartPosition = FormStartPosition.Manual;
                creation.Location = new Point(-30000,-30000);
                creation.Opacity = 0; creation.Show();
                creation.Controls.OfType<ComboBox>().Single(b=>b.AccessibleName=="初始映射").SelectedIndex = 2;
                creation.Controls.OfType<ComboBox>().Single(b=>b.AccessibleName=="直达键").SelectedIndex =
                    Array.IndexOf(SwitchPicker.Keys,"F14");
                creation.AcceptButton.PerformClick();
                Check(edited.Playable.Last().Name=="浏览器" && edited.Layers.Last().Trigger=="F14" &&
                      edited.Layers.Last().Maps.Count==6,"new layer with template and shortcut");
            }
            var sent = new List<Stroke>();
            int next = Key.Mouse2, prev = Key.Mouse1;
            var e = new Engine(p,sent.Add);
            Check(e.Interested(next) && !e.Interested(prev),"only selected mouse button");
            Check(!e.Down(next,true,false,0) && !e.Up(next),"modified switch passes through");
            e.Down(next,false,false,1);
            e.Down(next,false,true,2);
            Check(e.Current.Position==1 && e.Up(next) && sent.Count==0,"no autorepeat on cycle");
            Press(e,'A');
            Press(e,next); Press(e,'A');
            Press(e,next); Press(e,'A');
            Check(sent.Select(s=>s.Chord).SequenceEqual(new[] {"Win+Ctrl+Left","Home","Win+Left"}),"one key three layers");
            Press(e,next);
            Check(e.Current==null && !e.Down('A',false,false,4) && !e.Up('A'),"normal in cycle");
            Press(e,next);
            e.Expire(15005);
            Check(e.Current==null,"default idle timeout");
            p.PreviousKey = "Mouse4";
            e = new Engine(p,sent.Add);
            Press(e,prev); Check(e.Current.Position==3,"backwards from base");
            Press(e,prev); Check(e.Current.Position==2,"backwards");
            Press(e,prev); Press(e,prev); Check(e.Current==null,"back to base");
            p.IncludeBase = false; p.CycleSeconds = 0;
            e = new Engine(p,sent.Add);
            Press(e,prev); Press(e,next); e.Expire(65536);
            Check(e.Current.Position==1,"wrap forward and no timeout");
            Press(e,prev); Check(e.Current.Position==3,"wrap backward");
            Press(e,27); Check(e.Current==null,"escape cycle");
            e = new Engine(edited,sent.Add);
            Press(e,next);
            Check(e.Current.Name=="文本编辑","use custom order");
            Press(e,prev);
            Check(e.Current==null,"custom order includes base");
            p.Layers[0].Trigger = "Tab";
            p.Layers[1].Trigger = "F14";
            p.Layers[1].Toggle = true;
            p.Layers.Add(new Layer { Name = "空层", CycleOrder=4 });
            e = new Engine(p,sent.Add);
            e.Down(9,false,false,0);
            Press(e,next); e.Up(9);
            Check(e.Current.Position==2,"cycle from held direct, release old key");
            Press(e,Key.Codes["F14"]); Check(e.Current==null,"toggle exits same layer");
            Press(e,Key.Codes["F14"]); Press(e,next); Check(e.Current.Position==3,"step from direct");
            Press(e,next); Check(e.Current.Position==1,"skip empty layer");
            e.Down('J',false,false,0); int before = sent.Count;
            Press(e,next); e.Down('J',false,true,1);
            Check(e.Up('J') && sent.Count==before,"held key silenced across cycle");
            p.NextKey = "PadRB"; p.PreviousKey = "F13";
            p.CycleSeconds = 30;
            e = new Engine(p,sent.Add);
            Press(e,Key.Codes["PadRB"]); e.PadLost();
            Check(e.Current==null,"cycling pad lost");
            Press(e,Key.Codes["F13"]); e.PadLost(); e.Expire(30004);
            Check(e.Current.Position==3,"keyboard cycle unaffected by pad");
            e.Expire(30005); Check(e.Current==null,"30 second timeout");
            p.PreviousKey = ""; p.NextKey = "A";
            Invalid(p.Validate,"cycle conflicts with map");
            p.NextKey = "F14"; Invalid(p.Validate,"direct conflict");
            p.NextKey = p.PreviousKey = "Mouse5"; Invalid(p.Validate,"duplicate cycle keys");
            p.NextKey = ""; e = new Engine(p,sent.Add);
            Press(e,next); Check(e.Current.Position==3,"backward only");
            p.Layers.RemoveAt(1); p.Renumber();
            Check(p.Layers[1].CycleOrder==2,"renumber after deletion");
            string legacy = "<HHKBLayers><Layer Name='old' Trigger='Mouse5' Toggle='true'><Map Key='A' To='Home'/></Layer></HHKBLayers>";
            File.WriteAllText("obj/legacy.xml",legacy);
            var v1 = Profile.Read("obj/legacy.xml");
            e = new Engine(v1,sent.Add); Press(e,next);
            Check(!v1.CycleEnabled && e.Current.Name=="old" && e.Current.Toggle,"legacy compatibility");
        }
        static void WorkflowyChecks()
        {
            var p = Profile.Read("obj/Mouse5.xml");
            Layer wf = Profile.WorkflowyLayer();
            wf.Trigger = "Mouse4";
            p.Layers.Insert(0,wf);
            p.Save("obj/Workflowy.xml");
            p = Profile.Read("obj/Workflowy.xml");
            wf = p.Layers[0];
            Check(wf.Workflowy && wf.Mode==MatchMode.Automatic && !wf.Toggle && !p.InCycle(wf) &&
                p.Playable.Count()==3 && p.NextKey=="Mouse5","Workflowy XML and existing cycle");
            var app = new WindowContext("WorkFlowy.exe","Project A");
            var old = new Layer { Name="Legacy",WorkflowyOnly=true };
            new Profile { Layers = { old } }.Validate();
            Check(wf.MatchScore(app)>0,"desktop process");
            Check(old.Mode==MatchMode.Manual && old.MatchScore(new WindowContext("chrome.exe","Project A - WorkFlowy - Google Chrome"))>0,"legacy web title");
            Check(old.MatchScore(new WindowContext("msedge.exe","Notes on Workflowy - Microsoft Edge"))==0,"unrelated title");
            Check(old.MatchScore(WindowContext.Empty)==0,"no foreground");
            var sent = new List<Stroke>();
            bool focused = false;
            wf.Mode=MatchMode.Manual;
            var engine = new Engine(p,sent.Add,()=>focused ? app : WindowContext.Empty);
            Check(!engine.Down(Key.Mouse1,false,false,1) && !engine.Up(Key.Mouse1),"preserve Back outside Workflowy");
            focused = true;
            Check(engine.Down(Key.Mouse1,false,false,2) && engine.Current.Source == wf,"activate while held");
            focused = false;
            Check(!engine.Down('C',false,false,3) && engine.Up(Key.Mouse1) && sent.Count==0,"no Ctrl+Enter after focus switch");
            focused = true;
            var expected = new Dictionary<char,string> {
                {'W',"Ctrl+Alt+Up"},{'S',"Ctrl+Alt+Down"},{'A',"Shift+Tab"},{'D',"Tab"},
                {'R',"Alt+Shift+Up"},{'F',"Alt+Shift+Down"},{'Q',"Alt+Comma"},{'E',"Alt+Period"},
                {'Z',"Ctrl+Up"},{'X',"Ctrl+Down"},{'C',"Ctrl+Enter"},{'V',"Shift+Enter"},
                {'G',"Ctrl+Semicolon"},{'T',"Alt+T"}
            };
            foreach (var item in expected)
            {
                sent.Clear();
                engine.Down(Key.Mouse1,false,false,0);
                engine.Down(item.Key,false,false,1);
                engine.Down(item.Key,false,true,2);
                engine.Up(item.Key);
                bool autoExit = item.Key == 'V' || item.Key == 'G';
                Check(sent.Count==1 && sent[0].Chord==item.Value && (engine.Current==null)==autoExit &&
                    Key.Describe(item.Value,true)!="" && Key.Describe(item.Value,false)=="",
                    "Workflowy command " + item.Key);
                if (autoExit) Check(!engine.Down('A',false,false,3) && !engine.Up('A'),"immediate text entry "+item.Key);
                engine.Up(Key.Mouse1);
            }
            Check(engine.Current==null && !engine.Down('A',false,false,5),"ordinary typing after release");
            engine.Down(Key.Mouse1,false,false,1);
            Press(engine,'E'); Press(engine,'X'); Press(engine,'S');
            Check(engine.Up(Key.Mouse1) && engine.Current==null,"multiple commands on one hold");
            Press(engine,Key.Mouse2);
            Check(engine.Current.Name=="桌面与导航","side button 2 unchanged");
            var changed=p.Copy();
            changed.Layers[0].CycleOrder=4;
            focused=false;
            engine=new Engine(changed,sent.Add,()=>focused ? app : WindowContext.Empty);
            for(int i=0;i<4;i++) Press(engine,Key.Mouse2);
            Check(engine.Current==null,"skip restricted layer in cycle");
            changed.Layers[0].Mode=MatchMode.Global;
            engine=new Engine(changed,sent.Add,()=>WindowContext.Empty);
            Check(engine.Down(Key.Mouse1,false,false,1) && engine.Up(Key.Mouse1),"manual override");
            wf.Mode=MatchMode.Automatic;
            using(var main = new MainForm(p,"obj/preview.xml",true)) Preview(main,"workflowy");
            using(var edit = new MappingDialog(p,wf,"R")) Preview(edit,"workflowy-edit");
            using(var dialog = new TryoutDialog(p))
            {
                dialog.StartPosition=FormStartPosition.Manual;
                dialog.Location=new Point(-30000,-30000);
                dialog.Opacity=0;
                dialog.Show();
                dialog.Controls.OfType<UiButton>().Single(b=>b.Text.StartsWith("模拟进入")).PerformClick();
                WindowKey(dialog,'W'); WindowKey(dialog,'W',true);
                Check(dialog.PreviewText==Key.Display("Ctrl+Alt+Up"),"Workflowy simulation");
                WindowKey(dialog,'V'); WindowKey(dialog,'V',true);
                Check(dialog.PreviewText==Key.Display("Shift+Enter"),"note preview after automatic release");
                WindowKey(dialog,'D'); WindowKey(dialog,'D',true);
                Check(dialog.PreviewText=="D","typing in note");
            }
        }
        static void ContextChecks()
        {
            var normal = new WindowContext("Explorer.exe","Home");
            var code = new WindowContext("Code.exe","Editor");
            var page = new WindowContext("chrome.exe","Work",WindowRule.ParsePage("https://app.workflowy.com/list/1?ignored=1#abc"),tab:"site-a");
            var otherTab = new WindowContext("chrome.exe","Work",WindowRule.ParsePage("https://notworkflowy.com/list/1"),tab:"site-b");
            var domain = new WindowRule(MatchKind.Website,"Workflowy.com");
            var path = new WindowRule(MatchKind.Website,"https://app.workflowy.com/list/?secret=test");
            Check(path.Value=="app.workflowy.com/list" && path.Score(page)>domain.Score(page) && domain.Score(page)>0,
                "subdomain, path, query and fragment");
            Check(domain.Score(otherTab)==0 && domain.Score(new WindowContext("chrome.exe","",WindowRule.ParsePage("workflowy.com.example.org")))==0,"host boundaries");
            Check(path.Score(new WindowContext("chrome.exe","",WindowRule.ParsePage("app.workflowy.com/list2")))==0,"path boundary");
            var local = new WindowRule(MatchKind.Website,"http://localhost:8080/doc");
            Check(local.Score(new WindowContext("msedge.exe","",WindowRule.ParsePage("localhost:8080/doc/42")))>0 &&
                local.Score(new WindowContext("msedge.exe","",WindowRule.ParsePage("localhost:9090/doc/42")))==0,"local web port");
            Check(domain.Score(new WindowContext("chrome.exe","Workflowy.com"))==0,"titles never count as URLs");
            Check(new WindowRule(MatchKind.Application,@"C:\Tools\CODE.EXE").Score(code)>0,"executable filename normalization");
            Check(new WindowRule(MatchKind.Title,"work").Score(page)>0,"case-insensitive title search");
            Invalid(()=>new WindowRule(MatchKind.Website,"https://foo:bar@example.org"),"no credentials");
            Invalid(()=>new WindowRule(MatchKind.Website,"file:///C:/test.txt"),"reject local file URL");
            Invalid(()=>new WindowRule(MatchKind.Website,"*.example.org"),"reject wildcard");
            var profile=Profile.Read("obj/Workflowy.xml");
            var editor = Profile.BrowserLayer();
            editor.Name="Editor";
            editor.Mode=MatchMode.Automatic;
            editor.Rules.Add(new WindowRule(MatchKind.Application,"Code"));
            editor.Rules.Add(new WindowRule(MatchKind.Title,"Text Editor"));
            profile.Layers.Add(editor);
            var focus = normal;
            var sent = new List<Stroke>();
            var engine = new Engine(profile,sent.Add,()=>focus);
            Press(engine,Key.Mouse2);
            var original=engine.Current;
            focus=code;
            engine.Expire(4005);
            Check(engine.Current.Automatic && engine.Current.Source==editor,"enter without a key");
            engine.Expire(89000);
            Check(engine.Current.Source==editor,"automatic view stays active");
            focus=page;
            engine.Expire(90000);
            Check(engine.Current.Source.Workflowy,"direct change A to B");
            Press(engine,'A');
            Check(sent.Last().Chord=="Shift+Tab","automatic map sent");
            focus=otherTab;
            engine.Expire(95000);
            Check(engine.Current==original,"same browser, another page restores original");
            engine.Expire(105999);
            Check(engine.Current==original,"saved timeout paused");
            engine.Expire(106000);
            Check(engine.Current==null,"saved timeout resumes");
            focus=page;
            engine.Expire(110000);
            focus=WindowContext.Resolving;
            int beforeLookup=sent.Count;
            engine.Expire(110001);
            Check(!engine.Down('C',false,false,110002) && sent.Count==beforeLookup,"no stale mapping while resolving a tab");
            focus=page;
            engine.Expire(110005);
            Press(engine,27);
            focus=WindowContext.Resolving; engine.Expire(111000);
            focus=new WindowContext("chrome.exe","Updated title",page.Page,tab:"site-a");
            engine.Expire(120000);
            Check(engine.Current==null && !engine.Down('A',false,false,120001),"Esc persists while same rule matches");
            focus=normal; engine.Expire(121000);
            focus=page; engine.Expire(122000);
            Check(engine.Current!=null && engine.Current.Source.Workflowy,"automatic entry after returning");
            Press(engine,'V'); engine.Expire(123000);
            Check(engine.Current==null && !engine.Down('W',false,false,123001),"auto note stays dismissed");
            focus=normal; engine.Expire(124000);
            Check(engine.Current==null,"base restored");
            focus=new WindowContext("other.exe","Plain Text Editor");
            engine.Expire(125000);
            Check(engine.Current.Source==editor,"any condition matches");
            focus=normal; engine.Expire(126000);
            var only=new Profile { Layers={ editor.Copy() } };
            engine=new Engine(only,sent.Add,()=>focus);
            focus=code;
            Check(engine.Interested('A') && engine.Down('A',false,false,0) && engine.Up('A'),"auto only, first key");
            only.Layers[0].Rules.Clear();
            Invalid(only.Validate,"auto without rule");
            var priority=Profile.Read("obj/Workflowy.xml");
            var browser=Profile.BrowserLayer();
            browser.Mode=MatchMode.Automatic;
            browser.Rules.Add(new WindowRule(MatchKind.Application,"chrome.exe"));
            priority.Layers.Insert(0,browser);
            focus=otherTab;
            engine=new Engine(priority,sent.Add,()=>focus); engine.Expire(0);
            Check(engine.Current.Source==browser,"browser rule");
            focus=page; engine.Expire(1);
            Check(engine.Current.Source.Workflowy,"site wins over browser even if listed later");
            focus=otherTab; engine.Expire(2);
            Check(engine.Current.Source==browser,"browser returns");
            var manual=Profile.Defaults();
            manual.Layers.Add(editor.Copy());
            focus=normal;
            engine=new Engine(manual,sent.Add,()=>focus);
            engine.Down(9,false,false,0);
            focus=code; engine.Expire(1);
            engine.Up(9);
            focus=normal; engine.Expire(2);
            Check(engine.Current==null,"released hold not resurrected");
            engine.Down(9,false,false,3);
            focus=code; engine.Expire(4); focus=normal; engine.Expire(5);
            Check(engine.Current!=null && !engine.Current.Toggle,"held direct restored");
            int before=sent.Count; engine.Up(9);
            Check(sent.Count==before,"no synthetic tap after switching windows");
            manual.Layers[0].Toggle=true;
            engine=new Engine(manual,sent.Add,()=>focus);
            Press(engine,9);
            engine.Down('H',false,false,6); before=sent.Count;
            focus=code; engine.Expire(7); engine.Down('H',false,true,8);
            Check(sent.Count==before && engine.Up('H'),"no repeat leaking between layers");
            Press(engine,27); focus=normal; engine.Expire(10);
            Check(engine.Current!=null && engine.Current.Toggle,"Esc in automatic layer keeps underlying toggle");
            focus=code; engine.Expire(11); engine.Reset(); focus=normal; engine.Expire(12);
            Check(engine.Current==null,"pause forgets saved layer");
            using(var dialog=new MatchDialog(profile,profile.Layers[0])) Preview(dialog,"focus-rules");
            using(var dialog=new MatchDialog(profile,profile.Layers[1]))
            {
                dialog.StartPosition=FormStartPosition.Manual; dialog.Location=new Point(-30000,-30000);
                dialog.Opacity=0; dialog.Show();
                dialog.Controls.OfType<TextBox>().Single().Text="notepad";
                dialog.Controls.OfType<UiButton>().Single(b=>b.Text=="添加").PerformClick();
                dialog.AcceptButton.PerformClick();
                Check(profile.Layers[1].Mode==MatchMode.Automatic && profile.Layers[1].Rules.Single().Value=="notepad.exe","apply from settings");
            }
            string old = "<HHKBLayers><Layer Name='Legacy' Trigger='Mouse4' Workflowy='true' WorkflowyOnly='true'><Map Key='C' To='Ctrl+Enter'/></Layer></HHKBLayers>";
            File.WriteAllText("obj/legacy-12.xml",old);
            var legacy=Profile.Read("obj/legacy-12.xml");
            legacy.Save("obj/converted.xml");
            Check(Profile.Read("obj/converted.xml").Layers.Single().Mode==MatchMode.Manual &&
                !File.ReadAllText("obj/converted.xml").Contains("WorkflowyOnly"),"preserve legacy manual activation");
        }
        static void ShortcutChecks()
        {
            var p=Profile.Portable();
            p.Save("obj/Portable.xml");
            p=Profile.Read("obj/Portable.xml");
            // Retain coverage of existing 1.4 configurations (classic W and V).
            p.Layers[0].Maps=Profile.WorkflowyLayer().Maps;
            p.Layers[0].Children.Clear();
            Check(p.Layers.All(x=>x.Mode==MatchMode.Global) && p.Layers[0].Shortcut=="Tab+W" &&
                p.NextKey=="Mouse5" && p.Playable.Count()==3,"portable manual-only defaults");
            var sent=new List<Stroke>();
            var e=new Engine(p,sent.Add);
            int tab=Key.Codes["Tab"];
            Check(e.Interested(tab) && !e.Interested('W'),"prefix arms second key only while held");
            Press(e,tab);
            Check(sent.Single().Chord=="Tab" && e.Current==null,"Tab still works on tap");
            sent.Clear();
            foreach(Keys mods in new[]{Keys.Shift,Keys.Control,Keys.Alt,Keys.Modifiers})
                Check(!e.Down(tab,mods,false,1) && !e.Up(tab),"preserve modified Tab "+mods);
            Check(e.Down(tab,false,false,1) && e.Interested('W') && e.Down('W',false,false,2),"Tab+W turns on");
            Check(e.Current.Source.Workflowy && e.Current.ByShortcut && sent.Count==0,"no Tab, W or navigation leak");
            Check(e.Down(tab,false,true,3) && e.Down('W',false,true,4) && e.Current.ByShortcut,"leader and target repeats ignored");
            Check(e.Up(tab) && e.Down('W',false,true,5) && e.Up('W') && sent.Count==0,"release leader first");
            e.Expire(1000000);
            Check(e.Current.ByShortcut && e.Current.Source.Workflowy,"shortcut ignores normal timeout");
            Press(e,'W');
            Check(sent.Single().Chord=="Ctrl+Alt+Up","W by itself still navigates");
            Press(e,'V');
            Check(e.Current!=null && sent.Last().Chord=="Shift+Enter","hotkey remains until explicit exit");
            e.Down(tab,false,false,10); Press(e,'W'); e.Up(tab);
            Check(e.Current==null && sent.Count==2 && !e.Down('W',false,false,11) && !e.Up('W'),"toggle off with same chord");
            e.Down(tab,false,false,12); Press(e,'D'); e.Up(tab);
            Check(e.Current.Source==p.Layers[1],"desktop shortcut");
            e.Down(tab,false,false,13); Press(e,'E'); e.Up(tab);
            Check(e.Current.Source==p.Layers[2] && sent.Count==2,"switch from layer with mapped E");
            e.Down(tab,false,false,14); Press(e,'M'); Press(e,'W'); e.Up(tab);
            Check(e.Current.Source.Workflowy && sent.Count==2,"multiple intentional switches on one held prefix");
            Press(e,27);
            Check(e.Current==null && sent.Count==2 && !e.Up(27),"Esc exits and is consumed once");
            e.Down(tab,false,false,15);
            Check(!e.Down('B',false,false,16) && e.Up(tab) && !e.Up('B') &&
                sent.Count==3 && sent.Last().Chord=="Tab","unmatched key restores Tab first");
            e.Down(tab,false,false,17); e.Reset();
            Check(!e.Up(tab) && sent.Count==3,"cancel deferred tap on pause");
            Press(e,Key.Mouse2); Check(e.Current.Position==1,"mouse cycle still works");
            e.Down(tab,false,false,18); Press(e,'W'); e.Up(tab);
            Press(e,Key.Mouse2); Check(e.Current.Position==1,"manual layer can be replaced by cycle");
            Check(!e.Down(Key.Mouse1,false,false,19),"mouse back not intercepted by manual default");
            var custom=p.Copy();
            custom.Layers[0].Shortcut="Ctrl+Shift+K";
            custom.Layers[1].Shortcut="Space+A";
            e=new Engine(custom,sent.Add);
            Check(e.Interested('K') && !e.Down('K',Keys.Control,false,0),"exact modifier set required");
            Check(e.Down('K',Keys.Shift|Keys.Control,false,1) && e.Up('K') && e.Current.Source.Workflowy,"custom modifier activates");
            Check(e.Down('K',Keys.Shift|Keys.Control,false,2) && e.Up('K') && e.Current==null,"custom modifier exits");
            e.Down(32,false,false,3);Press(e,'A');e.Up(32);
            Check(e.Current.Source==custom.Layers[1],"custom ordinary prefix");
            Press(e,32);
            Check(sent.Last().Chord=="Win","tap uses the active layer's existing binding");
            custom.Layers[0].Shortcut="Space+A"; Invalid(custom.Validate,"duplicate chords");
            custom.Layers[0].Shortcut="X+X"; Invalid(custom.Validate,"identical keys");
            custom.Layers[0].Shortcut="Tab+Esc"; Invalid(custom.Validate,"Esc reserved");
            custom.Layers[0].Shortcut="Ctrl+Alt+Delete"; Invalid(custom.Validate,"reserved OS shortcut");
            custom.Layers[0].Shortcut="Tab+W"; custom.Layers[1].Trigger="Tab"; Invalid(custom.Validate,"conflict with single trigger");
            var old=Profile.Read("obj/Workflowy.xml");
            Check(old.Layers.All(x=>x.Shortcut==""),"old XML remains unchanged");
            old.Layers[0].Shortcut="Tab+W";
            old.Layers[0].RememberChrome=false;
            var focus=WindowContext.Resolving;
            e=new Engine(old,sent.Add,()=>focus);
            e.Down(tab,false,false,0); Press(e,'W'); e.Up(tab);
            Check(e.Current!=null && e.Current.ByShortcut,"works without browser address or title");
            focus=new WindowContext("chrome.exe","Chrome");
            e.Expire(15200);
            Check(e.Current!=null && e.Current.ByShortcut,"generic Chrome title does not cancel explicit choice");
            focus=new WindowContext("Workflowy.exe","Work");
            e.Expire(16200);
            Check(e.Current.ByShortcut,"foreground rules cannot replace shortcut mode");
            Press(e,27);e.Expire(17100);
            Check(e.Current==null,"Esc does not re-enter immediately");
            old.Layers[1].Shortcut="Tab+D";
            focus=WindowContext.Resolving;
            e=new Engine(old,sent.Add,()=>focus);
            int before=sent.Count;
            e.Down(tab,false,false,0);
            focus=new WindowContext("Workflowy.exe","Work");
            e.Expire(100);
            Check(e.Current!=null && e.Current.Automatic,"automatic layer resolves during chord");
            Press(e,'D'); e.Up(tab);
            Check(e.Current!=null && e.Current.ByShortcut && e.Current.Source==old.Layers[1] &&
                sent.Count==before,"explicit shortcut wins when match arrives between keys");
            e=new Engine(p,sent.Add);
            Press(e,Key.Mouse2);
            e.Down(tab,false,false,14999); e.Expire(15100);
            Press(e,'W'); e.Up(tab);
            Check(e.Current!=null && e.Current.ByShortcut && e.Current.Source.Workflowy &&
                sent.Count==before,"cycle timeout does not lose held prefix");
            using(var dialog=new ShortcutDialog(old,old.Layers[0]))
            {
                dialog.Show();
                dialog.Controls.OfType<Button>().Single(c=>c.Text=="清除绑定").PerformClick();
                Check(old.Layers[0].Shortcut=="","clear previous shortcut");
            }
            using(var dialog=new ShortcutDialog(old,old.Layers[0]))
            {
                dialog.Show();
                dialog.AcceptButton.PerformClick();
                Check(old.Layers[0].Mode==MatchMode.Manual && old.Layers[0].Shortcut=="Tab+W" &&
                    old.Layers[0].Rules.Count==2,"add shortcut to 1.3 automatic layer without losing rules");
            }
            using(var main=new MainForm(Profile.Read("obj/Portable.xml"),"obj/preview.xml",true)) Preview(main,"shortcuts");
            using(var dialog=new ShortcutDialog(p,p.Layers[0]))
            {
                Preview(dialog,"shortcut-settings");
                dialog.Show();
                var secondary=dialog.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="第二键");
                secondary.SelectedIndex=Array.IndexOf(LayerShortcuts.Endings,"D");
                Check(!((Button)dialog.AcceptButton).Enabled,"conflicting shortcut cannot be saved");
                secondary.SelectedIndex=Array.IndexOf(LayerShortcuts.Endings,"Q");
                dialog.AcceptButton.PerformClick();
                Check(p.Layers[0].Shortcut=="Tab+Q","custom shortcut from UI");
            }
            p=Profile.Read("obj/Portable.xml");
            using(var dialog=new TryoutDialog(p))
            {
                dialog.StartPosition=FormStartPosition.Manual;
                dialog.Location=new Point(-30000,-30000); dialog.Opacity=0; dialog.Show();
                WindowKey(dialog,tab); WindowKey(dialog,'W'); WindowKey(dialog,'W',true); WindowKey(dialog,tab,true);
                Check(dialog.PreviewText=="Workflowy","WinForms preview enters layer");
                WindowKey(dialog,'W'); WindowKey(dialog,'W',true);
                Check(dialog.PreviewText==Key.Display("Ctrl+Right"),"WinForms preview maps Vim W");
                WindowKey(dialog,tab); WindowKey(dialog,'W'); WindowKey(dialog,tab,true); WindowKey(dialog,'W',true);
                Check(dialog.PreviewText=="普通输入","WinForms preview toggles off");
            }
        }
        static void VimChecks()
        {
            File.WriteAllText("obj/legacy-14.xml","<HHKBLayers ShowIndicator='false'><Layer Name='Workflowy' Shortcut='Tab+W' Workflowy='true'><Map Key='X' To='Ctrl+Down'/></Layer></HHKBLayers>");
            var legacy=Profile.Read("obj/legacy-14.xml");
            var prior=new List<Stroke>();
            var oldEngine=new Engine(legacy,prior.Add);
            oldEngine.Down(9,false,false,1);Press(oldEngine,'W');oldEngine.Up(9);Press(oldEngine,'X');
            Check(prior.Single().Chord=="Ctrl+Down" && !legacy.ShowIndicator && legacy.Layers[0].Children.Count==0,
                "do not turn an existing X mapping into deletion or re-enable a disabled indicator");
            var p=Profile.Read("obj/Portable.xml");
            var wf=p.Layers[0];
            Check(wf.Workflowy && wf.Shortcut=="Tab+W" && wf.Maps.Count==27 &&
                wf.Children.Single().Key=="M","shipped Vim layer and editing sublayer");
            var sent=new List<Stroke>();
            var engine=new Engine(p,sent.Add);
            Action enter=()=>{engine.Down(9,false,false,1);Press(engine,'W');engine.Up(9);};
            Check(!engine.Down('X',false,false,0) && !engine.Up('X'),"X outside layer is untouched");
            enter();
            foreach (var pair in new Dictionary<string,string> {
                {"H","Left"},{"J","Down"},{"K","Up"},{"L","Right"},{"W","Ctrl+Right"},{"B","Ctrl+Left"},
                {"0","Home"},{"U","Ctrl+Z"},{"C","Ctrl+Enter"},{"T","Alt+T"},
                {"GH","Alt+Comma"},{"GL","Alt+Period"},{"GJ","Ctrl+Alt+Down"},{"GK","Ctrl+Alt+Up"},
                {"Y","Alt+Shift+L"},
                {"ZC","Ctrl+Up"},{"ZO","Ctrl+Down"}
            })
            {
                sent.Clear();
                foreach (char c in pair.Key) Press(engine,c);
                Check(sent.Single().Chord==pair.Value && engine.Sequence==0 && engine.Current.Source==wf,"Vim "+pair.Key);
            }
            sent.Clear();
            engine.Down('X',false,false,1);
            for(int i=0;i<50;i++) engine.Down('X',false,true,2);
            Check(engine.Up('X') && sent.Single().Chord=="Ctrl+Shift+Backspace","held delete fires once");
            var events=Native.BuildInput(sent.Single());
            Check(events.Select(x=>(int)x.value.kb.vk).SequenceEqual(new[]{162,160,8,8,160,162}),"delete output key order");
            Check(!engine.Down('X',Keys.Control,false,3) && !engine.Up('X'),"Ctrl+X remains native");
            sent.Clear();
            Press(engine,'G'); Press(engine,'X');
            Check(sent.Count==0 && engine.Sequence==0,"invalid prefix cannot run deletion");
            var parent=engine.Current;
            engine.Down('M',false,false,0);
            engine.Down('M',false,true,1);
            Check(engine.Current.Parent==parent && engine.Current.Name=="Workflowy › 编辑" && sent.Count==0,"M enters child once on hold");
            engine.Up('M');
            engine.Expire(9000);
            Check(engine.Current.Parent==parent && engine.Sequence==0 && sent.Count==0,"M persists after release and waiting");
            engine.Down('J',false,false,1); engine.Down('J',false,true,2); engine.Up('J');
            Press(engine,'K');Press(engine,'H');Press(engine,'L');Press(engine,'U');
            Check(sent.Select(s=>s.Chord).SequenceEqual(new[]{"Alt+Shift+Down","Alt+Shift+Up","Shift+Tab","Tab","Ctrl+Z"}),
                "single keys inside editing child, do not reorder on repeat");
            Check(!engine.Down('M',Keys.Control,false,3) && !engine.Up('M') && engine.Current.Parent==parent,"Ctrl+M remains native");
            Press(engine,'M'); Press(engine,'J');
            Check(engine.Current==parent && sent.Last().Chord=="Down","M returns to parent J navigation");
            Press(engine,'M');Press(engine,27);
            Check(engine.Current==parent,"Esc returns to parent");
            Press(engine,'M');Press(engine,'I');
            Check(engine.Current==null,"I exits both levels for text entry");
            enter();Press(engine,'M');enter();
            Check(engine.Current==null,"Tab+W exits from child");
            enter();Press(engine,'M');
            engine.Down(9,false,false,2);Press(engine,'M');engine.Up(9);
            Check(engine.Current.Source==p.Layers[3],"Tab+M overrides M while in child");
            enter();
            sent.Clear();
            engine.Down('G',false,false,1);engine.Down('L',false,false,2);
            engine.Up('G');engine.Up('L');
            Check(engine.Sequence==0 && sent.Single().Chord=="Alt+Period","release prefix first");
            Press(engine,'G'); engine.Expire(5+Engine.SequenceTimeout);
            Check(engine.Sequence==0 && engine.Current!=null,"only pending group times out");
            Press(engine,'G');engine.Down('H',false,false,2000);engine.Up('H');
            Check(sent.Last().Chord=="Left","check elapsed on keydown even if timer delayed");
            Press(engine,'G');
            Check(!engine.Down('C',Keys.Control,false,6) && engine.Sequence==0,"native modifier cancels sequence");
            Press(engine,'Z'); Press(engine,27);
            Check(engine.Sequence==0 && engine.Current==null,"one Esc leaves layer during sequence");
            enter(); Press(engine,'G');
            engine.Down(9,false,false,6);Press(engine,'E');engine.Up(9);
            Check(engine.Current.Source==p.Layers[2] && engine.Sequence==0,"switch shortcuts preempt waiting group");
            enter(); sent.Clear(); Press(engine,'I');
            Check(engine.Current==null && sent.Count==0 && !engine.Down('X',false,false,6),"i exits without injection");
            enter(); Press(engine,'N');
            Check(engine.Current==null && sent.Single().Chord=="Shift+Enter","note enters text mode");
            enter(); Press(engine,Key.Codes["Slash"]);
            Check(engine.Current==null && sent.Last().Chord=="Ctrl+Semicolon","jump enters text mode");
            enter();Press(engine,'G');engine.Reset();
            Check(engine.Sequence==0 && engine.Current==null,"pause clears pending group");
            foreach (string key in new[]{"G","G J","M M","M Esc","Tab L","G Tab","J K","M X X","M  X","M Fn"})
            {
                var bad=p.Copy();
                bad.Layers[0].Maps.Add(new Binding(key,"Home"));
                Invalid(bad.Validate,"invalid or ambiguous sequence "+key);
            }
            var custom=p.Copy();
            custom.Layers[0].Trigger="Mouse4";
            var hold=new Engine(custom,sent.Add);
            hold.Down(Key.Mouse1,false,false,0);Press(hold,'M');Press(hold,'K');
            Check(hold.Up(Key.Mouse1) && hold.Current==null,"releasing root direct trigger exits child");
            using (var dialog=new SubLayerDialog(custom,custom.Layers[0],null))
            {
                Preview(dialog,"sub-layer");
                dialog.Show();
                dialog.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="第一键").SelectedItem="R";
                dialog.AcceptButton.PerformClick();
                Check(custom.Layers[0].Children.Single().Key=="R" && custom.Layers[0].Maps.Count(m=>m.First=="R")==6,
                    "rebind the whole editing group");
            }
            using (var dialog=new SubLayerDialog(custom,custom.Layers[0],"R"))
            {
                dialog.StartPosition=FormStartPosition.Manual; dialog.Location=new Point(-30000,-30000);
                dialog.Opacity=0;dialog.Show();
                dialog.Controls.OfType<CheckBox>().Single().Checked=false;
                dialog.AcceptButton.PerformClick();
                Check(custom.Layers[0].Children.Count==0 && custom.Layers[0].Maps.Any(m=>m.Key=="R J"),"restore temporary sequences");
            }
            custom=p.Copy();
            custom.Layers[2].Maps.Add(new Binding("D D","Ctrl+Shift+Backspace"));
            Invalid(custom.Validate,"existing D conflicts with DD");
            custom.Layers[2].Maps.Last().Key="Y Y";
            engine=new Engine(custom,sent.Add);
            engine.Down(9,false,false,1);Press(engine,'E');engine.Up(9);
            sent.Clear();
            engine.Down('Y',false,false,1);engine.Down('Y',false,true,2);engine.Up('Y');
            Check(sent.Count==0,"repeated key must be released first");
            Press(engine,'Y');
            Check(sent.Single().Chord=="Ctrl+Shift+Backspace","custom two-tap on other layer");
            using (var edit=new MappingDialog(custom,custom.Layers[0],"M J"))
            {
                Preview(edit,"sequence");
                edit.Show();
                var fields=edit.Controls.OfType<ComboBox>();
                fields.Single(c=>c.AccessibleName=="双键第一键").SelectedItem="R";
                edit.Controls.OfType<CheckBox>().Single(c=>c.Text.StartsWith("执行后")).Checked=true;
                edit.AcceptButton.PerformClick();
                var map=custom.Layers[0].Maps.Single(b=>b.Key=="R J");
                Check(map.ExitAfter && map.To=="Alt+Shift+Down" && map.Caption=="R → J","edit dual mapping in UI");
            }
            custom.Save("obj/custom.xml");
            Check(Profile.Read("obj/custom.xml").Layers[0].Maps.Single(m=>m.Key=="R J").ExitAfter,"persist map behavior");
            using (var test=new TryoutDialog(p))
            {
                test.StartPosition=FormStartPosition.Manual;test.Location=new Point(-30000,-30000);
                test.Opacity=0;test.Show();
                WindowKey(test,9);WindowKey(test,'W');WindowKey(test,'W',true);WindowKey(test,9,true);
                WindowKey(test,'M');WindowKey(test,'M',true);
                Check(test.PreviewText=="Workflowy › 编辑","preview enters child");
                WindowKey(test,'J');WindowKey(test,'J',true);
                Check(test.PreviewText==Key.Display("Alt+Shift+Down"),"preview child action");
                WindowKey(test,'M');WindowKey(test,'M',true);
                Check(test.PreviewText=="Workflowy","preview returns to Workflowy");
                WindowKey(test,'J');WindowKey(test,'J',true);
                Check(test.PreviewText==Key.Display("Down"),"J navigates again after editing child");
                WindowKey(test,'G');WindowKey(test,'G',true);
                Check(test.PreviewText.StartsWith("G  →"),"pending preview");
                WindowKey(test,'K');WindowKey(test,'K',true);
                Check(test.PreviewText==Key.Display("Ctrl+Alt+Up"),"preview sequence");
                WindowKey(test,'X');WindowKey(test,'X',true);
                Check(test.PreviewText==Key.Display("Ctrl+Shift+Backspace"),"preview only, no actual deletion");
                WindowKey(test,'I');WindowKey(test,'I',true);
                Check(test.PreviewText=="普通输入","preview i exits");
            }
        }
        static void IndicatorChecks()
        {
            var p=Profile.Read("obj/Portable.xml");
            var wf=p.Layers[0];
            Check(p.ShowIndicator && p.ShowHints && p.IndicatorOpacity==88,"floating hints default");
            var area=new Rectangle(0,0,1366,728);
            using(var view=new LayerIndicator())
            {
                view.Configure(wf,"Tab + W",true,88,0,area);
                int full=view.Height;
                Check(area.Contains(view.Bounds) && view.EntryCount==22 && view.PageCount==1 &&
                    Math.Abs(view.Opacity-.88)<.01,"all Vim bindings on one page");
                Preview(view,"hints");
                view.Configure(wf,"Tab + W",true,88,0,area,wf.Children.Single());
                Check(view.EntryCount==6 && view.Height<full &&
                    LayerIndicator.Items(wf,wf.Children.Single(),0).Single(i=>i.Caption=="J").Description=="节点下移","show child commands");
                Preview(view,"hints-move");
                view.Configure(wf,"Tab + W",true,88,'G',area);
                Check(view.EntryCount==4 && view.Height<full,"filter live leader bindings");
                Preview(view,"hints-go");
                view.Configure(wf,"Tab + W",false,70,'G',area);
                Check(view.EntryCount==0 && view.Height==Ui.S(44),"layer-only mode");
                view.Configure(p.Layers[2],"Tab + E",true,90,0,area);
                Check(view.EntryCount==p.Layers[2].Maps.Count,"hints follow selected layer");
                var custom=wf.Copy();
                custom.Maps.Add(new Binding("R R","Ctrl+F5"));
                custom.Maps.Add(new Binding("F1","Ctrl+F1"));
                custom.Maps.Add(new Binding("F2","Ctrl+F2"));
                view.Configure(custom,"Tab + W",true,88,0,area);
                Check(view.PageCount>1 && view.EntryCount==25,"extra mappings can page");
                view.Configure(custom,"Tab + W",true,88,'R',area);
                Check(view.EntryCount==1 && LayerIndicator.Items(custom,null,'R').Single().Description=="Ctrl + F5","custom chord fallback");
            }
            using (var dialog=new IndicatorDialog(p,wf))
            {
                Preview(dialog,"hint-settings");
                dialog.Show();
                var fields=dialog.Controls.OfType<CheckBox>();
                var toggle=fields.Single(c=>c.Text.StartsWith("显示当前"));
                var list=fields.Single(c=>c.Text.StartsWith("同时显示"));
                var slider=dialog.Controls.OfType<TrackBar>().Single();
                toggle.Checked=false;
                Check(!slider.Enabled && !list.Enabled,"master disable hints");
                toggle.Checked=true;list.Checked=false;slider.Value=71;
                dialog.AcceptButton.PerformClick();
                p.Save("obj/indicator.xml");
                var read=Profile.Read("obj/indicator.xml");
                Check(read.ShowIndicator && !read.ShowHints && read.IndicatorOpacity==71,"options saved and restored");
            }
            p.IndicatorOpacity=20; Invalid(p.Validate,"unreadable opacity");
        }
        static void ChromeChecks()
        {
            var p=Profile.Read("obj/Portable.xml");
            var wf=p.Layers[0];
            var chrome=new WindowContext("chrome.exe","Google Chrome",null,new IntPtr(1));
            wf.PerChromeTab=false; // Exercise the optional 1.6 shared-window behavior.
            var second=new WindowContext("CHROME.EXE","Other",null,new IntPtr(2));
            var app=new WindowContext("notepad.exe","Workflowy - Chrome");
            var edge=new WindowContext("msedge.exe","Google Chrome");
            var pending=new WindowContext("chrome.exe","",null,new IntPtr(3),true);
            var focus=chrome;
            var sent=new List<Stroke>();
            var e=new Engine(p,sent.Add,()=>focus);
            Action toggle=()=>{e.Down(9,false,false,1);Press(e,'W');e.Up(9);};
            Check(wf.ChromeMemory && ForegroundMonitor.Needed(p) &&
                !p.Layers.Skip(1).Any(l=>l.ChromeMemory),"only Workflowy opts into process memory");
            Check(Profile.Read("obj/legacy-14.xml").Layers[0].ChromeMemory,"legacy Workflowy profiles inherit memory");
            e.Expire(0);
            Check(e.Current==null && e.ChromeState==null,"Chrome alone does not activate Workflowy");
            toggle();
            var browse=e.Current;
            focus=app;
            Check(!e.Down('X',false,false,2) && !e.Up('X') && sent.Count==0 &&
                e.Current==null && e.ChromeState==browse,"first key on switch out cannot delete");
            focus=edge; e.Expire(40000);
            Check(e.Current==null && e.ChromeState==browse && !e.Down('J',false,false,40001),"keep paused across non-Chrome programs");
            focus=second;
            Check(e.Interested('J'),"first key on return checked before timer tick");
            Press(e,'J');
            Check(e.Current==browse && e.ChromeState==null && sent.Single().Chord=="Down","restore browsing to any Chrome window");
            Press(e,'M');
            var edit=e.Current;
            focus=chrome;e.Expire(5);
            Check(e.Current==edit && edit.Parent==browse && e.ChromeState==null,"changing Chrome windows stays in editing");
            focus=WindowContext.Empty; e.Expire(20);
            Check(e.Current==null && e.ChromeState==edit,"no foreground suspends editing safely");
            focus=app; e.Expire(500);
            Check(!e.Down('J',false,false,501) && !e.Up('J') && !e.Down(27,false,false,502),"J and Escape pass through while suspended");
            focus=chrome; e.Expire(1000000);Press(e,'J');
            Check(e.Current==edit && sent.Last().Chord=="Alt+Shift+Down","exact child returns after long pause");
            Press(e,'M');focus=edge;e.Expire(7);focus=chrome;e.Expire(8);
            Check(e.Current==browse,"return reflects last mode, not earlier editing");
            Press(e,'M');Press(e,27);
            Check(e.Current==browse,"Esc in restored editing exits only child");
            foreach(int exit in new[]{27,(int)'I',(int)'N',Key.Codes["Slash"],9})
            {
                if (e.Current==null) toggle();
                if (exit==9) toggle(); else Press(e,exit);
                focus=app;e.Expire(50);focus=chrome;e.Expire(100);
                Check(e.Current==null && e.ChromeState==null,"explicit exit stays off "+exit);
            }
            toggle();Press(e,'G');
            focus=app;e.Expire(50);focus=chrome;e.Expire(100);Press(e,'J');
            Check(e.Sequence==0 && sent.Last().Chord=="Down","do not restore unfinished sequences");
            e.Down('J',false,false,101);
            int before=sent.Count;
            focus=app;e.Down('J',false,true,102);focus=chrome;e.Down('J',false,true,103);
            Check(e.Up('J') && sent.Count==before,"held keys do not replay after a round trip");
            e.Down(9,false,false,104);
            focus=app;
            Check(e.RefreshBeforeRelease(9),"recheck foreground on pending Tab release");
            e.RefreshContext(105); e.Up(9);
            Check(sent.Count==before && e.Current==null,"no synthetic tap in another application");
            focus=pending; e.Expire(200);Press(e,'M');
            Check(e.Current==edit,"Chrome identified before optional address rules finish");
            focus=new WindowContext("msedge.exe","",null,new IntPtr(4),true);
            Check(!e.Down('J',false,false,201) && e.Current==null && e.ChromeState==edit,
                "suspend before another browser's address is ready");
            focus=chrome; e.Expire(300);
            Check(e.Current==edit,"restore across pending address lookup");
            focus=app;e.Expire(305);e.Reset();focus=chrome;e.Expire(310);
            Check(e.Current==null && e.ChromeState==null,"pausing discards parked session");
            e.Down(9,false,false,1);Press(e,'E');e.Up(9);
            focus=app;e.Expire(10);
            Check(e.Current.Source==p.Layers[2] && e.ChromeState==null,"non-Workflowy shortcuts keep global behavior");
            toggle();focus=edge;e.Expire(50);
            Check(e.Current==browse && e.ChromeState==null,"explicit activation outside Chrome remains usable");
            focus=chrome;e.Expire(55);Press(e,'M');focus=app;e.Expire(60);toggle();focus=chrome;e.Expire(70);
            Check(e.Current==browse && e.ChromeState==null,"explicit new Workflowy session replaces old one");
            for (int i=0;i<100;i++)
            {
                focus=app;e.Expire(100+i*2);
                focus=second;e.Expire(101+i*2);
            }
            Check(e.Current==browse && e.ChromeState==null,"many round trips preserve manual selection");
            Press(e,'M'); focus=app;e.Expire(500);
            e.Down(9,false,false,501);Press(e,'D');e.Up(9);
            Check(e.Current.Source==p.Layers[1] && e.ChromeState==edit,"other shortcuts still usable while away");
            focus=chrome;e.Expire(600);
            Check(e.Current==edit,"Chrome editing restored despite intervening desktop layer");

            var auto=p.Copy();
            var code=auto.Layers[2];
            code.Mode=MatchMode.Automatic;
            code.Rules.Add(new WindowRule(MatchKind.Application,"notepad.exe"));
            e=new Engine(auto,sent.Add,()=>focus);
            toggle();Press(e,'M');focus=app;e.Expire(50);
            Check(e.Current.Automatic && e.Current.Source==code && e.ChromeState.Child!=null,"another app can use its own rule");
            focus=chrome;e.Expire(60);
            Check(e.Current.Child!=null && e.Current.ByShortcut,"Chrome child returns after other automatic layer");
            auto.Layers[0].Mode=MatchMode.Automatic;
            var page=new WindowContext("chrome.exe","",WindowRule.ParsePage("workflowy.com"));
            focus=page;e=new Engine(auto,sent.Add,()=>focus);e.Expire(1);Press(e,'M');
            focus=app;e.Expire(5);focus=page;e.Expire(7);
            Check(e.Current.Automatic && e.Current.Child!=null,"automatic child returns on matching website");
            focus=new WindowContext("msedge.exe","",page.Page);e.Expire(8);
            Check(e.Current.Automatic && e.Current.Child==null && e.ChromeState.Child!=null,
                "separately matched browser does not inherit Chrome child");
            focus=page;e.Expire(9);
            Check(e.Current.Child!=null && e.ChromeState==null,"restore Chrome child across same automatic rule in other process");
            focus=app;e.Expire(10);focus=chrome;e.Expire(15);
            Check(e.Current==null && e.ChromeState==null,"automatic child never forced onto unmatched page");
            var held=p.Copy(); held.Layers[0].Trigger="Mouse4";
            e=new Engine(held,sent.Add,()=>focus);e.Down(Key.Mouse1,false,false,0);Press(e,'M');
            focus=app;e.Expire(10);e.Up(Key.Mouse1);focus=chrome;e.Expire(15);
            Check(e.Current==null && e.ChromeState==null,"released hold cannot resurrect");
            using (var dialog=new MatchDialog(p,wf))
            {
                Preview(dialog,"chrome-memory");
                dialog.Show();
                dialog.Controls.OfType<CheckBox>().Single().Checked=false;
                dialog.AcceptButton.PerformClick();
            }
            p.Save("obj/no-chrome.xml");
            p=Profile.Read("obj/no-chrome.xml");
            Check(!p.Layers[0].ChromeMemory && !ForegroundMonitor.Needed(p),"memory disabled in UI and persisted");
            e=new Engine(p,sent.Add,()=>focus);toggle();Press(e,'M');focus=app;e.Expire(5);
            Check(e.Current.Child!=null && e.ChromeState==null,"disabled setting retains original global behavior");
        }
        static void TabChecks()
        {
            var p=Profile.Read("obj/Portable.xml");
            var wf=p.Layers[0];
            var handle=new IntPtr(42);
            var page=WindowRule.ParsePage("https://workflowy.com/");
            var a=new WindowContext("chrome.exe","Same",page,handle,tab:"42:100");
            var b=new WindowContext("chrome.exe","Same",page,handle,tab:"42:101");
            var c=new WindowContext("chrome.exe","Same",page,handle,tab:"42:102");
            var unknown=new WindowContext("chrome.exe","Same",page,handle);
            var app=new WindowContext("notepad.exe","Same");
            var focus=a;
            var sent=new List<Stroke>();
            var e=new Engine(p,sent.Add,()=>focus);
            Action<char> activate=key=>{e.Down(9,false,false,1);Press(e,key);e.Up(9);};
            Action<WindowContext> select=w=>{focus=w;e.Expire(100);};
            Check(wf.TabMemory && !p.Layers.Skip(1).Any(l=>l.TabMemory),"Workflowy shipped with per-tab memory");
            Check(Profile.Read("obj/legacy-14.xml").Layers[0].TabMemory,"migrate earlier Workflowy settings");
            activate('W');Press(e,'M');var edit=e.Current;
            focus=b;
            Check(!e.Down('X',false,false,10) && !e.Up('X') && sent.Count==0 && e.Current==null &&
                e.StoredTabs==1,"identical titles and URLs do not share X");
            activate('W');var browse=e.Current;
            select(c);
            Check(e.Current==null && e.StoredTabs==2 && e.Interested('J'),"two parked tabs, third plain");
            focus=a;Press(e,'J');
            Check(e.Current==edit && sent.Last().Chord=="Alt+Shift+Down","restore exact edit sublayer on first key");
            select(app);select(b);Press(e,'J');
            Check(e.Current==browse && sent.Last().Chord=="Down","restore other tab after desktop switch");
            select(new WindowContext("chrome.exe","changed",null,handle,tab:b.Tab));
            Check(e.Current==browse,"title and URL changes do not change a tab's identity");
            select(new WindowContext("chrome.exe","Same",page,new IntPtr(99),tab:"99:100"));
            Check(e.Current==null,"different Chrome window is separate");
            select(a); Press(e,'I');select(b);select(a);
            Check(e.Current==null && e.StoredTabs==1,"exit editing clears that tab only");
            select(b);Press(e,'G');select(c);select(b);Press(e,'J');
            Check(e.Sequence==0 && sent.Last().Chord=="Down","don't replay pending two-key commands");
            Press(e,27);select(c);select(b);
            Check(e.Current==null && e.StoredTabs==0,"Escape stays off on return");
            activate('W');Press(e,'M');select(unknown);
            Check(e.Current==null && e.StoredTabs==1 && !e.Down('J',false,false,10),"inaccessible tab suspends immediately");
            select(new WindowContext("chrome.exe","",null,handle,true,b.Tab));
            Check(e.Current==edit,"manual tab restore independent of pending URL");
            select(unknown);select(a);
            Check(e.Current==null,"unknown cannot redirect the last state to a different tab");
            select(b);activate('W');select(a);select(b);
            Check(e.Current==null && e.StoredTabs==0,"toggle off without restoring stale editor");
            select(unknown);activate('W');
            Check(e.Current==null,"do not enable mappings on an unknown tab");
            select(c);
            Check(e.Current==browse,"quick Tab+W on first Chrome focus waits for identity");
            select(unknown);activate('W');e.Expire(1500);
            Check(e.TabUnavailable && e.Current==null,"tab not found feedback");
            select(a);
            Check(e.Current==null && !e.TabUnavailable,"unresolved activation times out");
            select(unknown);activate('W');select(app);select(a);
            Check(e.Current==null,"pending shortcut cannot follow across applications");
            select(c);e.Down('J',false,false,1);int before=sent.Count;
            select(b);select(c);e.Down('J',false,true,2);
            Check(e.Up('J') && sent.Count==before,"typematic repeats are never restored");
            select(a);e.Reset();select(c);
            Check(e.StoredTabs==0 && e.Current==null,"reset clears every tab");
            activate('E');select(b);select(app);
            Check(e.Current.Source==p.Layers[2],"ordinary layers still global");
            e.Reset();
            using (var dialog=new MatchDialog(p,wf)) Preview(dialog,"chrome-tabs");
            var user=p.Copy();
            var flow=user.Layers[2];flow.Name="Flowcore";
            using (var dialog=new MatchDialog(user,flow))
            {
                dialog.StartPosition=FormStartPosition.Manual;dialog.Location=new Point(-30000,-30000);
                dialog.Opacity=0;dialog.Show();
                dialog.Controls.OfType<CheckBox>().Single().Checked=true;
                dialog.AcceptButton.PerformClick();
            }
            user.Save("obj/custom-tabs.xml");
            user=Profile.Read("obj/custom-tabs.xml");
            Check(user.Layers[2].TabMemory,"enable tab memory for a custom layer in UI");
            e=new Engine(user,sent.Add,()=>focus);
            select(a);activate('W');Press(e,'M');select(b);activate('E');select(c);
            Check(e.Current==null && e.StoredTabs==2,"independent stored Workflowy and Flowcore layers");
            select(a);Check(e.Current.Child!=null && e.Current.Source.Workflowy,"restore Workflowy");
            select(b);Check(e.Current.Name=="Flowcore","restore custom layer");
            select(app);e.Reset();
            var held=p.Copy();held.Layers[0].Trigger="Mouse4";
            e=new Engine(held,sent.Add,()=>focus);select(a);e.Down(Key.Mouse1,false,false,1);Press(e,'M');
            select(b);e.Up(Key.Mouse1);select(a);
            Check(e.Current==null && e.StoredTabs==0,"released hold cannot return on tab switch");
            var auto=p.Copy();auto.Layers[0].Mode=MatchMode.Automatic;
            e=new Engine(auto,sent.Add,()=>focus);select(a);Press(e,'M');select(b);
            Check(e.Current.Automatic && e.Current.Child==null,"another matching tab gets its own automatic root");
            select(a);Check(e.Current.Child!=null,"automatic sublayer restored to original matching tab");
            select(b);select(new WindowContext("chrome.exe","Same",null,handle,tab:a.Tab));
            Check(e.Current==null,"automatic state still requires a matching site");
            e=new Engine(p,sent.Add,()=>focus);
            for (int i=0;i<136;i++)
            {
                focus=new WindowContext("chrome.exe","Same",page,handle,tab:"tab"+i);
                e.Expire(100+i);
                activate('W');
            }
            select(app);
            Check(e.StoredTabs==128,"session cache has a bounded size");
        }

        static void Run()
        {
            var p = Profile.Defaults();
            var sent = new List<Stroke>();
            var e = new Engine(p,sent.Add);
            int tab = Key.Codes["Tab"];
            Check(e.Triggers.Count == 1,"default only Tab");
            Check(!e.Down('D',false,false,0) && !e.Up('D') && sent.Count == 0, "normal typing");
            Check(e.Down(tab,false,false,1) && sent.Count == 0,"defer tap");
            Check(e.Down(tab,false,true,2) && e.Up(tab) && e.Current == null,"repeat, release");
            Check(sent.Single().KeysDown.SequenceEqual(new[] {9}),"native Tab on tap");
            sent.Clear();
            Check(!e.Down(tab,true,false,3) && !e.Up(tab),"modified Tab passes through");
            Check(!e.Down(tab,false,true,4),"pre-held Tab passes through");
            e.Down(tab,false,false,5);
            Check(e.Down('A',false,false,6) && e.Down('A',false,true,7) && e.Up('A'),"desktop consumes repeat");
            Check(sent.Single().KeysDown.SequenceEqual(new[] {91,162,37}),"Win Ctrl Left");
            Check(e.Down('D',false,false,8) && e.Up(tab) && e.Current == null,"release leader first");
            Check(e.Down('D',false,true,9) && e.Up('D') && sent.Count == 2,"no stray letters");
            Check(sent.Last().KeysDown.SequenceEqual(new[] {91,162,39}),"Win Ctrl Right");
            var events = Native.BuildInput(sent.Last());
            Check(Marshal.SizeOf(typeof(Native.INPUT)) == (IntPtr.Size == 8 ? 40 : 28), "native INPUT alignment");
            Check(Marshal.SizeOf(typeof(Native.PadState)) == 16, "XInput alignment");
            Check(events.Select(x => (int)x.value.kb.vk).SequenceEqual(new[] {91,162,39,39,162,91}),"reverse release order");
            Check(events.Select(x => (int)x.value.kb.flags).SequenceEqual(new[] {1,0,1,3,2,3}),"extended flags");
            sent.Clear();
            e.Down(tab,false,false,0);
            Check(!e.Down('F',false,false,1) && !e.Up('F') && e.Up(tab) && sent.Count == 0,"unmapped key");
            e.Down(tab,false,false,0);
            Check(!e.Down('D',true,false,1) && !e.Up('D') && e.Up(tab) && sent.Count == 0,"no accidental modifier");
            e.Down(tab,false,false,0);
            e.Down('J',false,false,1); e.Down('J',false,true,2);
            Check(sent.Count == 2 && sent.Last().KeysDown.Single()==40,"repeat navigation");
            Check(e.Down(27,false,false,4) && e.Up(27) && e.Current==null,"Esc cancel");
            e.Down('J',false,true,6);
            Check(e.Up('J') && e.Up(tab) && sent.Count==2,"no repeat after Esc");
            e.Down(tab,false,false,0); e.Down(32,false,false,1); e.Up(32); e.Up(tab);
            Check(sent.Count==3 && sent[2].KeysDown.Single()==91, "Win key tap");
            e.Down(tab,false,false,0); e.Down('E',false,false,1); e.Up('E'); e.Up(tab);
            Check(sent.Last().KeysDown.SequenceEqual(new[] {91,69}),"Win E");
            p.Layers[1].Trigger = "Mouse4";
            p.Layers[1].Toggle = true;
            e = new Engine(p,sent.Add);
            e.Down(Key.Mouse1,false,false,0); e.Up(Key.Mouse1);
            Check(e.Current != null && e.Current.Toggle,"toggle on");
            e.Down('D',false,false,1); e.Up('D');
            Check(sent.Last().KeysDown.Single()==35,"second layer D is End");
            e.Down(Key.Mouse1,false,false,2); e.Up(Key.Mouse1);
            Check(e.Current==null, "toggle off");
            e.Down(Key.Mouse1,false,false,4); e.Up(Key.Mouse1);
            e.Expire(4 + Engine.Timeout);
            Check(e.Current == null,"idle timeout");
            e.Down(tab,false,false,5); e.Down(Key.Mouse1,false,false,6);
            e.Up(tab); e.Up(Key.Mouse1);
            Check(e.Current!=null && e.Current.Toggle,"switch layers");
            p.Layers[1].Trigger = "PadLB";
            e = new Engine(p,sent.Add);
            e.Down(Key.Codes["PadLB"],false,false,0);
            Check(e.Current != null,"pad press");
            e.PadLost();
            Check(e.Current == null && e.Down(Key.Codes["PadLB"],false,false,3),"pad disconnect and reconnect");
            p.Layers[1].Trigger = "Tab";
            Invalid(p.Validate,"duplicate trigger");
            p.Layers[1].Trigger = "A";
            Invalid(p.Validate,"mapped trigger");
            p.Layers[1].Trigger = "Fn";
            Invalid(p.Validate,"unobservable Fn");
            p = Profile.Defaults();
            p.Layers[0].Maps.Add(new Binding("W","Win+L"));
            Invalid(p.Validate,"reserved lock key");
            p.Layers[0].Maps.Last().To = "Ctrl+F99";
            Invalid(p.Validate,"invalid output");
            p = Profile.Defaults();
            p.Save("obj/test.xml");
            p.Save("obj/test.xml");
            var read = Profile.Read("obj/test.xml");
            Check(read.Layers.Count==2 && read.Layers[0].Maps[1].To=="Win+Ctrl+Right","XML roundtrip");
            using (var main = new MainForm(read,"obj/preview.xml",true)) Preview(main,"main");
            using (var dlg = new MappingDialog(read,read.Layers[0],"A")) Preview(dlg,"edit");
            Check(!File.Exists("obj/preview.xml"), "opening settings has no side effects");
            using (var dialog = new TryoutDialog(read))
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-30000,-30000);
                dialog.Opacity = 0;
                dialog.Show();
                WindowKey(dialog,9);
                WindowKey(dialog,'A');
                Check(dialog.PreviewText == Key.Display("Win+Ctrl+Left"), "WinForms Tab+A preview");
                WindowKey(dialog,'A',true);
                WindowKey(dialog,9,true);
                WindowKey(dialog,'D');
                Check(dialog.PreviewText == "D", "WinForms key-up ends layer");
                WindowKey(dialog,'D',true);
                WindowKey(dialog,9);
                WindowKey(dialog,'D');
                Check(dialog.PreviewText == Key.Display("Win+Ctrl+Right"), "WinForms Tab+D preview");
                Preview(dialog,"tryout");
            }
            sent.Clear();
            e = new Engine(read,sent.Add);
            for (int i=0; i<200; i++)
            {
                e.Down(tab,false,false,i);
                e.Down('A',false,false,i);
                e.Up('A');
                e.Down('D',false,false,i);
                e.Up(tab);
                e.Up('D');
            }
            Check(sent.Count == 400 && e.Current == null && !e.Interested('D'), "200 rapid desktop pairs");
            e.Down(tab,false,false,Int32.MaxValue - 3);
            e.Expire(Int32.MinValue + 5);
            Check(e.Current != null, "timer wrap");
            e.Reset();
            Check(e.Current == null && !e.Up(tab), "stop clears state without tap");
            e.Down(tab,false,false,1);
            e.Expire(Engine.Timeout + 2);
            Check(e.Current == null && e.Up(tab) && sent.Count == 400, "lost trigger release timeout");
            CycleChecks();
            WorkflowyChecks();
            ContextChecks();
            ShortcutChecks();
            VimChecks();
            IndicatorChecks();
            ChromeChecks();
            TabChecks();
        }
        [STAThread] static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--icon") { IconFile(); return 0; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Run();
                Console.WriteLine("PASS {0} checks (no live input hooks or key injection)",count);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
