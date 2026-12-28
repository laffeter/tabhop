using System;
using System.IO;
using System.Runtime.Serialization;
using Tabhop.Core;

namespace Tabhop
{
    [DataContract]
    internal sealed class Settings
    {
        [DataMember(Name = "hotkey")] public string Hotkey = "Alt+Q";

        /// <summary>Remember the sites of visited tabs, so they can be searched.</summary>
        [DataMember(Name = "rememberSites")] public bool RememberSites = true;

        /// <summary>Offer to install when started from somewhere else, such as Downloads.</summary>
        [DataMember(Name = "askToInstall")] public bool AskToInstall = true;

        // Reading a file skips the defaults above, so a setting that is missing there needs this.
        [OnDeserializing]
        private void SetDefaults(StreamingContext context)
        {
            Hotkey = "Alt+Q";
            RememberSites = true;
            AskToInstall = true;
        }

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tabhop");
        public static string FilePath => Path.Combine(Folder, "settings.json");

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var file = File.OpenRead(FilePath)) return Json.Read<Settings>(file);
                var fresh = new Settings();
                fresh.Save();
                return fresh;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SerializationException)
            {
                Log.Write("Settings could not be read, using defaults: " + e.Message);
                return new Settings();
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(FilePath, Json.Write(this));
        }
    }

    /// <summary>Never write tab titles, addresses or folder names here.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Settings.Folder);
                    var file = Path.Combine(Settings.Folder, "log.txt");
                    if (File.Exists(file) && new FileInfo(file).Length > 1000000) File.Delete(file);
                    File.AppendAllText(file, DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
