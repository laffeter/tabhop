using System;
using System.Collections.Generic;
using System.Linq;

namespace Everytab.Core
{
    /// <summary>What one Chrome profile last reported.</summary>
    public sealed class ChromeProfile
    {
        public string Id = "";
        public string Label = "";
        public List<ChromeWindow> Windows = new List<ChromeWindow>();
    }

    /// <summary>
    /// Merges the window list with the tabs apps reported. Windows are the baseline, so a
    /// window whose tabs are unknown is still listed.
    /// </summary>
    public static class Assembler
    {
        /// <param name="windows">Most recently used first.</param>
        public static List<Group> Build(
            IList<WindowInfo> windows, IEnumerable<ChromeProfile> profiles, IEnumerable<ExplorerTab> explorerTabs,
            IEnumerable<SeenTab> seenTabs)
        {
            var chrome = Flatten(profiles);
            var seen = seenTabs.ToLookup(t => t.WindowHandle);
            int reported = chrome.Select(c => c.Profile.Id).Distinct().Count();
            var taskbarIds = windows.Where(w => w.IsChromeBrowser).Select(w => w.TaskbarId)
                .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
            var matched = MatchChrome(windows, chrome);
            var explorer = explorerTabs.ToLookup(t => t.WindowHandle);
            var groups = new List<Group>();

            foreach (var window in windows)
            {
                if (matched.TryGetValue(window.Handle, out var chromeWindow))
                    groups.Add(ChromeGroup(chromeWindow, window));
                else if (window.IsChromeBrowser)
                    groups.Add(SeenGroup(window, seen[window.Handle], reported + taskbarIds.IndexOf(window.TaskbarId)));
                else if (explorer[window.Handle].Any())
                    groups.Add(ExplorerGroup(window, explorer[window.Handle]));
                else
                    groups.Add(PlainGroup(window));
            }

            // The extension can still switch to these, even though we could not find their window.
            foreach (var orphan in chrome.Where(c => !matched.ContainsValue(c)))
                groups.Add(ChromeGroup(orphan, null));

            return groups;
        }

        private sealed class ProfileWindow
        {
            public ChromeProfile Profile = null!;
            public ChromeWindow Window = null!;
            public string Badge = "";
            public int Color;
            public bool Ambiguous;
            public string ActiveTitle = "";
        }

        private static List<ProfileWindow> Flatten(IEnumerable<ChromeProfile> profiles)
        {
            var ordered = profiles.OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
            var result = new List<ProfileWindow>();
            for (int i = 0; i < ordered.Count; i++)
            {
                var profile = ordered[i];
                var badge = profile.Label.Trim();
                if (badge.Length == 0 && ordered.Count > 1) badge = "Profile " + (i + 1);
                foreach (var window in profile.Windows.Where(w => w.Tabs != null && w.Tabs.Count > 0))
                {
                    result.Add(new ProfileWindow
                    {
                        Profile = profile,
                        Window = window,
                        Badge = badge,
                        Color = i,
                        ActiveTitle = window.Tabs!.FirstOrDefault(t => t.Active)?.Title?.Trim() ?? "",
                    });
                }
            }
            foreach (var same in result.GroupBy(r => r.ActiveTitle).Where(g => g.Count() > 1))
                foreach (var r in same) r.Ambiguous = true;
            return result;
        }

        /// <summary>
        /// Chrome does not tell extensions which Windows window they are in. The window title
        /// is "active tab title - Google Chrome", so match on that, tightest fit first.
        /// </summary>
        private static Dictionary<long, ProfileWindow> MatchChrome(IList<WindowInfo> windows, List<ProfileWindow> chrome)
        {
            var pairs =
                from w in windows
                where w.IsChrome
                from c in chrome
                where c.ActiveTitle.Length > 0
                    && (w.Title == c.ActiveTitle || w.Title.StartsWith(c.ActiveTitle + " - ", StringComparison.Ordinal))
                orderby w.Title.Length - c.ActiveTitle.Length
                select new { w.Handle, Chrome = c };

            var result = new Dictionary<long, ProfileWindow>();
            var used = new HashSet<ProfileWindow>();
            foreach (var pair in pairs)
            {
                if (result.ContainsKey(pair.Handle) || used.Contains(pair.Chrome)) continue;
                result.Add(pair.Handle, pair.Chrome);
                used.Add(pair.Chrome);
            }
            return result;
        }

