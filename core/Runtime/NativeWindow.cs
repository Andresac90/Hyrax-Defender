using System;
using System.Runtime.InteropServices;

namespace HyraxDefender.Core
{
    /// <summary>
    /// The little bit of native window control the live engine switch needs: find this
    /// process's game window, read and set its frame, hide it, show it, and bring another
    /// process's window to the front. Windows goes through user32, macOS through AppKit via
    /// the Objective-C runtime. Other platforms, or Enabled = false (inside an editor),
    /// make every call a no-op. Call only from the engine's main thread.
    /// </summary>
    public static class NativeWindow
    {
        /// <summary>Off inside an editor, so a test never hides the editor itself.</summary>
        public static bool Enabled = true;

        public struct Frame
        {
            public double X, Y, Width, Height;
            public bool Valid => Width > 1 && Height > 1;
        }

        internal static readonly bool IsWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        static readonly bool IsMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        static IntPtr _window; // HWND on Windows, NSWindow* on macOS

        /// <summary>Receives failures and notable steps (the link writes them to a log file).</summary>
        public static Action<string> Log;

        static void Fail(string what, Exception e) => Log?.Invoke($"{what} failed: {e.GetType().Name}: {e.Message}");

        /// <summary>Value the other process needs to raise this window: the HWND on Windows, 0 elsewhere.</summary>
        public static long Handle => Enabled && IsWindows && Find() ? _window.ToInt64() : 0;

        /// <summary>True once this process's main window is known.</summary>
        public static bool Find()
        {
            if (!Enabled)
                return false;
            IntPtr before = _window;
            try
            {
                if (IsWindows)
                {
                    if (_window != IntPtr.Zero && Win.IsWindow(_window))
                        return true;
                    _window = Win.FindMainWindow();
                }
                else if (IsMac)
                {
                    if (_window == IntPtr.Zero)
                        _window = Mac.FindMainWindow();
                }
            }
            catch (Exception e)
            {
                Fail("Find", e);
                _window = IntPtr.Zero;
            }
            if (_window != before)
                Log?.Invoke($"window: {_window.ToInt64():x}");
            return _window != IntPtr.Zero;
        }

        public static Frame GetFrame()
        {
            if (!Find())
                return default;
            try
            {
                return IsWindows ? Win.GetFrame(_window) : Mac.GetFrame(_window);
            }
            catch (Exception e)
            {
                Fail("GetFrame", e);
                return default;
            }
        }

        public static void SetFrame(Frame frame)
        {
            if (!frame.Valid || !Find())
                return;
            try
            {
                if (IsWindows)
                    Win.SetFrame(_window, frame);
                else
                    Mac.SetFrame(_window, frame);
            }
            catch (Exception e) { Fail("SetFrame", e); }
        }

        public static void Hide()
        {
            if (!Find())
                return;
            try
            {
                if (IsWindows)
                    Win.ShowWindow(_window, Win.SW_HIDE);
                else
                    Mac.HideApp();
            }
            catch (Exception e) { Fail("Hide", e); }
        }

        /// <summary>Shows this window and asks for keyboard focus.</summary>
        public static void Show()
        {
            if (!Find())
                return;
            try
            {
                if (IsWindows)
                    Win.Raise(_window);
                else
                    Mac.ShowApp(_window);
            }
            catch (Exception e) { Fail("Show", e); }
        }

        /// <summary>
        /// Windows only: starts a program minimized and without taking focus, so a standby
        /// boots behind the game. Returns false elsewhere or on failure (caller falls back).
        /// </summary>
        public static bool LaunchInBackground(string exe, string arguments)
        {
            if (!Enabled || !IsWindows)
                return false;
            try
            {
                return Win.LaunchMinimizedNoActivate(exe, arguments);
            }
            catch (Exception e) { Fail("LaunchInBackground", e); return false; }
        }

        /// <summary>Windows only: takes keyboard focus back (after a standby started behind us).</summary>
        public static void Reclaim()
        {
            if (!IsWindows || !Find())
                return;
            try
            {
                Win.Raise(_window);
            }
            catch (Exception e) { Fail("Reclaim", e); }
        }

        /// <summary>Lets the given process take focus from us (call before it shows itself).</summary>
        public static void AllowForeground(int pid)
        {
            if (!Enabled)
                return;
            try
            {
                if (IsWindows)
                    Win.AllowSetForegroundWindow(pid);
                else if (IsMac)
                    Mac.YieldTo(pid);
            }
            catch (Exception e) { Fail("AllowForeground", e); }
        }

