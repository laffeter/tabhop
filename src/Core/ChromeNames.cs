using System.Text.RegularExpressions;

namespace Everytab.Core
{
    /// <summary>Makes sense of the names Chrome gives its windows and tabs.</summary>
    public static class ChromeNames
    {
        private static readonly Regex MemoryNote = new Regex(@" [-–] (High )?memory usage [-–] .*$", RegexOptions.IgnoreCase);
        private static readonly Regex NumberedProfile = new Regex(@"Profile[ _]?(\d+)$", RegexOptions.IgnoreCase);

        /// <summary>Chrome can add "- Memory usage - 120 MB" to a tab's accessible name.</summary>
        public static string CleanTitle(string name) => MemoryNote.Replace(name, "").Trim();

        /// <summary>
        /// Chrome gives each profile's windows their own taskbar ID, which ends in the profile's
        /// folder name. Returns "Profile 3" for those, and "" for the first profile.
        /// </summary>
        public static string ProfileName(string taskbarId)
        {
            var match = NumberedProfile.Match(taskbarId);
            return match.Success ? "Profile " + match.Groups[1].Value : "";
        }
    }
}
