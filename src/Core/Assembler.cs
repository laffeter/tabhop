using System;
using System.Collections.Generic;
using System.Linq;

namespace Everytab.Core
{
    /// <summary>
    /// Merges the window list with the tabs found inside windows. Windows are the baseline, so a
    /// window whose tabs are unknown is still listed.
    /// </summary>
    public static class Assembler
    {
        /// <param name="windows">Most recently used first.</param>
        public static List<Group> Build(
            IList<WindowInfo> windows, IEnumerable<ExplorerTab> explorerTabs, IEnumerable<SeenTab> chromeTabs)
        {
            var explorer = explorerTabs.ToLookup(t => t.WindowHandle);
            var chrome = chromeTabs.ToLookup(t => t.WindowHandle);
            var profiles = windows.Where(w => w.IsChromeBrowser).Select(w => w.TaskbarId)
                .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();

            return windows.Select(window =>
                window.IsChromeBrowser ? ChromeGroup(window, chrome[window.Handle], profiles.IndexOf(window.TaskbarId))
                : explorer[window.Handle].Any() ? ExplorerGroup(window, explorer[window.Handle])
                : PlainGroup(window)).ToList();
        }

        private static Group ChromeGroup(WindowInfo window, IEnumerable<SeenTab> tabs, int color)
        {
            var group = new Group
            {
                Title = "Chrome",
                Badge = window.ProfileName,
                BadgeColor = color,
                CardKey = "chrome:" + window.TaskbarId,
                ExePath = window.ExePath,
            };
            // The tab in front, then the last used ones, then those we never saw in use as in the tab bar.
            foreach (var tab in tabs.OrderByDescending(t => t.IsActive).ThenByDescending(t => t.LastUsed).ThenBy(t => t.Index))
            {
                group.Items.Add(new Item
                {
                    Id = "chrome:" + window.Handle + ":" + tab.Index,
                    Kind = ItemKind.ChromeTab,
                    Title = tab.Title,
                    Detail = tab.Site,
                    AppName = "Chrome",
                    Badge = window.ProfileName,
                    ExePath = window.ExePath,
                    IsActive = tab.IsActive,
                    WindowHandle = window.Handle,
                    Chrome = tab,
                });
            }
            if (group.Items.Count == 0)
            {
                var current = PlainGroup(window).Items[0];
                current.Title = window.Title.Substring(0, window.Title.Length - WindowInfo.ChromeSuffix.Length);
                current.AppName = "Chrome";
                current.Detail = "";
                current.Badge = window.ProfileName;
                group.Items.Add(current);
                group.TabsUnknown = true;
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
    }
}
