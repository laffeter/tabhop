using System;
using System.IO;
using System.Runtime.Serialization;
using Everytab.Core;

namespace Everytab
{
    [DataContract]
    internal sealed class Settings
    {
        [DataMember(Name = "hotkey")] public string Hotkey = "Alt+Q";

        /// <summary>Also accept tabs from the optional Chrome extension, which knows addresses and tab groups.</summary>
        [DataMember(Name = "useExtension", EmitDefaultValue = false)] public bool UseExtension = false;

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Everytab");
        public static string FilePath => Path.Combine(Folder, "settings.json");

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath)) return Json.Read<Settings>(File.ReadAllBytes(FilePath));
                var fresh = new Settings();
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(FilePath, Json.Write(fresh));
                return fresh;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SerializationException)
            {
                Log.Write("Settings could not be read, using defaults: " + e.Message);
                return new Settings();
            }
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
