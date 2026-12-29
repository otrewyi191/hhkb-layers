using System;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace HHKB
{
    // UI Automation can block in another application. All provider calls stay on the
    // background MTA, never on the keyboard hook or WinForms message pump.
    internal sealed class ForegroundMonitor : IDisposable
    {
        static readonly string[] browsers = {
            "chrome.exe","msedge.exe","firefox.exe","brave.exe","vivaldi.exe","opera.exe","chromium.exe"
        };
        internal static bool IsBrowser(string app) { return browsers.Contains(app,StringComparer.OrdinalIgnoreCase); }
        readonly bool websites, titles;
        readonly ChromeTabMonitor tabs;
        volatile bool stopped;
        volatile WindowContext request;
        volatile Reading result;
        WindowContext window = WindowContext.Empty, last = WindowContext.Empty, pending;
        int checkedAt, requestedAt;
        sealed class Reading
        {
            internal WindowContext Request;
            internal Uri Address;
            internal int Tick;
        }
        internal ForegroundMonitor(Profile profile)
        {
            if (profile.Layers.Any(l=>l.Maps.Count>0 && l.TabMemory)) tabs=new ChromeTabMonitor();
            var rules = profile.Layers.Where(l => l.Maps.Count > 0 && l.Mode != MatchMode.Global).SelectMany(l => l.Rules);
            websites = rules.Any(r => r.Kind == MatchKind.Website);
            titles = rules.Any(r => r.Kind == MatchKind.Title || r.Kind == MatchKind.TitleSegment);
        }
        internal static bool Needed(Profile profile)
        {
            return profile.Layers.Any(l=>l.Maps.Count>0 && (l.Mode!=MatchMode.Global || l.ChromeMemory));
        }

        internal void Start()
        {
            if (tabs!=null) tabs.Start();
            if (!websites) return;
            var worker = new Thread(ObserveAddress) { IsBackground = true, Name = "HHKB address bar" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }
        public void Dispose()
        {
            stopped=true; request=null; result=null;
            if (tabs!=null) tabs.Dispose();
        }

        internal void TabSwitchKey(int code)
        {
            if (tabs!=null && window.Chrome &&
                (code==9 || code==33 || code==34 || code=='T' || code=='W' || code=='N' ||
                (code>='1' && code<='9')) && Native.GetAsyncKeyState(0x11)<0)
                tabs.Switching();
        }

        internal WindowContext Read()
        {
            IntPtr handle = Native.GetForegroundWindow();
            int now = Environment.TickCount;
            if (window.Handle != handle || unchecked((uint)(now-checkedAt)) >= 55)
            {
                checkedAt = now;
                string app = window.Handle == handle && window.App!="" ? window.App : Native.ProcessFile(handle);
                bool browser = websites && IsBrowser(app);
                string title = app != "" && (titles || browser) ? Native.Caption(handle) : "";
                if (Native.GetForegroundWindow() != handle) return WindowContext.Resolving;
                if (handle != window.Handle || app != window.App || title != window.Title)
                {
                    SetWindow(new WindowContext(app,title,null,handle),now,browser);
                }
            }
            if (tabs!=null)
            {
                string tab=tabs.Read(window.Chrome ? handle : IntPtr.Zero);
                if (tab!=window.Tab)
                    SetWindow(new WindowContext(window.App,window.Title,null,handle,false,tab),now,websites && window.Chrome);
            }
            var sample = result;
            // Do not restore/re-enter layers during a page-title change while the URL
            // is still unknown. A missing provider must not block other rules indefinitely.
            if (request != null && (sample == null || sample.Request != window) &&
                unchecked((uint)(now-requestedAt)) < 750) return pending;
            if (request == null || sample == null || sample.Request != window ||
                unchecked((uint)(Environment.TickCount-sample.Tick)) > 1100 || sample.Address == null)
                return last = window;
            if (last.Handle != window.Handle || last.Page != sample.Address)
                last = new WindowContext(window.App,window.Title,sample.Address,window.Handle,false,window.Tab);
            return last;
        }

        void SetWindow(WindowContext next,int now,bool browser)
        {
            window=last=next;
            requestedAt=now;
            request=browser ? next : null;
            pending=browser ? new WindowContext(next.App,next.Title,null,next.Handle,true,next.Tab) : null;
        }

        void ObserveAddress()
        {
            var reader = new AddressBar();
            while (!stopped)
            {
                var current = request;
                if (current == null)
                {
                    result = null;
                    reader.Clear();
                    Thread.Sleep(80);
                    continue;
                }
                Uri page = reader.Read(current.Handle);
                if (!stopped && request == current && Native.GetForegroundWindow() == current.Handle)
                    result = new Reading { Request = current, Address = page, Tick = Environment.TickCount };
                Thread.Sleep(page == null ? 310 : 180);
            }
        }
    }

    internal sealed class AddressBar
    {
        IntPtr owner;
        AutomationElement bar;
        internal void Clear() { owner = IntPtr.Zero; bar = null; }

        static AutomationElement FindBar(IntPtr window)
        {
            var root = AutomationElement.FromHandle(window);
            // Only query known browser UI. Never read arbitrary input or document values.
            var edits = new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
                new OrCondition(
                    new PropertyCondition(AutomationElement.ClassNameProperty,"OmniboxViewViews"),
                    new PropertyCondition(AutomationElement.AutomationIdProperty,"addressEditBox"),
                    new PropertyCondition(AutomationElement.AutomationIdProperty,"urlbar-input"),
                    new PropertyCondition(AutomationElement.NameProperty,"Address and search bar"),
                    new PropertyCondition(AutomationElement.NameProperty,"地址和搜索栏")));
            var candidate = root.FindFirst(TreeScope.Descendants,edits);
            if (candidate == null) return null;
            var ancestor = candidate;
            for (int depth=0; depth<32 && ancestor!=null; depth++)
            {
                if (ancestor == root) return candidate;
                if (ancestor.Current.ControlType == ControlType.Document) break;
                ancestor = TreeWalker.RawViewWalker.GetParent(ancestor);
            }
            return null;
        }

        internal Uri Read(IntPtr window)
        {
            if (window == IntPtr.Zero || Native.GetForegroundWindow() != window) return null;
            try
            {
                if (owner != window || bar == null)
                {
                    bar = FindBar(window);
                    owner = window;
                }
                if (bar == null || bar.Current.IsPassword || bar.Current.HasKeyboardFocus) return null;
                if (bar.Current.IsOffscreen) { Clear(); return null; }
                object pattern;
                if (!bar.TryGetCurrentPattern(ValuePattern.Pattern,out pattern)) return null;
                string url = ((ValuePattern)pattern).Current.Value;
                if (bar.Current.HasKeyboardFocus || Native.GetForegroundWindow() != window) return null;
                return WindowRule.ParsePage(url);
            }
            catch (Exception) { Clear(); return null; } // Missing provider, window closed or access denied.
        }
    }
}
