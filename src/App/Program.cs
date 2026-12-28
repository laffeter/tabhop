using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Tabhop.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Tabhop
{
    internal static class Program
    {
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [STAThread]
        private static void Main(string[] args)
        {
            if (Array.IndexOf(args, Installer.UninstallArgument) >= 0)
            {
                Installer.Uninstall();
                return;
            }
            if (FormerName.IsRunning)
            {
                MessageBox.Show("Everytab, the old version of Tabhop, is still running. Exit it from its tray icon, then start Tabhop again.", "Tabhop");
                return;
            }
            FormerName.TakeOver();
            if (!Installer.ShouldRun()) return;

            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, RunningCopy.ShowSignal, out bool first))
            {
                if (!first)
                {
                    show.Set(); // already running: just open its pop-up
                    return;
                }
                using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset, RunningCopy.ExitSignal))
                    RunApp(show, exit);
            }
        }

        private static void RunApp(EventWaitHandle show, EventWaitHandle exit)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Write("Unexpected: " + e.Exception.GetType().Name + " " + e.Exception.StackTrace);
                e.Handled = true;
            };

            var settings = Settings.Load();
            ChromeProfiles.Refresh();
            var sites = new SiteStore(settings.RememberSites);
            var reader = new ChromeTabReader(sites);
            var popup = new Popup(reader, new ExplorerSource());
            var showRequests = ThreadPool.RegisterWaitForSingleObject(show,
                (s, t) => app.Dispatcher.BeginInvoke(new Action(popup.ShowNow)), null, -1, false);
            // An update or uninstall needs this copy out of the way.
            var exitRequests = ThreadPool.RegisterWaitForSingleObject(exit,
                (s, t) => app.Dispatcher.BeginInvoke(new Action(app.Shutdown)), null, -1, true);

            using (new ChromeWatcher(reader))
            using (var tray = new Forms.NotifyIcon { Icon = TrayIcon(), Text = "Tabhop", Visible = true })
            {
                tray.ContextMenuStrip = BuildMenu(app, popup, settings, sites);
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
                tray.ShowBalloonTip(5000, "Tabhop",
                    registered ? "Running. Press " + settings.Hotkey + " to search your tabs."
                    : "The shortcut " + settings.Hotkey + " is invalid or used by another app. Change it in Settings from this icon.",
                    registered ? Forms.ToolTipIcon.Info : Forms.ToolTipIcon.Warning);

                popup.Prepare();
                app.Run();
                sites.Save();
                showRequests.Unregister(null); // also keeps them alive until here
                exitRequests.Unregister(null);
                Native.UnregisterHotKey(handle, 1);
                tray.Visible = false;
            }
        }

        private static Forms.ContextMenuStrip BuildMenu(Application app, Popup popup, Settings settings, SiteStore sites)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Search tabs", null, (s, e) => popup.ShowNow());
            var remember = new Forms.ToolStripMenuItem("Remember sites of visited tabs") { CheckOnClick = true, Checked = settings.RememberSites };
            remember.CheckedChanged += (s, e) =>
            {
                settings.RememberSites = sites.Enabled = remember.Checked;
                settings.Save();
                popup.LearnTabs();
            };
            menu.Items.Add(remember);
            var startup = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartsWithWindows };
            startup.CheckedChanged += (s, e) => StartWithWindows(startup.Checked ? Assembly.GetExecutingAssembly().Location : null);
            menu.Items.Add(startup);
            menu.Items.Add("Settings (restart to apply)", null, (s, e) => Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(new Forms.ToolStripMenuItem("Tabhop " + Installer.Version) { Enabled = false });
            menu.Items.Add("Exit", null, (s, e) => app.Shutdown());
            return menu;
        }

        public static bool StartsWithWindows
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue("Tabhop") != null; }
        }

        /// <param name="exe">The copy to start, or null to stop starting with Windows.</param>
        public static void StartWithWindows(string? exe)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (exe != null) key.SetValue("Tabhop", "\"" + exe + "\"");
                else key.DeleteValue("Tabhop", false);
            }
        }

        /// <summary>The logo at the size the tray wants, which depends on screen scaling.</summary>
        private static Icon TrayIcon()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("tabhop.ico")!)
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
        }
    }
}
