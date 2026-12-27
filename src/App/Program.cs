using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Everytab.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Everytab
{
    internal static class Program
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Any(a => a.StartsWith("chrome-extension://", StringComparison.Ordinal)))
            {
                Bridge.Run();
                return;
            }

            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Everytab-Show", out bool first))
            {
                if (!first)
                {
                    show.Set(); // already running: just open its pop-up
                    return;
                }
                RunApp(show);
            }
        }

        private static void RunApp(EventWaitHandle show)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Write("Unexpected: " + e.Exception.GetType().Name + " " + e.Exception.StackTrace);
                e.Handled = true;
            };

            var settings = Settings.Load();
            var chrome = new ChromeHub();
            if (settings.UseExtension)
            {
                chrome.Start();
                ChromeSetup.RefreshIfRegistered();
            }
            var reader = new ChromeTabReader();
            var popup = new Popup(chrome, reader, new ExplorerSource());
            var showRequests = ThreadPool.RegisterWaitForSingleObject(show,
                (s, t) => app.Dispatcher.BeginInvoke(new Action(popup.ShowNow)), null, -1, false);

            using (new ChromeWatcher(reader))
            using (var tray = new Forms.NotifyIcon { Icon = DrawIcon(), Text = "Everytab", Visible = true })
            {
                tray.ContextMenuStrip = BuildMenu(app, popup, settings);
                tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) popup.ShowNow(); };

                var handle = new WindowInteropHelper(popup).EnsureHandle();
                HwndSource.FromHwnd(handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == Native.WM_HOTKEY) { popup.Toggle(); handled = true; }
                    return IntPtr.Zero;
                });
                var hotkey = Hotkey.Parse(settings.Hotkey);
                bool registered = hotkey != null &&
                    Native.RegisterHotKey(handle, 1, hotkey.Modifiers | Native.MOD_NOREPEAT, hotkey.Key);
                tray.ShowBalloonTip(5000, "Everytab",
                    registered ? "Running. Press " + settings.Hotkey + " to search your tabs."
                    : "The shortcut " + settings.Hotkey + " is invalid or used by another app. Change it in Settings from this icon.",
                    registered ? Forms.ToolTipIcon.Info : Forms.ToolTipIcon.Warning);

                popup.LearnTabs();
                app.Run();
                showRequests.Unregister(null); // also keeps it alive until here
                Native.UnregisterHotKey(handle, 1);
                tray.Visible = false;
            }
        }

        private static Forms.ContextMenuStrip BuildMenu(Application app, Popup popup, Settings settings)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Search tabs", null, (s, e) => popup.ShowNow());
            if (settings.UseExtension) menu.Items.Add("Set up Chrome...", null, (s, e) => ChromeSetup.RunWizard());
            var startup = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartsWithWindows };
            startup.CheckedChanged += (s, e) => StartsWithWindows = startup.Checked;
            menu.Items.Add(startup);
            menu.Items.Add("Settings (restart to apply)", null, (s, e) => Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => app.Shutdown());
            return menu;
        }

        private static bool StartsWithWindows
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue("Everytab") != null; }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue("Everytab", "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                    else key.DeleteValue("Everytab", false);
                }
            }
        }

        private static Icon DrawIcon()
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.FillRectangle(new SolidBrush(Color.FromArgb(0x2F, 0x6F, 0xDE)), 2, 9, 28, 20);
                g.FillRectangle(new SolidBrush(Color.FromArgb(0x7F, 0xAE, 0xF5)), 2, 3, 12, 6);
                g.FillRectangle(Brushes.White, 7, 15, 18, 3);
                g.FillRectangle(Brushes.White, 7, 21, 12, 3);
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }
    }
}
