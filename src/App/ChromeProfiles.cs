using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using Everytab.Core;

namespace Everytab
{
    /// <summary>Knows Chrome's profiles by folder and by the name the user gave them.</summary>
    internal static class ChromeProfiles
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "User Data", "Local State");

        private static volatile Dictionary<string, ChromeProfile> _profiles = new Dictionary<string, ChromeProfile>();
        private static DateTime _loaded;
        private static readonly HashSet<string> Reported = new HashSet<string>();

        public static IEnumerable<ChromeProfile> All => _profiles.Values;

        /// <summary>Fills in which profile a Chrome window belongs to.</summary>
        public static void Describe(WindowInfo window)
        {
            var profiles = _profiles;
            var folder = ChromeNames.FolderFor(window.TaskbarId, profiles.Keys);
            window.ProfileName = profiles.TryGetValue(folder, out var profile) && profile.Name.Length > 0
                ? profile.Name : ChromeNames.NumberedName(window.TaskbarId);
            // The ID holds a folder such as "Profile 3", not the profile's name.
            if (folder.Length == 0 && Reported.Add(window.TaskbarId))
                Log.Write("Chrome profile not recognised from taskbar ID \"" + window.TaskbarId + "\"");
        }

        /// <summary>Reads the names if that was a while ago. Reads a file, so keep it out of the pop-up's way.</summary>
        public static void Refresh()
        {
            if (DateTime.UtcNow - _loaded < TimeSpan.FromMinutes(10)) return;
            _loaded = DateTime.UtcNow;
            try
            {
                // Chrome may be using the file; do not get in its way.
                using (var file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    _profiles = ChromeNames.ReadProfiles(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SerializationException)
            {
                Log.Write("Chrome profile names: " + e.GetType().Name);
            }
        }
    }
}
