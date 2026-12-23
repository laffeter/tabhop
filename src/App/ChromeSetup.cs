using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows;
using Everytab.Core;
using Microsoft.Win32;

namespace Everytab
{
    /// <summary>Tells Chrome which program our extension may talk to. Current user only.</summary>
    internal static class ChromeSetup
    {
        private const string HostName = "com.everytab.host";
        private const string RegistryPath = @"Software\Google\Chrome\NativeMessagingHosts\" + HostName;
        private const string ExtensionOrigin = "chrome-extension://khblnicjahohnjgpopmoiokffcmnpjoc/";

        [DataContract]
        private sealed class HostManifest
        {
            [DataMember(Name = "name")] public string Name = HostName;
            [DataMember(Name = "description")] public string Description = "Everytab";
            [DataMember(Name = "path")] public string Path = "";
            [DataMember(Name = "type")] public string Type = "stdio";
            [DataMember(Name = "allowed_origins")] public string[] AllowedOrigins = { ExtensionOrigin };
        }

        private static string ExePath => Assembly.GetExecutingAssembly().Location;

        private static bool IsRegistered
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RegistryPath)) return key != null; }
        }

        /// <summary>Updates what Chrome runs after a new version of the app is started.</summary>
        public static void RefreshIfRegistered()
        {
            if (IsRegistered) Register();
        }

        private static void Register()
        {
            var file = System.IO.Path.Combine(Settings.Folder, HostName + ".json");
            Directory.CreateDirectory(Settings.Folder);
            // Chrome keeps this program running, which locks its file. Giving Chrome a copy
            // means the app itself can still be replaced by a newer version.
            var connector = System.IO.Path.Combine(Settings.Folder, "Everytab.Connector.exe");
            try { File.Copy(ExePath, connector, true); }
            catch (IOException) when (File.Exists(connector)) { Log.Write("Connector is in use, keeping the existing copy"); }
            File.WriteAllBytes(file, Json.Write(new HostManifest { Path = connector }));
            using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath)) key.SetValue("", file);
        }

        public static void RunWizard()
        {
            var folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(ExePath)!, "extension");
            if (!Directory.Exists(folder))
            {
                MessageBox.Show("The \"extension\" folder is missing. It must be next to Everytab.exe:\n" + folder,
                    "Set up Chrome", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Register();
            Log.Write("Chrome setup: registered");
            // Another program may be holding the clipboard; the path is shown below anyway.
            try { Clipboard.SetText(folder); } catch (System.Runtime.InteropServices.COMException) { }
            Process.Start("explorer.exe", "\"" + folder + "\"");
            MessageBox.Show(
                "Do this once in each Chrome profile:\n\n" +
                "1. Open chrome://extensions\n" +
                "2. Turn on Developer mode (top right)\n" +
                "3. Click \"Load unpacked\" and choose this folder:\n" +
                "    " + folder + "\n" +
                "4. Click the Everytab icon in Chrome and name the profile\n\n" +
                "Keep the folder where it is: Chrome loads the extension from there.",
                "Set up Chrome", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
