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
            var page = new WindowContext("chrome.exe","Work",WindowRule.ParsePage("https://app.workflowy.com/list/1?ignored=1#abc"));
            var otherTab = new WindowContext("chrome.exe","Work",WindowRule.ParsePage("https://notworkflowy.com/list/1"));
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
            focus=new WindowContext("chrome.exe","Updated title",page.Page);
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
            using(var main=new MainForm(p,"obj/preview.xml",true)) Preview(main,"shortcuts");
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
                Check(dialog.PreviewText==Key.Display("Ctrl+Alt+Up"),"WinForms preview maps W");
                WindowKey(dialog,tab); WindowKey(dialog,'W'); WindowKey(dialog,tab,true); WindowKey(dialog,'W',true);
                Check(dialog.PreviewText=="普通输入","WinForms preview toggles off");
            }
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
