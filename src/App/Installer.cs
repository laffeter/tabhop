using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Tabhop.Core;

namespace Tabhop
{
    /// <summary>
    /// Installs, updates and removes Tabhop for the current user, so it never needs administrator
    /// rights. Nothing happens without a yes.
    /// </summary>
    internal static class Installer
    {
        public const string UninstallArgument = "--uninstall";
        private const string AppsKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Tabhop";

        private static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tabhop");
        private static readonly string InstalledExe = Path.Combine(Folder, "Tabhop.exe");
        private static readonly string Shortcut = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Tabhop.lnk");
        private static readonly string ThisExe = Assembly.GetExecutingAssembly().Location;

        public static string Version => VersionOf(ThisExe);

        /// <summary>True when this copy should carry on and run, false when its work is done.</summary>
        public static bool ShouldRun()
        {
            bool isInstalled = string.Equals(Path.GetFullPath(ThisExe), InstalledExe, StringComparison.OrdinalIgnoreCase);
            try
            {
                var started = File.ReadAllBytes(ThisExe);
                var installed = !isInstalled && File.Exists(InstalledExe) ? File.ReadAllBytes(InstalledExe) : null;
                var settings = Settings.Load();
                switch (Setup.Decide(isInstalled, installed, started, settings.AskToInstall))
                {
                    case StartAs.OfferInstall:
                        var answer = MessageBox.Show("Install Tabhop for your Windows account?\n\n"
                            + "Yes: copies it to your Programs folder and adds it to the Start menu.\n"
                            + "No: runs it from here and doesn't ask again.",
                            "Tabhop " + Version, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                        if (answer == MessageBoxResult.Yes) Install(started);
                        if (answer != MessageBoxResult.No) return false;
                        settings.AskToInstall = false;
                        settings.Save();
                        return true;
                    case StartAs.OfferUpdate:
                        if (MessageBox.Show("Replace the installed Tabhop?\n\nInstalled: " + VersionOf(InstalledExe) + "\nThis one: " + Version
                            + "\n\nYour settings are kept.", "Tabhop", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                            Install(started);
                        else Start();
                        return false;
                    case StartAs.StartInstalled:
                        Start();
                        return false;
                    default:
                        if (isInstalled && !IsRegistered) Register(started.Length); // copied here by hand
                        return true;
                }
            }
            catch (Exception e) when (IsExpected(e))
            {
                Log.Write("Installing: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8"));
                if (isInstalled) return true;
                MessageBox.Show("Tabhop could not be installed:\n\n" + e.Message, "Tabhop", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        private static void Install(byte[] exe)
        {
            if (!StopRunningCopy()) return;
            Directory.CreateDirectory(Folder);
            var fresh = InstalledExe + ".new"; // so a failure halfway leaves the old one working
            File.WriteAllBytes(fresh, exe);
            Retry(() => { File.Delete(InstalledExe); File.Move(fresh, InstalledExe); });
            Register(exe.Length);
            if (Program.StartsWithWindows) Program.StartWithWindows(InstalledExe); // it may point to another copy
            Start();
        }

        private static void Start() => Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = false, WorkingDirectory = Folder });

        private static bool IsRegistered
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(AppsKey)) return key != null; }
        }

        /// <summary>Adds the Start menu entry and the one under "Installed apps" in Windows Settings.</summary>
        private static void Register(int size)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            dynamic link = shell.CreateShortcut(Shortcut);
            link.TargetPath = InstalledExe;
            link.WorkingDirectory = Folder;
            link.Description = "Find and jump to any open tab or window";
            link.Save();

            using (var key = Registry.CurrentUser.CreateSubKey(AppsKey))
            {
                key.SetValue("DisplayName", "Tabhop");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "laffeter");
                key.SetValue("DisplayIcon", InstalledExe);
                key.SetValue("InstallLocation", Folder);
                key.SetValue("UninstallString", "\"" + InstalledExe + "\" " + UninstallArgument);
                key.SetValue("EstimatedSize", size / 1024);
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
        }

        public static void Uninstall()
        {
            if (MessageBox.Show("Remove Tabhop, with its settings and remembered sites?", "Tabhop",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes || !StopRunningCopy()) return;
            try
            {
                Environment.CurrentDirectory = Path.GetTempPath(); // Windows keeps the current folder locked
                Program.StartWithWindows(null);
                File.Delete(Shortcut);
                if (Directory.Exists(Settings.Folder)) Retry(() => Directory.Delete(Settings.Folder, true));
                // A running program can't delete itself, but it can be moved. Windows clears the temp folder.
                if (File.Exists(InstalledExe))
                    Retry(() => File.Move(InstalledExe, Path.Combine(Path.GetTempPath(), "Tabhop-removed-" + Guid.NewGuid().ToString("N") + ".exe")));
                if (Directory.Exists(Folder) && Directory.GetFileSystemEntries(Folder).Length == 0) Directory.Delete(Folder);
                Registry.CurrentUser.DeleteSubKey(AppsKey, false); // last, so a failure can be tried again
                MessageBox.Show("Tabhop has been removed.", "Tabhop");
            }
            catch (Exception e) when (IsExpected(e))
            {
                MessageBox.Show("Not everything could be removed:\n\n" + e.Message + "\n\nYou can delete this folder yourself:\n" + Folder,
                    "Tabhop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static bool StopRunningCopy()
        {
            while (!RunningCopy.Stop())
                if (MessageBox.Show("Tabhop is still running. Exit it from its tray icon, then press OK.", "Tabhop",
                    MessageBoxButton.OKCancel) != MessageBoxResult.OK) return false;
            return true;
        }

        /// <summary>A program that just exited can keep its file locked for a moment.</summary>
        private static void Retry(Action action)
        {
            for (int left = 30; ; left--)
            {
                try { action(); return; }
                catch (Exception e) when (left > 0 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(100); }
            }
        }

        private static bool IsExpected(Exception e) => e is IOException || e is UnauthorizedAccessException
            || e is COMException || e is System.ComponentModel.Win32Exception || e is System.Security.SecurityException;

        private static string VersionOf(string exe) => Setup.ShortVersion(FileVersionInfo.GetVersionInfo(exe).ProductVersion);
    }
}
