using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Everytab.Core
{
    public sealed class ChromeProfile
    {
        public string Name = "";
        /// <summary>First name on the profile's Google account, which Chrome shows on the profile button.</summary>
        public string GivenName = "";
    }

    /// <summary>Makes sense of the names Chrome gives its tabs, windows and profiles.</summary>
    public static class ChromeNames
    {
        private static readonly Regex MemoryNote = new Regex(@" [-–] (High )?memory usage [-–] .*$", RegexOptions.IgnoreCase);
        private static readonly Regex ProfileSuffix = new Regex(@"Profile[ _]?(\d*)$", RegexOptions.IgnoreCase);

        /// <summary>Chrome can add "- Memory usage - 120 MB" to a tab's accessible name.</summary>
        public static string CleanTitle(string name) => MemoryNote.Replace(name, "").Trim();

        /// <summary>
        /// Chrome gives each profile's windows their own taskbar ID, which ends in the name of the
        /// profile's folder. The first profile, "Default", has no such ending. "" means unknown.
        /// </summary>
        public static string FolderFor(string taskbarId, IEnumerable<string> folders)
        {
            if (taskbarId.Length == 0) return "";
            var all = folders.ToList();
            var id = Letters(taskbarId);
            return all.Where(f => f != "Default").OrderByDescending(f => f.Length)
                    .FirstOrDefault(f => id.EndsWith(Letters(f), StringComparison.OrdinalIgnoreCase))
                ?? (all.Contains("Default") && !ProfileSuffix.IsMatch(taskbarId) ? "Default" : "");
        }

        /// <summary>What to call a profile whose real name is not known: "Profile 3", or "".</summary>
        public static string NumberedName(string taskbarId)
        {
            var match = ProfileSuffix.Match(taskbarId);
            return match.Success && match.Groups[1].Length > 0 ? "Profile " + match.Groups[1].Value : "";
        }

        /// <summary>
        /// Whether the text on Chrome's profile button names one of the user's profiles. It does in a
        /// normal window. In incognito and guest windows, which otherwise look the same from outside,
        /// it does not. Unknown texts count as "no", so a change in Chrome cannot make us learn too much.
        /// </summary>
        public static bool NamesProfile(string buttonText, IEnumerable<ChromeProfile> profiles) =>
            profiles.SelectMany(p => new[] { p.Name, p.GivenName }).Where(n => n.Trim().Length > 0)
                .Any(n => Regex.IsMatch(buttonText, @"(?<!\w)" + Regex.Escape(n.Trim()) + @"(?!\w)"));

        /// <summary>
        /// Reads folder and names of each profile from Chrome's "Local State" file. The file
        /// also holds account details; only what is declared below is ever picked out of it.
        /// </summary>
        public static Dictionary<string, ChromeProfile> ReadProfiles(Stream localState) =>
            (Json.Read<LocalState>(localState).Profile?.Known ?? new Dictionary<string, ProfileInfo>())
                .ToDictionary(p => p.Key, p => new ChromeProfile
                { Name = p.Value?.Name ?? "", GivenName = p.Value?.GivenName ?? "" });

        [DataContract]
        private sealed class LocalState { [DataMember(Name = "profile")] public ProfileSection? Profile = null; }

        [DataContract]
        private sealed class ProfileSection { [DataMember(Name = "info_cache")] public Dictionary<string, ProfileInfo>? Known = null; }

        [DataContract]
        private sealed class ProfileInfo
        {
            [DataMember(Name = "name")] public string? Name = null;
            [DataMember(Name = "gaia_given_name")] public string? GivenName = null;
        }

        private static string Letters(string text) => new string(text.Where(char.IsLetterOrDigit).ToArray());
    }
}
