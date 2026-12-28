using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Everytab.Core
{
    /// <summary>Works out which site an open tab is on by finding its title in the browsing history.</summary>
    public static class Sites
    {
        private static readonly Regex Counter = new Regex(@"^\(\d+\+?\)\s*");

        /// <summary>Sites put counters in titles, as in "(3) Inbox". They change, so ignore them.</summary>
        public static string Key(string title) => Counter.Replace(title.Trim(), "");

        /// <param name="wanted">Keys of the open tabs.</param>
        /// <param name="history">Title and address of visited pages, latest visit first.</param>
        /// <returns>Site by key. Pages that are not open are never included.</returns>
        public static Dictionary<string, string> Match(ISet<string> wanted, IEnumerable<KeyValuePair<string, string>> history)
        {
            var found = new Dictionary<string, string>();
            if (wanted.Count == 0) return found;
            foreach (var page in history)
            {
                var key = Key(page.Key);
                if (!wanted.Contains(key) || found.ContainsKey(key)) continue;
                var site = SiteOf(page.Value);
                if (site.Length == 0) continue;
                found.Add(key, site);
                if (found.Count == wanted.Count) break;
            }
            return found;
        }

        public static string SiteOf(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)) return "";
            if (uri.Scheme != "http" && uri.Scheme != "https") return "";
            return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host.Substring(4) : uri.Host;
        }
    }
}
