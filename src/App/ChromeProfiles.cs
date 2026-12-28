using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using Everytab.Core;

namespace Everytab
{
    /// <summary>Knows Chrome's profiles by folder and by the name the user gave them.</summary>
    internal static class ChromeProfiles
    {
        public static readonly string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "User Data");

        private static volatile Dictionary<string, string> _names = new Dictionary<string, string>();
        private static DateTime _loaded;
        private static readonly HashSet<string> Reported = new HashSet<string>();

        public static List<string> Folders => _names.Keys.ToList();

        /// <summary>Fills in which profile a Chrome window belongs to.</summary>
        public static void Describe(WindowInfo window)
        {
            var names = _names;
            window.ProfileFolder = ChromeNames.FolderFor(window.TaskbarId, names.Keys);
            window.ProfileName = names.TryGetValue(window.ProfileFolder, out var name) && name.Length > 0
                ? name : ChromeNames.NumberedName(window.TaskbarId);
            // The ID holds a folder such as "Profile 3", not the profile's name.
            if (window.ProfileFolder.Length == 0 && Reported.Add(window.TaskbarId))
                Log.Write("Chrome profile not recognised from taskbar ID \"" + window.TaskbarId + "\"");
        }

        /// <summary>Reads the names if that was a while ago. Reads a file, so keep it out of the pop-up's way.</summary>
        public static void Refresh()
        {
            if (DateTime.UtcNow - _loaded < TimeSpan.FromMinutes(10)) return;
            _loaded = DateTime.UtcNow;
            try
            {
                using (var file = OpenShared(Path.Combine(Folder, "Local State"))) _names = ChromeNames.ReadProfileNames(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SerializationException)
            {
                Log.Write("Chrome profile names: " + e.GetType().Name);
            }
        }

        /// <summary>Opens a file that Chrome may be using, without getting in its way.</summary>
        public static FileStream OpenShared(string path) =>
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }
}
