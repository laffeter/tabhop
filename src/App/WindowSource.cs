using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Everytab.Core;

namespace Everytab
{
    /// <summary>Lists the windows the taskbar would show, most recently used first.</summary>
    internal static class WindowSource
    {
        private static readonly Dictionary<string, string> AppNames = new Dictionary<string, string>();
        private static readonly uint OwnProcess = (uint)Process.GetCurrentProcess().Id;

        public static List<WindowInfo> List()
        {
            var result = new List<WindowInfo>();
            Native.EnumWindows((h, _) =>
            {
                if (OnTaskbar(h))
                {
                    var title = Native.Title(h);
                    Native.GetWindowThreadProcessId(h, out uint pid);
                    if (title.Length > 0 && pid != OwnProcess)
                    {
                        var path = Native.ProcessPath(pid);
                        var process = path.Length > 0 ? Path.GetFileNameWithoutExtension(path) : "";
                        var window = new WindowInfo
                        {
                            Handle = h.ToInt64(),
                            Title = title,
                            ClassName = Native.ClassName(h),
                            ProcessName = process,
                            // Store apps all share one host process, whose name means nothing to people.
                            AppName = process == "ApplicationFrameHost" ? title : AppName(path, process),
                            ExePath = path,
                        };
                        if (window.IsChromeBrowser)
                        {
                            window.TaskbarId = Native.TaskbarId(h);
                            ChromeProfiles.Describe(window);
                        }
                        result.Add(window);
                    }
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        /// <summary>A quick check for a normal Chrome window. Many other apps share its window class.</summary>
        public static bool IsChromeBrowser(IntPtr h) =>
            Native.ClassName(h) == "Chrome_WidgetWin_1" && Native.Title(h).EndsWith(WindowInfo.ChromeSuffix, StringComparison.Ordinal);

        private static bool OnTaskbar(IntPtr h)
        {
            if (!Native.IsWindowVisible(h)) return false;
            int style = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            if ((style & Native.WS_EX_APPWINDOW) == 0)
            {
                if ((style & Native.WS_EX_TOOLWINDOW) != 0) return false;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return false;
            }
            // Cloaked: suspended store apps, and windows on other virtual desktops.
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return false;
            return Native.ClassName(h) != "Progman";
        }

        private static string AppName(string path, string process)
        {
            if (path.Length == 0) return "";
            if (AppNames.TryGetValue(path, out var known)) return known;
            string name = "";
            try { name = FileVersionInfo.GetVersionInfo(path).FileDescription ?? ""; } catch (IOException) { }
            if (name.Trim().Length == 0) name = process;
            return AppNames[path] = name.Trim();
        }
    }
}