        /// <summary>A Chrome window without the extension: use the tabs read from its tab bar.</summary>
        private static Group SeenGroup(WindowInfo window, IEnumerable<SeenTab> tabs, int color)
        {
            var profile = ChromeNames.ProfileName(window.TaskbarId);
            var group = new Group
            {
                Title = profile.Length > 0 ? "Chrome, " + profile : "Chrome",
                CardKey = "chrome:window:" + window.TaskbarId,
                BadgeColor = color,
                ExePath = window.ExePath,
            };
            foreach (var tab in tabs)
            {
                group.Items.Add(new Item
                {
                    Id = "seen:" + window.Handle + ":" + tab.Index,
                    Kind = ItemKind.SeenTab,
                    Title = tab.Title,
                    AppName = group.Title,
                    BadgeColor = color,
                    ExePath = window.ExePath,
                    IsActive = tab.IsActive,
                    WindowHandle = window.Handle,
                    Seen = tab,
                });
            }
            if (group.Items.Count == 0)
            {
                var plain = PlainGroup(window).Items[0];
                plain.Title = window.Title.Substring(0, window.Title.Length - " - Google Chrome".Length);
                plain.Detail = "";
                group.Items.Add(plain);
                group.TabsUnknown = true;
            }
            return group;
        }

        private static Group ChromeGroup(ProfileWindow source, WindowInfo? window)
        {
            var group = new Group
            {
                Title = "Chrome",
                CardKey = "chrome:" + source.Profile.Id,
                Badge = source.Badge,
                BadgeColor = source.Color,
                ExePath = window?.ExePath ?? "",
            };
            foreach (var tab in source.Window.Tabs!)
            {
                var url = tab.Url ?? "";
                group.Items.Add(new Item
                {
                    Id = "chrome:" + source.Profile.Id + ":" + tab.Id,
                    Kind = ItemKind.ChromeTab,
                    Title = string.IsNullOrWhiteSpace(tab.Title) ? url : tab.Title!.Trim(),
                    Detail = ShortUrl(url),
                    AppName = "Chrome",
                    Badge = source.Badge,
                    BadgeColor = source.Color,
                    ExePath = group.ExePath,
                    IsActive = tab.Active,
                    // Two windows with the same title: let Chrome focus the right one itself.
                    WindowHandle = source.Ambiguous ? 0 : window?.Handle ?? 0,
                    ProfileId = source.Profile.Id,
                    ChromeTabId = tab.Id,
                    ChromeWindowId = source.Window.Id,
                });
            }
            return group;
        }

        private static Group ExplorerGroup(WindowInfo window, IEnumerable<ExplorerTab> tabs)
        {
            var group = new Group { Title = "File Explorer", CardKey = "explorer", ExePath = window.ExePath };
            int index = 0;
            foreach (var tab in tabs)
            {
                group.Items.Add(new Item
                {
                    Id = "explorer:" + window.Handle + ":" + (tab.TabHandle != 0 ? tab.TabHandle : index),
                    Kind = ItemKind.ExplorerTab,
                    Title = tab.Name.Length > 0 ? tab.Name : window.Title,
                    Detail = tab.Location,
                    AppName = "File Explorer",
                    ExePath = window.ExePath,
                    WindowHandle = window.Handle,
                    Explorer = tab,
                });
                index++;
            }
            return group;
        }

        private static Group PlainGroup(WindowInfo window)
        {
            var group = new Group
            {
                Title = window.AppName,
                CardKey = window.ClassName == "CabinetWClass" ? "explorer" : "app:" + window.AppName,
                ExePath = window.ExePath,
            };
            group.Items.Add(new Item
            {
                Id = "window:" + window.Handle,
                Kind = ItemKind.Window,
                Title = window.Title,
                Detail = window.AppName,
                AppName = window.AppName,
                ExePath = window.ExePath,
                IsActive = true,
                WindowHandle = window.Handle,
            });
            return group;
        }

        public static string ShortUrl(string url)
        {
            foreach (var prefix in new[] { "https://www.", "http://www.", "https://", "http://" })
                if (url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return url.Substring(prefix.Length).TrimEnd('/');
            return url;
        }
    }
}
