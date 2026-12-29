using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace HHKB
{
    // Pure input state machine. It keeps only the trigger and consumed keys until key-up.
    internal sealed class Stroke
    {
        internal readonly int[] KeysDown;
        internal readonly bool Repeat;
        internal readonly bool ExitAfter;
        internal readonly string Chord;
        internal Stroke(string chord, bool exitAfter = false)
        {
            Chord = chord;
            ExitAfter = exitAfter || chord=="ExitLayer";
            KeysDown = chord=="ExitLayer" ? new int[0] : chord.Split('+').Select(x => Key.Codes[x]).ToArray();
            Repeat = KeysDown.Length == 1 && new[] { "Left", "Down", "Up", "Right",
                "Home", "End", "PageUp", "PageDown", "VolumeUp", "VolumeDown" }.Contains(chord);
        }
    }

    internal sealed class Layout
    {
        internal readonly Layer Source;
        internal readonly int Position;
        internal readonly string Name;
        internal readonly int Trigger;
        internal readonly bool Toggle;
        internal readonly bool Automatic;
        internal readonly bool ByShortcut;
        internal readonly Stroke Tap;
        internal readonly Dictionary<int, Stroke> Map = new Dictionary<int, Stroke>();
        internal readonly Dictionary<int,Dictionary<int,Stroke>> Sequences = new Dictionary<int,Dictionary<int,Stroke>>();
        internal readonly Dictionary<int,Layout> Children = new Dictionary<int,Layout>();
        internal readonly Layout Parent;
        internal readonly SubLayer Child;
        internal Layout(Layer layer, int position = 0, bool automatic = false, bool byShortcut = false)
        {
            Source = layer;
            Position = position;
            Name = layer.Name;
            Automatic = automatic;
            ByShortcut = byShortcut;
            Trigger = automatic || byShortcut || position > 0 ? 0 : Key.Codes[layer.Trigger];
            Toggle = automatic || byShortcut || position > 0 || layer.Toggle;
            if (!Toggle && Trigger < Key.Mouse1) Tap = new Stroke(layer.Trigger);
            foreach (var b in layer.Maps)
            {
                var table = Map;
                if (b.First!="")
                {
                    int first=Key.Codes[b.First];
                    if (!Sequences.TryGetValue(first,out table))
                        Sequences.Add(first,table=new Dictionary<int,Stroke>());
                }
                table.Add(Key.Codes[b.Last],new Stroke(b.To,b.ExitAfter));
            }
            foreach (var child in layer.Children)
            {
                int key=Key.Codes[child.Key];
                Children.Add(key,new Layout(this,child,Sequences[key]));
                Sequences.Remove(key);
            }
        }

        Layout(Layout parent, SubLayer child, Dictionary<int,Stroke> commands)
        {
            Parent=parent;
            Child=child;
            Source=parent.Source;
            Position=parent.Position;
            Name=parent.Name+" › "+child.Name;
            Trigger=parent.Trigger;
            Toggle=parent.Toggle;
            Automatic=parent.Automatic;
            ByShortcut=parent.ByShortcut;
            Map=commands;
        }
    }

    internal sealed class Engine
    {
        internal readonly HashSet<int> Triggers = new HashSet<int>();
        readonly Dictionary<int, Layout> direct = new Dictionary<int, Layout>();
        readonly Dictionary<int, Dictionary<int, Layout>> shortcuts = new Dictionary<int, Dictionary<int, Layout>>();
        readonly Dictionary<int, Stroke> prefixes = new Dictionary<int, Stroke>();
        readonly HashSet<int> modifierTargets = new HashSet<int>();
        int prefix;
        Stroke pending;
        readonly List<Layout> cycle = new List<Layout>();
        readonly int forward = -1, back = -1, cycleTimeout;
        readonly bool includeBase;
        int activator;
        internal volatile Layout Current;
        // Separate from the automatic-rule stack. Child layouts already identify
        // their exact parent, so no key history needs to survive a focus change.
        internal volatile Layout ChromeState;
        bool inChrome;
        sealed class PausedLayer
        {
            internal Layout View;
            internal int Activator, Elapsed, At;
        }
        const string Shared="*";
        const int MaxTabs=128;
        readonly Dictionary<string,PausedLayer> parked=new Dictionary<string,PausedLayer>();
        string tab;
        internal volatile int StoredTabs;
        internal volatile bool TabUnavailable;
        Layout waiting;
        int waitSince, waitKey;
        IntPtr chromeWindow;
        internal const int SequenceTimeout = 1500;
        internal volatile int Sequence;
        int sequenceSince;
        bool sequenceUsed;
        internal const int Timeout = 15000;
        readonly Dictionary<int, Stroke> consumed = new Dictionary<int, Stroke>();
        readonly Action<Stroke> send;
        readonly Func<WindowContext> foreground;
        readonly List<Layout> automatic = new List<Layout>();
        WindowContext focus;
        bool resolving;
        // An automatic context temporarily covers the manually selected layer.
        // Keep the match separate from Current so that Esc can dismiss it until focus changes.
        Layout match, saved;
        int savedActivator, savedElapsed;
        int lastUse;
        bool tap;

        internal Engine(Profile profile, Action<Stroke> send, Func<WindowContext> foreground = null)
        {
            profile.Validate();
            this.send = send;
            this.foreground = foreground;
            foreach (Layer l in profile.Layers)
            {
                if (l.Mode == MatchMode.Automatic && l.Maps.Count != 0)
                    automatic.Add(new Layout(l,0,true));
                if (l.Trigger != "" && l.Maps.Count != 0)
                    direct.Add(Key.Codes[l.Trigger], new Layout(l));
                if (l.Shortcut != "" && l.Maps.Count != 0)
                {
                    string first = LayerShortcuts.Prefix(l.Shortcut);
                    int key = Key.Codes[LayerShortcuts.Ending(l.Shortcut)];
                    Keys mods;
                    int start;
                    if (LayerShortcuts.Modifiers.TryGetValue(first,out mods))
                    {
                        start = (int)mods;
                        modifierTargets.Add(key);
                    }
                    else
                    {
                        start = Key.Codes[first];
                        prefixes[start] = new Stroke(first);
                    }
                    if (!shortcuts.ContainsKey(start)) shortcuts[start] = new Dictionary<int,Layout>();
                    shortcuts[start].Add(key,new Layout(l,0,false,true));
                }
            }
            Triggers.UnionWith(direct.Keys);
            includeBase = profile.IncludeBase;
            cycleTimeout = profile.CycleSeconds * 1000;
            if (profile.CycleEnabled)
            {
                foreach (Layer layer in profile.Playable) cycle.Add(new Layout(layer,cycle.Count+1));
                if (cycle.Count > 0)
                {
                    if (profile.NextKey != "") Triggers.Add(forward = Key.Codes[profile.NextKey]);
                    if (profile.PreviousKey != "") Triggers.Add(back = Key.Codes[profile.PreviousKey]);
                }
            }
            if (Triggers.Count == 0 && automatic.Count == 0 && shortcuts.Count == 0)
                throw new InvalidOperationException("请给有映射的层设置组合键、自动匹配、直达键或循环。");
        }

        internal void Cancel(bool keepHeldPrefix = false)
        {
            // A rule change or a timeout can occur between Tab down and the next
            // key. Finish that chord, but don't replay the old layer's tap.
            if (!keepHeldPrefix) prefix = 0;
            pending = null;
            Sequence = 0;
            Current = null;
            activator = 0;
            tap = false;
            // Suppress repeats until their matching up event, even if the layer is gone.
            foreach (int code in consumed.Keys.ToArray()) consumed[code] = null;
        }

        internal void Reset()
        {
            Sequence = 0;
            prefix = 0;
            pending = null;
            match = saved = null;
            ChromeState = null;
            parked.Clear();
            StoredTabs=0;
            TabUnavailable=false;
            tab=null;
            waiting=null;
            inChrome = false;
            focus = null;
            resolving = false;
            Current = null;
            activator = 0;
            tap = false;
            consumed.Clear();
        }

        internal void Expire(int now)
        {
            RefreshContext(now);
            ExpireSequence(now);
            if (resolving || Current == null || Current.Automatic || Current.ByShortcut) return;
            int timeout = Current.Position == 0 ? Timeout : cycleTimeout;
            if (timeout > 0 && unchecked((uint)(now - lastUse)) >= timeout) Cancel(keepHeldPrefix: true);
        }

        void ExpireSequence(int now)
        {
            if (Sequence!=0 && !consumed.ContainsKey(Sequence) &&
                unchecked((uint)(now-sequenceSince)) >= SequenceTimeout) Sequence=0;
        }

        internal bool Interested(int code)
        {
            return prefix != 0 || prefixes.ContainsKey(code) || modifierTargets.Contains(code) ||
                automatic.Count != 0 || Current != null || parked.Count!=0 || waiting!=null ||
                Triggers.Contains(code) || consumed.ContainsKey(code);
        }

        internal bool RefreshBeforeRelease(int code)
        {
            return prefix==code || (Current!=null && Current.Trigger==code);
        }

        bool Allowed(Layout l)
        {
            if (NeedsTab(l)) return false;
            return l.ByShortcut || foreground == null || l.Source.Mode == MatchMode.Global || l.Source.MatchScore(focus) > 0;
        }

        bool NeedsTab(Layout l) { return inChrome && tab==null && l.Source.TabMemory; }

        void Forget(string id)
        {
            if (id==null || !parked.Remove(id)) return;
            if (id==Shared) ChromeState=null;
            else StoredTabs--;
        }

        void Park(string id,int now)
        {
            if (id!=null)
            {
                Forget(id);
                if (id!=Shared && StoredTabs>=MaxTabs)
                    Forget(parked.Where(x=>x.Key!=Shared).OrderByDescending(x=>unchecked((uint)(now-x.Value.At))).First().Key);
                parked.Add(id,new PausedLayer { View=Current, Activator=activator,
                    Elapsed=unchecked(now-lastUse), At=now });
                if (id==Shared) ChromeState=Current;
                else StoredTabs++;
            }
            // Sequences, delayed taps and repeating keys belong to the old tab.
            bool automaticEntry=Current.Automatic;
            Cancel();
            if (automaticEntry) Current=match;
            else match=saved=null;
        }

        internal void RefreshContext(int now)
        {
            if (foreground == null) return; // offline tryout
            var snapshot = foreground();
            resolving = snapshot.Pending;
            bool crossing = inChrome != snapshot.Chrome;
            string nextTab=snapshot.Chrome ? snapshot.Tab : null;
            bool tabChanged=tab!=nextTab;
            if (snapshot.Handle!=chromeWindow || !snapshot.Chrome) waiting=null;
            if (waiting!=null && unchecked((uint)(now-waitSince))>=1000)
            {
                waiting=null;
                TabUnavailable=true;
            }
            if (snapshot.Handle!=chromeWindow || !snapshot.Chrome || nextTab!=null) TabUnavailable=false;
            if (inChrome && Current!=null && Current.Source.ChromeMemory)
            {
                if (Current.Source.TabMemory && (crossing || tabChanged)) Park(tab,now);
                else if (crossing) Park(Shared,now);
            }
            else if (crossing && snapshot.Chrome && Current!=null && Current.Source.TabMemory && !Current.Automatic)
                Cancel();
            inChrome=snapshot.Chrome;
            chromeWindow=snapshot.Handle;
            tab=nextTab;
            if (snapshot==focus && !crossing && !tabChanged && waiting==null) return;
            if (!resolving)
            {
                focus=snapshot;
                ApplyRules(now);
            }
            else if (Current==null || !Current.ByShortcut) Sequence=0;
            if (!inChrome) return;
            if (tab!=null && parked.ContainsKey(tab)) RestoreChrome(tab,now);
            else if (ChromeState!=null && (crossing || !resolving)) RestoreChrome(Shared,now);
            if (tab!=null && waiting!=null)
            {
                var target=waiting;
                waiting=null;
                bool off=Current!=null && Current.Source==target.Source;
                Cancel();
                saved=null;
                if (!off) { Current=target; activator=waitKey; lastUse=now; }
            }
        }

        void RestoreChrome(string id,int now)
        {
            var state=parked[id];
            var previous=state.View;
            if (resolving && !previous.ByShortcut) return;
            Forget(id);
            if (previous.Automatic)
            {
                // Never force an automatic website layer onto a different site.
                if (Current!=null && Current.Automatic && Current.Source==previous.Source)
                    Current=previous;
                return;
            }
            if (!Allowed(previous) || (!previous.Toggle && !consumed.ContainsKey(state.Activator))) return;
            Cancel(keepHeldPrefix:true);
            saved=null;
            activator=state.Activator;
            lastUse=unchecked(now-state.Elapsed);
            Current=previous;
        }

        void ApplyRules(int now)
        {
            Layout next = null;
            int best = 0;
            foreach (var candidate in automatic)
            {
                if (NeedsTab(candidate)) continue;
                int score = candidate.Source.MatchScore(focus);
                if (score <= best) continue;
                best = score;
                next = candidate;
            }
            // A deliberate shortcut overrides automatic activation, including a change of tab.
            // Remember the match so Esc doesn't immediately reactivate the layer.
            if (Current != null && Current.ByShortcut)
            {
                match = next;
                saved = null;
                return;
            }
            if (match == next)
            {
                if (Current != null && !Allowed(Current)) Cancel(keepHeldPrefix: true);
                return;
            }
            if (match == null)
            {
                saved = Current;
                savedActivator = activator;
                savedElapsed = unchecked(now - lastUse);
            }
            Cancel(keepHeldPrefix: true);
            match = next;
            if (next != null)
            {
                Current = next;
                lastUse = now;
                return;
            }
            if (saved != null && Allowed(saved) && (saved.Toggle || consumed.ContainsKey(savedActivator)))
            {
                Current = saved;
                activator = savedActivator;
                lastUse = unchecked(now - savedElapsed);
            }
            saved = null;
        }

        internal void Preview(Layer layer)
        {
            if (foreground != null) throw new InvalidOperationException();
            Reset();
            Current = new Layout(layer,0,true);
        }

        Layout Step(int direction)
        {
            // A direct entry into a cycle member counts as starting at that position.
            int at = Current == null ? -1 : cycle.FindIndex(x => x.Source == Current.Source);
            if (at < 0 && direction < 0) at = cycle.Count;
            for (int i=0; i<cycle.Count; i++)
            {
                int target = at + direction;
                if (includeBase && (target < 0 || target >= cycle.Count)) return null;
                at = (target + cycle.Count) % cycle.Count;
                if (Allowed(cycle[at])) return cycle[at];
            }
            return null;
        }

        void Enter(Layout next, int code, int now)
        {
            if (next!=null && next.Source.ChromeMemory)
                Forget(next.Source.TabMemory ? tab : Shared);
            waiting=null;
            Cancel();
            consumed[code] = null;
            if (next == null) return;
            activator = code;
            lastUse = now;
            tap = next.Tap != null;
            Current = next;
        }

        void ChangeDepth(Layout next,int code,int now)
        {
            // Retain the root activator so releasing a held trigger still closes the whole layer.
            int rootKey=activator;
            Cancel();
            consumed[code]=null;
            lastUse=now;
            activator=rootKey;
            Current=next;
        }

        internal bool Down(int code, bool modified, bool alreadyDown, int now)
        {
            return Down(code,modified ? Keys.Modifiers : Keys.None,alreadyDown,now);
        }

        void FlushPrefix()
        {
            Stroke original = pending;
            pending = null;
            prefix = 0;
            if (original != null) Emit(original);
        }

        bool TryShortcut(int code, Keys modifiers, bool alreadyDown, int now)
        {
            bool plain = modifiers == Keys.None;
            int start = plain ? prefix : (int)modifiers;
            Dictionary<int,Layout> choices;
            Layout target;
            if (!alreadyDown && start != 0 && shortcuts.TryGetValue(start,out choices) &&
                choices.TryGetValue(code,out target))
            {
                bool off = Current != null && Current.Source == target.Source;
                saved = null;
                if (NeedsTab(target))
                {
                    // When Chrome has just become foreground, a tab may still be
                    // resolving. Never bind an input layer to an unknown tab.
                    Enter(null,code,now);
                    waiting=target; waitSince=now; waitKey=code;
                }
                else Enter(off ? null : target,code,now);
                // Enter clears the deferred tap. Keep a held prefix available for another
                // intentional press, but never turn a keyboard repeat into another toggle.
                if (plain) prefix = start;
                return true;
            }
            if (prefix != 0) FlushPrefix();
            Stroke original;
            if (!plain || alreadyDown || !prefixes.TryGetValue(code,out original)) return false;
            Sequence = 0;
            prefix = code;
            Stroke mapped;
            pending = Current != null && Current.Map.TryGetValue(code,out mapped) ? mapped : original;
            consumed[code] = null;
            return true;
        }

        internal bool Down(int code, Keys modifiers, bool alreadyDown, int now)
        {
            bool modified = modifiers != Keys.None;
            RefreshContext(now);
            Stroke stroke;
            if (consumed.TryGetValue(code, out stroke))
            {
                if ((!resolving || (Current != null && Current.ByShortcut)) && stroke != null && stroke.Repeat && Current != null && !modified)
                {
                    lastUse = now;
                    send(stroke);
                }
                return true;
            }
            if (waiting!=null) waiting=null;
            if (Current != null)
            {
                tap = false;
                if (code == (int)Keys.Escape)
                {
                    if (Current.Parent!=null)
                    {
                        ChangeDepth(Current.Parent,code,now);
                        return true;
                    }
                    Cancel();
                    consumed[code] = null;
                    return true;
                }
            }
            if (shortcuts.Count != 0 && TryShortcut(code,modifiers,alreadyDown,now)) return true;
            if (resolving && (Current == null || !Current.ByShortcut)) return false;
            // Preserve native Ctrl/Shift/Alt/Win shortcuts and keys held before entry.
            if (modified || Key.IsModifier(code)) { Sequence=0; return false; }
            if (alreadyDown) return false;
            Layout next;
            if (code == forward || code == back)
            {
                next = Step(code == forward ? 1 : -1);
                if (next == null && Current == null) return false;
                Enter(next,code,now);
                return true;
            }
            if (direct.TryGetValue(code, out next))
            {
                if (!Allowed(next)) return false;
                bool turnOff = next.Toggle && Current != null && next.Source == Current.Source;
                Enter(turnOff ? null : next,code,now);
                return true;
            }
            if (Current == null) return false;
            ExpireSequence(now);
            if (Sequence!=0)
            {
                // A wrong second key must never fall through to a single-key command (e.g. X).
                int leader=Sequence;
                if (!Current.Sequences[leader].TryGetValue(code,out stroke))
                {
                    Sequence=0;
                    consumed[code]=null;
                    return true;
                }
                sequenceUsed=true;
                if (!consumed.ContainsKey(leader)) Sequence=0;
            }
            else if (Current.Parent!=null && code==Key.Codes[Current.Child.Key])
            {
                ChangeDepth(Current.Parent,code,now);
                return true;
            }
            else if (Current.Children.TryGetValue(code,out next))
            {
                ChangeDepth(next,code,now);
                return true;
            }
            else if (Current.Sequences.ContainsKey(code))
            {
                consumed[code]=null;
                sequenceSince=lastUse=now;
                sequenceUsed=false;
                Sequence=code;
                return true;
            }
            else if (!Current.Map.TryGetValue(code,out stroke)) return false;
            lastUse = now;
            consumed[code] = stroke;
            Emit(stroke);
            return true;
        }

        void Emit(Stroke stroke)
        {
            // Keep the implicit text-entry behavior of classic Workflowy mappings.
            if (stroke.ExitAfter || (Current!=null && !Current.ByShortcut && Current.Source.Workflowy &&
                (stroke.Chord=="Shift+Enter" || stroke.Chord=="Ctrl+Semicolon" ||
                stroke.Chord=="Ctrl+Alt+M" || stroke.Chord=="Alt+W"))) Cancel();
            if (stroke.KeysDown.Length>0) send(stroke);
        }

        internal bool Up(int code)
        {
            if (Triggers.Contains(code) && parked.Count>0)
                foreach (var id in parked.Where(x=>!x.Value.View.Toggle && x.Value.Activator==code).Select(x=>x.Key).ToArray()) Forget(id);
            if (saved != null && !saved.Toggle && savedActivator == code) saved = null;
            if (!consumed.Remove(code)) return false;
            if (code==Sequence && sequenceUsed) Sequence=0;
            if (prefix == code) FlushPrefix();
            if (Current != null && Current.Trigger == code && !Current.Toggle)
            {
                Stroke original = !resolving && tap && Allowed(Current) ? Current.Tap : null;
                Cancel();
                if (original != null) send(original);
            }
            return true;
        }

        internal void PadLost()
        {
            foreach (var id in parked.Where(x=>x.Value.Activator>=Key.PadBase).Select(x=>x.Key).ToArray()) Forget(id);
            if (saved != null && savedActivator >= Key.PadBase) saved = null;
            if (activator >= Key.PadBase) Cancel();
            foreach (int code in Triggers)
                if (code >= Key.PadBase) consumed.Remove(code);
        }
    }
}
