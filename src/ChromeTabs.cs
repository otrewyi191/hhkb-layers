using System;
using System.Threading;
using System.Windows.Automation;

namespace HHKB
{
    // The native tab strip's selection provider distinguishes even two identical
    // pages. Never use a page's own ARIA tabs, the title, URL or position as an ID.
    internal sealed class ChromeTabReader : IDisposable
    {
        readonly Action changed;
        AutomationElement strip;
        SelectionPattern selection;
        IntPtr owner;
        AutomationEventHandler handler;
        internal ChromeTabReader(Action changed) { this.changed=changed; }

        bool Connect(IntPtr window)
        {
            Clear();
            var root=AutomationElement.FromHandle(window);
            var element=root.FindFirst(TreeScope.Descendants,new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Tab),
                new PropertyCondition(AutomationElement.ClassNameProperty,"TabContainer")));
            if (element==null) return false;
            var parent=TreeWalker.RawViewWalker.GetParent(element);
            if (parent==null || parent.Current.ClassName!="TabStrip") return false;
            object pattern;
            if (!element.TryGetCurrentPattern(SelectionPattern.Pattern,out pattern)) return false;
            selection=(SelectionPattern)pattern;
            strip=element;
            owner=window;
            if (changed!=null)
            {
                handler=delegate { changed(); };
                try
                {
                    Automation.AddAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent,
                        strip,TreeScope.Descendants,handler);
                }
                catch (Exception) { handler=null; } // Polling also covers missing notifications.
            }
            return true;
        }

        internal string Read(IntPtr window)
        {
            try
            {
                if (window==IntPtr.Zero || (owner!=window && !Connect(window))) return null;
                var selected=selection.Current.GetSelection();
                if (selected.Length!=1) return null;
                var tab=selected[0];
                if (tab.Current.ControlType!=ControlType.TabItem || tab.Current.ClassName!="Tab") return null;
                int[] id=tab.GetRuntimeId();
                if (id==null || id.Length==0) return null;
                return tab.Current.ProcessId+":"+window.ToInt64()+":"+String.Join(".",id);
            }
            catch (Exception) { Clear(); return null; }
        }
        internal void Clear()
        {
            if (handler!=null)
            {
                try { Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent,strip,handler); }
                catch (Exception) { } // A closed browser may have already removed the provider.
            }
            owner=IntPtr.Zero;
            strip=null;
            selection=null;
            handler=null;
        }
        public void Dispose() { Clear(); }
    }

    // All cross-process UI Automation runs on this MTA, never on the input hook.
    internal sealed class ChromeTabMonitor : IDisposable
    {
        sealed class Reading
        {
            internal IntPtr Window;
            internal int Revision, Tick;
            internal string Id;
        }
        volatile Reading sample;
        IntPtr requested;
        volatile bool stopped;
        int revision, skipUntil;
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        int started;

        internal void Start()
        {
            var worker=new Thread(Run) { IsBackground=true, Name="HHKB Chrome tabs" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            Interlocked.Exchange(ref started,1);
        }
        void Signal()
        {
            try { wake.Set(); } catch (ObjectDisposedException) { }
        }
        void Changed()
        {
            Interlocked.Increment(ref revision);
            Signal();
        }
        internal void Switching()
        {
            if (Interlocked.CompareExchange(ref requested,IntPtr.Zero,IntPtr.Zero)==IntPtr.Zero) return;
            // The low-level hook sees Ctrl+Tab before Chrome processes it.
            Volatile.Write(ref skipUntil,unchecked(Environment.TickCount+65));
            Changed();
        }
        internal string Read(IntPtr window)
        {
            if (Interlocked.Exchange(ref requested,window)!=window) Changed();
            var s=sample;
            if (s==null || s.Window!=window || s.Revision!=Volatile.Read(ref revision) ||
                unchecked((uint)(Environment.TickCount-s.Tick))>250) return null;
            return s.Id;
        }
        void Run()
        {
            try
            {
                using (var reader=new ChromeTabReader(Changed))
                {
                    while (!stopped)
                    {
                        int version=Volatile.Read(ref revision);
                        IntPtr window=Interlocked.CompareExchange(ref requested,IntPtr.Zero,IntPtr.Zero);
                        if (window==IntPtr.Zero)
                        {
                            reader.Clear();
                            sample=null;
                            wake.WaitOne(250);
                            continue;
                        }
                        int delay=unchecked(Volatile.Read(ref skipUntil)-Environment.TickCount);
                        if (delay>0 && delay<=65) { wake.WaitOne(delay); continue; }
                        string id=Native.GetForegroundWindow()==window ? reader.Read(window) : null;
                        if (Native.GetForegroundWindow()==window && version==Volatile.Read(ref revision))
                            sample=new Reading { Window=window, Revision=version, Id=id, Tick=Environment.TickCount };
                        wake.WaitOne(id==null ? 180 : 45);
                    }
                }
            }
            finally { wake.Dispose(); }
        }
        public void Dispose()
        {
            stopped=true;
            Signal();
            if (Volatile.Read(ref started)==0) wake.Dispose();
        }
    }
}
