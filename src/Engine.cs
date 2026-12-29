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
        internal readonly string Chord;
        internal Stroke(string chord)
        {
            Chord = chord;
            KeysDown = chord.Split('+').Select(x => Key.Codes[x]).ToArray();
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
        internal readonly Stroke Tap;
        internal readonly Dictionary<int, Stroke> Map = new Dictionary<int, Stroke>();
        internal Layout(Layer layer, int position = 0, bool automatic = false)
        {
            Source = layer;
            Position = position;
            Name = layer.Name;
            Automatic = automatic;
            Trigger = automatic || position > 0 ? 0 : Key.Codes[layer.Trigger];
            Toggle = automatic || position > 0 || layer.Toggle;
            if (!Toggle && Trigger < Key.Mouse1) Tap = new Stroke(layer.Trigger);
            foreach (var b in layer.Maps) Map.Add(Key.Codes[b.Key], new Stroke(b.To));
        }
    }

    internal sealed class Engine
    {
        internal readonly HashSet<int> Triggers = new HashSet<int>();
        readonly Dictionary<int, Layout> direct = new Dictionary<int, Layout>();
        readonly List<Layout> cycle = new List<Layout>();
        readonly int forward = -1, back = -1, cycleTimeout;
        readonly bool includeBase;
        int activator;
        internal volatile Layout Current;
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
            if (Triggers.Count == 0 && automatic.Count == 0) throw new InvalidOperationException("请给有映射的层设置自动匹配、直达键或循环。");
        }

        internal void Cancel()
        {
            Current = null;
            activator = 0;
            tap = false;
            // Suppress repeats until their matching up event, even if the layer is gone.
            foreach (int code in consumed.Keys.ToArray()) consumed[code] = null;
        }

        internal void Reset()
        {
            match = saved = null;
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
            if (resolving || Current == null || Current.Automatic) return;
            int timeout = Current.Position == 0 ? Timeout : cycleTimeout;
            if (timeout > 0 && unchecked((uint)(now - lastUse)) >= timeout) Cancel();
        }

        internal bool Interested(int code)
        {
            return automatic.Count != 0 || Current != null || Triggers.Contains(code) || consumed.ContainsKey(code);
        }

        bool Allowed(Layout l)
        {
            return foreground == null || l.Source.Mode == MatchMode.Global || l.Source.MatchScore(focus) > 0;
        }

        internal void RefreshContext(int now)
        {
            if (foreground == null) return; // offline tryout
            var snapshot = foreground();
            resolving = snapshot == WindowContext.Resolving;
            if (resolving) return;
            if (snapshot == focus) return;
            focus = snapshot;
            Layout next = null;
            int best = 0;
            foreach (var candidate in automatic)
            {
                int score = candidate.Source.MatchScore(focus);
                if (score <= best) continue;
                best = score;
                next = candidate;
            }
            if (match == next)
            {
                if (Current != null && !Allowed(Current)) Cancel();
                return;
            }
            if (match == null)
            {
                saved = Current;
                savedActivator = activator;
                savedElapsed = unchecked(now - lastUse);
            }
            Cancel();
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
            Cancel();
            consumed[code] = null;
            if (next == null) return;
            activator = code;
            lastUse = now;
            tap = next.Tap != null;
            Current = next;
        }

        internal bool Down(int code, bool modified, bool alreadyDown, int now)
        {
            RefreshContext(now);
            Stroke stroke;
            if (consumed.TryGetValue(code, out stroke))
            {
                if (!resolving && stroke != null && stroke.Repeat && Current != null && !modified)
                {
                    lastUse = now;
                    send(stroke);
                }
                return true;
            }
            if (Current != null)
            {
                tap = false;
                if (code == (int)Keys.Escape)
                {
                    Cancel();
                    consumed[code] = null;
                    return true;
                }
            }
            if (resolving) return false;
            // Preserve native Ctrl/Shift/Alt/Win shortcuts and keys held before entry.
            if (modified || alreadyDown || Key.IsModifier(code)) return false;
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
            if (Current == null || !Current.Map.TryGetValue(code, out stroke)) return false;
            lastUse = now;
            consumed[code] = stroke;
            // These Workflowy actions place the caret in a text field. Allow immediate typing
            // even if the user hasn't released the side button yet.
            if (Current.Source.Workflowy && (stroke.Chord == "Shift+Enter" || stroke.Chord == "Ctrl+Semicolon" ||
                stroke.Chord == "Ctrl+Alt+M" || stroke.Chord == "Alt+W")) Cancel();
            send(stroke);
            return true;
        }

        internal bool Up(int code)
        {
            if (saved != null && !saved.Toggle && savedActivator == code) saved = null;
            if (!consumed.Remove(code)) return false;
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
            if (saved != null && savedActivator >= Key.PadBase) saved = null;
            if (activator >= Key.PadBase) Cancel();
            foreach (int code in Triggers)
                if (code >= Key.PadBase) consumed.Remove(code);
        }
    }
}
