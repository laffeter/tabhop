using System;
using System.IO;
using System.Threading;
using Microsoft.Win32;

namespace Tabhop
{
    /// <summary>
    /// Takes over from test versions called "Everytab". That name was never published, so this
    /// can go once those are updated.
    /// </summary>
    internal static class FormerName
    {
        private const string Name = "Everytab";

        /// <summary>Two copies would fight over the shortcut and the settings.</summary>
        public static bool IsRunning
        {
            get
            {
                if (!EventWaitHandle.TryOpenExisting(@"Local\" + Name + "-Show", out var handle)) return false;
                handle.Dispose();
                return true;
            }
        }

        /// <summary>Must come before anything creates the new folder, including the log.</summary>
        public static void TakeOver()
        {
            var old = Path.Combine(Path.GetDirectoryName(Settings.Folder)!, Name);
            try
            {
                if (Directory.Exists(old) && !Directory.Exists(Settings.Folder)) Directory.Move(old, Settings.Folder);
                using (var key = Registry.CurrentUser.OpenSubKey(Program.RunKey, true))
                {
                    if (key?.GetValue(Name) == null) return;
                    Program.StartWithWindows(System.Reflection.Assembly.GetExecutingAssembly().Location);
                    key.DeleteValue(Name, false);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Taking over from the old name: " + e.GetType().Name); }
        }
    }
}
