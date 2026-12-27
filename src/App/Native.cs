using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Everytab
{
    internal static class Native
    {
        public const int WM_HOTKEY = 0x0312, WM_CLOSE = 0x0010;
        public const int SW_RESTORE = 9;
        public const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
        public const uint GW_OWNER = 4;
        public const int DWMWA_CLOAKED = 14, DWMWA_DARK_MODE = 20, DWMWA_CORNERS = 33;
        public const uint SWP_NOSIZE = 1, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;

        public delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        public delegate void WinEventProc(IntPtr hook, uint type, IntPtr hwnd, int objectId, int childId, uint thread, uint time);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr param);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("shell32.dll")]
        private static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore? store);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT value);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);

        [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct PROPERTYKEY { public Guid Format; public uint Id; }
        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT { public ushort Type, R1, R2, R3; public IntPtr Value, Extra; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        }

        /// <summary>The ID that decides which taskbar button a window belongs to, or "" if it has none of its own.</summary>
        public static string TaskbarId(IntPtr h)
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out var store) != 0 || store == null) return "";
            var key = new PROPERTYKEY { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 }; // AppUserModel.ID
            try
            {
                if (store.GetValue(ref key, out var value) != 0) return "";
                var id = value.Type == 31 /* text */ ? Marshal.PtrToStringUni(value.Value) : null;
                PropVariantClear(ref value);
                return id ?? "";
            }
            finally { Marshal.ReleaseComObject(store); }
        }

        public static string Title(IntPtr h)
        {
            var s = new StringBuilder(1024);
            GetWindowText(h, s, s.Capacity);
            return s.ToString();
        }

        public static string ClassName(IntPtr h)
        {
            var s = new StringBuilder(256);
            GetClassName(h, s, s.Capacity);
            return s.ToString();
        }

        public static string ProcessPath(uint pid)
        {
            var process = OpenProcess(0x1000 /* query limited information */, false, pid);
            if (process == IntPtr.Zero) return "";
            try
            {
                var s = new StringBuilder(1024);
                int size = s.Capacity;
                return QueryFullProcessImageName(process, 0, s, ref size) ? s.ToString() : "";
            }
            finally { CloseHandle(process); }
        }

        /// <summary>Works only while this app is allowed to change focus, e.g. just after its hotkey.</summary>
        public static bool BringForward(IntPtr h)
        {
            if (!IsWindow(h)) return false;
            if (IsIconic(h)) ShowWindowAsync(h, SW_RESTORE);
            return SetForegroundWindow(h);
        }
    }
}