        /// <summary>Brings another process's window to the front (we must be the front app).</summary>
        public static void BringToFront(int pid, long handle)
        {
            if (!Enabled)
                return;
            try
            {
                if (IsWindows && handle != 0)
                    Win.Raise(new IntPtr(handle));
                else if (IsMac)
                    Mac.Activate(pid);
            }
            catch (Exception e) { Fail("BringToFront", e); }
        }

        static class Win
        {
            public const int SW_HIDE = 0, SW_SHOW = 5, SW_RESTORE = 9;
            const uint GW_OWNER = 4, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

            [StructLayout(LayoutKind.Sequential)]
            struct Rect { public int Left, Top, Right, Bottom; }

            [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
            static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
            [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
            [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
            [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
            [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
            [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
            [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr window);
            [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
            [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
            [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
            [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
            [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
            static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int size);

            /// <summary>Main window classes: Unity's player and Godot's DisplayServerWindows.</summary>
            static bool IsGameClass(IntPtr window)
            {
                var name = new System.Text.StringBuilder(64);
                GetClassName(window, name, name.Capacity);
                string cls = name.ToString();
                return cls == "UnityWndClass" || cls == "Engine";
            }

            /// <summary>Largest top-level, unowned window of this process (the game window).</summary>
            public static IntPtr FindMainWindow()
            {
                uint me = GetCurrentProcessId();
                IntPtr best = IntPtr.Zero;
                long bestArea = 0;
                for (IntPtr w = FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, null); w != IntPtr.Zero;
                     w = FindWindowEx(IntPtr.Zero, w, null, null))
                {
                    GetWindowThreadProcessId(w, out uint pid);
                    if (pid != me || GetWindow(w, GW_OWNER) != IntPtr.Zero || !GetWindowRect(w, out Rect r))
                        continue;
                    if (IsGameClass(w))
                        return w;
                    long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                    if (area > bestArea)
                    {
                        best = w;
                        bestArea = area;
                    }
                }
                return best;
            }

            public static Frame GetFrame(IntPtr window)
            {
                if (IsIconic(window) || !GetWindowRect(window, out Rect r))
                    return default;
                return new Frame { X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top };
            }

            [StructLayout(LayoutKind.Sequential)]
            struct Point { public int X, Y; }

            [StructLayout(LayoutKind.Sequential)]
            struct Placement
            {
                public int Length, Flags, ShowCmd;
                public Point MinPosition, MaxPosition;
                public Rect NormalPosition;
            }

            [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);
            [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);

            public static void SetFrame(IntPtr window, Frame f)
            {
                if (IsIconic(window))
                {
                    // Minimized (and hidden): set where it will restore to, without showing it.
                    var p = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
                    if (GetWindowPlacement(window, ref p))
                    {
                        p.NormalPosition = new Rect { Left = (int)f.X, Top = (int)f.Y, Right = (int)(f.X + f.Width), Bottom = (int)(f.Y + f.Height) };
                        p.ShowCmd = SW_HIDE;
                        SetWindowPlacement(window, ref p);
                    }
                    return;
                }
                SetWindowPos(window, IntPtr.Zero, (int)f.X, (int)f.Y, (int)f.Width, (int)f.Height, SWP_NOZORDER | SWP_NOACTIVATE);
            }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            struct StartupInfo
            {
                public int Cb;
                public string Reserved, Desktop, Title;
                public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
                public short ShowWindow, Reserved2Size;
                public IntPtr Reserved2, StdInput, StdOutput, StdError;
            }

            [StructLayout(LayoutKind.Sequential)]
            struct ProcessInformation { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            static extern bool CreateProcessW(string application, System.Text.StringBuilder commandLine, IntPtr processAttributes,
                IntPtr threadAttributes, bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory,
                ref StartupInfo startupInfo, out ProcessInformation processInformation);
            [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

            public static bool LaunchMinimizedNoActivate(string exe, string arguments)
            {
                const int STARTF_USESHOWWINDOW = 1, SW_SHOWMINNOACTIVE = 7;
                var startup = new StartupInfo
                {
                    Cb = Marshal.SizeOf(typeof(StartupInfo)),
                    Flags = STARTF_USESHOWWINDOW,
                    ShowWindow = SW_SHOWMINNOACTIVE,
                };
                var commandLine = new System.Text.StringBuilder($"\"{exe}\" {arguments}");
                if (!CreateProcessW(null, commandLine, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero,
                        System.IO.Path.GetDirectoryName(exe), ref startup, out ProcessInformation info))
                    return false;
                CloseHandle(info.Process);
                CloseHandle(info.Thread);
                return true;
            }

            public static void Raise(IntPtr window)
            {
                ShowWindow(window, IsIconic(window) ? SW_RESTORE : SW_SHOW);
                BringWindowToTop(window);
                SetForegroundWindow(window);
            }
        }

        static class Mac
        {
            const string ObjC = "/usr/lib/libobjc.A.dylib";

            [StructLayout(LayoutKind.Sequential)]
            struct CGRect { public double X, Y, W, H; }

            [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
            [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr receiver, IntPtr selector);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr arg);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr SendLong(IntPtr receiver, IntPtr selector, long arg);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr SendInt(IntPtr receiver, IntPtr selector, int arg);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")]
            [return: MarshalAs(UnmanagedType.I1)]
            static extern bool SendBool(IntPtr receiver, IntPtr selector, IntPtr arg);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")]
            static extern void SendFlag(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool arg);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")]
            static extern void SendRect(IntPtr receiver, IntPtr selector, CGRect rect, [MarshalAs(UnmanagedType.I1)] bool display);
            [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern CGRect SendGetRect(IntPtr receiver, IntPtr selector);
            [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")] static extern void SendGetRectStret(out CGRect result, IntPtr receiver, IntPtr selector);

            static IntPtr Sel(string name) => sel_registerName(name);
            static IntPtr App => Send(objc_getClass("NSApplication"), Sel("sharedApplication"));
            static bool Responds(IntPtr receiver, string selector) => SendBool(receiver, Sel("respondsToSelector:"), Sel(selector));

            static CGRect FrameOf(IntPtr window)
            {
                if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
                {
                    SendGetRectStret(out CGRect r, window, Sel("frame"));
                    return r;
                }
                return SendGetRect(window, Sel("frame"));
            }

            public static IntPtr FindMainWindow()
            {
                IntPtr app = App;
                IntPtr main = Send(app, Sel("mainWindow"));
                if (main != IntPtr.Zero)
                    return main;
                IntPtr windows = Send(app, Sel("windows"));
                long count = Send(windows, Sel("count")).ToInt64();
                IntPtr best = IntPtr.Zero;
                double bestArea = 0;
                for (long i = 0; i < count; i++)
                {
                    IntPtr w = SendLong(windows, Sel("objectAtIndex:"), i);
                    CGRect r = FrameOf(w);
                    if (r.W * r.H > bestArea)
                    {
                        best = w;
                        bestArea = r.W * r.H;
                    }
                }
                return best;
            }

            public static Frame GetFrame(IntPtr window)
            {
                CGRect r = FrameOf(window);
                return new Frame { X = r.X, Y = r.Y, Width = r.W, Height = r.H };
            }

            public static void SetFrame(IntPtr window, Frame f) =>
                SendRect(window, Sel("setFrame:display:"), new CGRect { X = f.X, Y = f.Y, W = f.Width, H = f.Height }, true);

            public static void HideApp() => Send(App, Sel("hide:"), IntPtr.Zero);

            public static void ShowApp(IntPtr window)
            {
                IntPtr app = App;
                Send(app, Sel("unhide:"), IntPtr.Zero);
                Send(window, Sel("makeKeyAndOrderFront:"), IntPtr.Zero);
                if (Responds(app, "activate"))
                    Send(app, Sel("activate"));
                else
                    SendFlag(app, Sel("activateIgnoringOtherApps:"), true);
            }

            static IntPtr Running(int pid) =>
                SendInt(objc_getClass("NSRunningApplication"), Sel("runningApplicationWithProcessIdentifier:"), pid);

            public static void YieldTo(int pid)
            {
                IntPtr app = App, other = Running(pid);
                if (other != IntPtr.Zero && Responds(app, "yieldActivationToApplication:"))
                    Send(app, Sel("yieldActivationToApplication:"), other);
            }

            public static void Activate(int pid)
            {
                IntPtr other = Running(pid);
                if (other != IntPtr.Zero)
                    SendLong(other, Sel("activateWithOptions:"), 3); // all windows | ignoring other apps
            }
        }
    }
}
