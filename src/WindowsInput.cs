using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.IO;
using System.Windows.Forms;

namespace HHKB
{
    internal static class Native
    {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr handle, uint flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        internal static string ProcessFile(IntPtr window)
        {
            uint pid;
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window,out pid) == 0 || pid == GetCurrentProcessId()) return "";
            var buffer = new StringBuilder(1024);
            IntPtr handle = OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle != IntPtr.Zero)
            {
                try
                {
                    int length = buffer.Capacity;
                    if (QueryFullProcessImageName(handle,0,buffer,ref length))
                        return Path.GetFileName(buffer.ToString());
                }
                finally { CloseHandle(handle); }
            }
            return "";
        }
        internal static string Caption(IntPtr window)
        {
            var buffer = new StringBuilder(2048);
            return GetWindowText(window,buffer,buffer.Capacity) > 0 ? buffer.ToString() : "";
        }
        internal delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetWindowsHookEx(int type, Hook callback, IntPtr module, uint thread);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] internal static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)]
        internal struct KEYBDINPUT
        {
            internal ushort vk, scan;
            internal uint flags, time;
            internal UIntPtr extra;
        }
        // The INPUT union must be as large as MOUSEINPUT on both x86 and x64.
        [StructLayout(LayoutKind.Sequential)]
        internal struct MOUSEINPUT
        {
            internal int x, y;
            internal uint data, flags, time;
            internal UIntPtr extra;
        }
        [StructLayout(LayoutKind.Explicit)]
        internal struct UNION
        {
            [FieldOffset(0)] internal KEYBDINPUT kb;
            [FieldOffset(0)] internal MOUSEINPUT mouse;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct INPUT
        {
            internal uint type;
            internal UNION value;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct PadState
        {
            internal uint packet;
            internal ushort buttons;
            internal byte lt, rt;
            internal short lx, ly, rx, ry;
        }
        [DllImport("xinput1_4.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint XInputGetState(uint index, out PadState state);

        internal static INPUT[] BuildInput(Stroke stroke)
        {
            int count = stroke.KeysDown.Length;
            INPUT[] events = new INPUT[count * 2];
            for (int i = 0; i < count; i++)
            {
                int vk = stroke.KeysDown[i];
                uint scan = MapVirtualKey((uint)vk, 4); // MAPVK_VK_TO_VSC_EX
                bool extended = (scan & 0xff00) == 0xe000 || (vk >= 0x21 && vk <= 0x28)
                    || vk == 0x2d || vk == 0x2e || vk == 0x5b || vk == 0x5d;
                events[i].type = 1; // INPUT_KEYBOARD
                events[i].value.kb.vk = (ushort)vk;
                events[i].value.kb.scan = (ushort)(scan & 0xff);
                events[i].value.kb.flags = extended ? 1u : 0u;
                int up = events.Length - 1 - i;
                events[up] = events[i];
                events[up].value.kb.flags |= 2; // KEYEVENTF_KEYUP
            }
            return events;
        }

        internal static void Send(Stroke stroke)
        {
            INPUT[] events = BuildInput(stroke);
            int size = Marshal.SizeOf(typeof(INPUT));
            int sent = (int)SendInput((uint)events.Length, events, size);
            if (sent == events.Length) return;
            if (sent > 0)
            {
                int held = Math.Min(sent, events.Length - sent);
                var release = events.Skip(events.Length - held).ToArray();
                SendInput((uint)held, release, size);
            }
            throw new InvalidOperationException("Windows 未接收全部模拟按键。请检查应用权限或公司策略。");
        }
    }

    // A dedicated message pump keeps file I/O, drawing and dialogs out of the hook.
    internal sealed class WindowsInput : IDisposable
    {
        readonly Engine engine;
        readonly ForegroundMonitor monitor;
        readonly Thread worker;
        readonly ManualResetEventSlim ready = new ManualResetEventSlim();
        readonly Native.Hook keyboard, mouse;
        readonly int[] padTriggers;
        volatile bool stop;
        internal volatile string Error;
        internal Layout Active { get { return engine.Current; } }
        internal Layout ChromeState { get { return engine.ChromeState; } }
        internal int StoredTabs { get { return engine.StoredTabs; } }
        internal bool TabUnavailable { get { return engine.TabUnavailable; } }
        internal int Sequence { get { return engine.Sequence; } }
        int previousButtons;
        bool padOnline;
        uint disconnectedAt;
        bool checkedPad;

        internal WindowsInput(Profile profile)
        {
            if (ForegroundMonitor.Needed(profile))
                monitor = new ForegroundMonitor(profile);
            engine = new Engine(profile, Native.Send, monitor == null ? null : new Func<WindowContext>(monitor.Read));
            keyboard = KeyboardHook;
            mouse = MouseHook;
            padTriggers = engine.Triggers.Where(x => x >= Key.PadBase).ToArray();
            worker = new Thread(Run) { IsBackground = true, Name = "HHKB Layers" };
            worker.SetApartmentState(ApartmentState.STA);
        }

        internal void Start()
        {
            worker.Start();
            ready.Wait();
            if (Error != null) throw new InvalidOperationException(Error);
        }

        public void Dispose()
        {
            stop = true;
            if (monitor != null) monitor.Dispose();
            if (worker.IsAlive) worker.Join(1500);
            if (!worker.IsAlive) ready.Dispose();
        }

        static IntPtr Install(int type, Native.Hook fn)
        {
            IntPtr hook = Native.SetWindowsHookEx(type, fn, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            return hook;
        }

        void Run()
        {
            IntPtr kb = IntPtr.Zero, ms = IntPtr.Zero;
            try
            {
                using (var timer = new System.Windows.Forms.Timer { Interval = padTriggers.Length == 0 ? 100 : 16 })
                {
                    if (monitor != null) monitor.Start();
                    engine.RefreshContext(Environment.TickCount);
                    if (padTriggers.Length != 0) PollPad();
                    kb = Install(13, keyboard); // WH_KEYBOARD_LL
                    if (engine.Triggers.Contains(Key.Mouse1) || engine.Triggers.Contains(Key.Mouse2))
                        ms = Install(14, mouse); // WH_MOUSE_LL
                    timer.Tick += delegate {
                        if (stop) { Application.ExitThread(); return; }
                        try
                        {
                            engine.Expire(Environment.TickCount);
                            if (padTriggers.Length != 0) PollPad();
                        }
                        catch (Exception e) { Fail(e); }
                    };
                    timer.Start();
                    ready.Set();
                    Application.Run();
                }
            }
            catch (Exception e) { Fail(e); }
            finally
            {
                if (ms != IntPtr.Zero) Native.UnhookWindowsHookEx(ms);
                if (kb != IntPtr.Zero) Native.UnhookWindowsHookEx(kb);
                if (monitor != null) monitor.Dispose();
                engine.Reset();
                ready.Set();
            }
        }

        void Fail(Exception e)
        {
            Error = e.Message;
            stop = true;
        }

        static Keys HeldModifiers()
        {
            if (Native.GetAsyncKeyState(0x5B) < 0 || Native.GetAsyncKeyState(0x5C) < 0)
                return Keys.Modifiers; // Windows shortcuts are never layer switches.
            Keys mask = Keys.None;
            if (Native.GetAsyncKeyState(0x10) < 0) mask |= Keys.Shift;
            if (Native.GetAsyncKeyState(0x11) < 0) mask |= Keys.Control;
            if (Native.GetAsyncKeyState(0x12) < 0) mask |= Keys.Alt;
            return mask;
        }

        IntPtr KeyboardHook(int code, IntPtr message, IntPtr data)
        {
            if (code == 0 && !stop)
            {
                try
                {
                    int flags = Marshal.ReadInt32(data, 8);
                    if ((flags & 0x10) == 0) // LLKHF_INJECTED
                    {
                        int vk = Marshal.ReadInt32(data);
                        bool up = (flags & 0x80) != 0;
                        if (up && engine.RefreshBeforeRelease(vk))
                            engine.RefreshContext(Environment.TickCount);
                        if (up ? engine.Up(vk) : engine.Interested(vk) &&
                            engine.Down(vk, HeldModifiers(), Native.GetAsyncKeyState(vk) < 0, Environment.TickCount))
                            return new IntPtr(1);
                        if (!up && monitor!=null) monitor.TabSwitchKey(vk);
                    }
                }
                catch (Exception e) { Fail(e); }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        IntPtr MouseHook(int code, IntPtr message, IntPtr data)
        {
            int msg = (int)message;
            if (code == 0 && !stop && (msg == 0x20b || msg == 0x20c))
            {
                try
                {
                    if ((Marshal.ReadInt32(data, 12) & 1) == 0)
                    {
                        int button = Marshal.ReadInt32(data, 8) >> 16;
                        int key = button == 1 ? Key.Mouse1 : Key.Mouse2;
                        if (msg == 0x20c ? engine.Up(key) : engine.Down(key, HeldModifiers(), false, Environment.TickCount))
                            return new IntPtr(1);
                    }
                }
                catch (Exception e) { Fail(e); }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        void PollPad()
        {
            uint now = unchecked((uint)Environment.TickCount);
            if (!padOnline && checkedPad && unchecked(now - disconnectedAt) < 1500) return;
            Native.PadState state;
            checkedPad = true;
            if (Native.XInputGetState(0, out state) != 0)
            {
                if (padOnline) engine.PadLost();
                disconnectedAt = now;
                padOnline = false;
                return;
            }
            if (padOnline)
            {
                foreach (int code in padTriggers)
                {
                    int mask = code - Key.PadBase;
                    if (((state.buttons ^ previousButtons) & mask) == 0) continue;
                    if ((state.buttons & mask) == 0) engine.Up(code);
                    else engine.Down(code, HeldModifiers(), false, Environment.TickCount);
                }
            }
            previousButtons = state.buttons;
            padOnline = true;
        }
    }
}
