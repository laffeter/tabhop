using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Everytab.Core;

namespace Everytab
{
    /// <summary>
    /// Reads Chrome's tab bar through UI Automation, the Windows feature screen readers use.
    /// Nothing has to be installed in Chrome. A minimized window shows no tab bar, so the
    /// last list read from each window is kept and used instead.
    /// </summary>
    internal sealed class ChromeTabReader
    {
        private const int MaxElements = 400;

        private readonly Worker _worker = new Worker("Chrome tabs");
        private readonly Dictionary<long, List<SeenTab>> _remembered = new Dictionary<long, List<SeenTab>>(); // worker thread only
        private readonly Dictionary<long, Toolbar> _toolbars = new Dictionary<long, Toolbar>(); // worker thread only
        private readonly Dictionary<long, Dictionary<string, DateTime>> _used = new Dictionary<long, Dictionary<string, DateTime>>(); // worker thread only
        private readonly SiteStore _sites;
        private volatile List<SeenTab> _known = new List<SeenTab>();
        private DateTime _saved = DateTime.UtcNow;
        private int _pending;

        public ChromeTabReader(SiteStore sites) => _sites = sites;

        /// <summary>Every tab as last read, without asking Chrome. Safe to call from any thread.</summary>
        public List<SeenTab> Known => _known;

        /// <summary>The parts of a window's toolbar that tell which site is open, and whether we may remember it.</summary>
        private sealed class Toolbar
        {
            public AutomationElement? Address, Profile;
            /// <summary>Known to belong to one of the user's profiles, so not incognito. Never changes for a window.</summary>
            public bool Trusted;
        }

        /// <param name="inFront">The window the user was in when asking, which counts as using its current tab.</param>
        public Task<List<SeenTab>> ListAsync(IEnumerable<WindowInfo> windows, IntPtr inFront)
        {
            long used = inFront.ToInt64();
            var handles = windows.Where(w => w.IsChromeBrowser).Select(w => w.Handle).ToList();
            return _worker.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                int fresh = handles.Count(h => Read(h, inUse: h == used));
                foreach (var closed in _remembered.Keys.Concat(_toolbars.Keys).Where(h => !Native.IsWindow(new IntPtr(h))).ToList())
                {
                    _remembered.Remove(closed);
                    _toolbars.Remove(closed);
                    _used.Remove(closed);
                }
                var result = Publish();
                int known = handles.Count(_remembered.ContainsKey);
                Log.Write("Chrome windows: " + handles.Count + ", read: " + fresh + ", from memory: " + (known - fresh)
                    + ", tabs: " + result.Count + ", last use known: " + result.Count(t => t.LastUsed > DateTime.MinValue) + ", " + clock.ElapsedMilliseconds + " ms"
                    + (_sites.Enabled ? ", sites known: " + result.Count(t => t.Site.Length > 0) + ", windows trusted: " + _toolbars.Values.Count(t => t.Trusted) : ""));
                SaveNowAndThen();
                return result;
            });
        }

        /// <summary>Updates what we know about the window the user is in, or has just left.</summary>
        public void Remember(IntPtr window)
        {
            // If Chrome is slow to answer, skip rather than pile up requests.
            if (Interlocked.Exchange(ref _pending, 1) == 1) return;
            _worker.Run(() =>
            {
                Interlocked.Exchange(ref _pending, 0);
                bool read = Read(window.ToInt64(), inUse: true);
                Publish();
                SaveNowAndThen();
                return read;
            });
        }

        /// <summary>Makes copies, because others use them on their own threads.</summary>
        private List<SeenTab> Publish() => _known = _remembered.Values.SelectMany(t => t).Select(t => new SeenTab
        {
            WindowHandle = t.WindowHandle,
            Index = t.Index,
            Title = t.Title,
            IsActive = t.IsActive,
            Site = _sites.Find(t.Title),
            LastUsed = _used.TryGetValue(t.WindowHandle, out var used) && used.TryGetValue(SiteMemory.Clean(t.Title), out var time)
                ? time : _sites.LastUsed(t.Title),
        }).ToList();

        /// <summary>Call after bringing the window forward. True once the tab is confirmed as selected.</summary>
        public Task<bool> ActivateAsync(SeenTab tab) => _worker.Run(() =>
        {
            // A window that was minimized needs a moment before its tab bar is back.
            for (int attempt = 0; attempt < 20; attempt++, Thread.Sleep(50))
            {
                try
                {
                    var tabs = FindTabs(new IntPtr(tab.WindowHandle));
                    var target = Pick(tabs, tab);
                    if (target == null)
                    {
                        if (tabs.Count > 0) return false; // closed or renamed since we read it
                        continue;
                    }
                    if (IsSelected(target)) return true;
                    if (target.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern))
                        ((SelectionItemPattern)pattern).Select();
                }
                catch (ElementNotAvailableException) { } // the tab bar changed under us; look again
            }
            return false;
        });

        /// <summary>The same place in the bar if the title still fits, otherwise the nearest tab with that title.</summary>
        private static AutomationElement? Pick(List<AutomationElement> tabs, SeenTab wanted) =>
            tabs.Select((element, index) => new { element, index })
                .Where(t => ChromeNames.CleanTitle(t.element.Cached.Name) == wanted.Title)
                .OrderBy(t => Math.Abs(t.index - wanted.Index))
                .FirstOrDefault()?.element;

        private bool Read(long window, bool inUse)
        {
            try
            {
                var tabs = FindTabs(new IntPtr(window));
                if (tabs.Count == 0) return false;
                _remembered[window] = tabs.Select((t, i) => new SeenTab
                {
                    WindowHandle = window,
                    Index = i,
                    Title = ChromeNames.CleanTitle(t.Cached.Name),
                    IsActive = IsSelected(t),
                }).ToList();
            }
            catch (Exception e) when (IsExpected(e)) { return false; }

            if (inUse && _remembered[window].FirstOrDefault(t => t.IsActive) is SeenTab current)
            {
                // In memory only, so this is fine for incognito windows too.
                if (!_used.TryGetValue(window, out var used)) _used[window] = used = new Dictionary<string, DateTime>();
                used[SiteMemory.Clean(current.Title)] = DateTime.Now;
            }
            if (_sites.Enabled)
            {
                try { LearnSite(window, inUse); }
                catch (Exception e) when (IsExpected(e)) { _toolbars.Remove(window); } // look for it afresh next time
            }
            return true;
        }

        /// <summary>What happens when a window closes or changes while we look at it.</summary>
        private static bool IsExpected(Exception e) => e is ElementNotAvailableException || e is InvalidOperationException
            || e is System.Runtime.InteropServices.COMException || e is TimeoutException;

        /// <summary>Notes which site the tab in front is on. Only the site is kept, not the full address.</summary>
        private void LearnSite(long window, bool inUse)
        {
            var handle = new IntPtr(window);
            var before = Native.Title(handle);
            if (!before.EndsWith(WindowInfo.ChromeSuffix, StringComparison.Ordinal)) return;

            if (!_toolbars.TryGetValue(window, out var toolbar)) _toolbars[window] = toolbar = FindToolbar(handle);
            if (toolbar.Address == null || toolbar.Profile == null)
            {
                _toolbars.Remove(window);
                return;
            }
            var details = Details();
            if (!toolbar.Trusted)
            {
                var button = toolbar.Profile.GetUpdatedCache(details).Cached;
                toolbar.Trusted = ChromeNames.NamesProfile(button.Name + " " + button.HelpText, ChromeProfiles.All);
                if (!toolbar.Trusted) return; // incognito, guest, or not sure
            }
            var address = toolbar.Address.GetUpdatedCache(details);
            if (address.Cached.HasKeyboardFocus) return; // someone may be typing in it
            var site = Sites.FromAddressBar(address.GetCachedPropertyValue(ValuePattern.ValueProperty) as string ?? "");
            if (Native.Title(handle) != before) return; // went to another tab or page in the meantime

            var title = before.Substring(0, before.Length - WindowInfo.ChromeSuffix.Length);
            _sites.Learn(title, site, inUse);
            // The tab bar can add a note to the title, such as that the tab is playing sound.
            var tab = _remembered[window].FirstOrDefault(t => t.IsActive);
            if (tab != null && tab.Title != title && tab.Title.StartsWith(title, StringComparison.Ordinal)) _sites.Learn(tab.Title, site, inUse);
        }

        private void SaveNowAndThen()
        {
            if (DateTime.UtcNow - _saved < TimeSpan.FromMinutes(1)) return;
            _saved = DateTime.UtcNow;
            _sites.Save();
        }

        private static bool IsSelected(AutomationElement tab) =>
            tab.GetCachedPropertyValue(SelectionItemPattern.IsSelectedProperty) is true;

        /// <summary>
        /// What to send along with every element we ask for. Without this, each title and state is
        /// a separate question to Chrome, which adds up with many tabs.
        /// </summary>
        private static CacheRequest Details()
        {
            var request = new CacheRequest();
            request.Add(AutomationElement.ControlTypeProperty);
            request.Add(AutomationElement.NameProperty);
            request.Add(AutomationElement.ClassNameProperty);
            request.Add(AutomationElement.HelpTextProperty);
            request.Add(AutomationElement.HasKeyboardFocusProperty);
            request.Add(ValuePattern.ValueProperty);
            request.Add(SelectionItemPattern.IsSelectedProperty);
            return request;
        }

        /// <summary>The tabs with their details as they are at this moment.</summary>
        private static List<AutomationElement> FindTabs(IntPtr window)
        {
            var isTab = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            var tabs = new List<AutomationElement>();
            Walk(window, element =>
            {
                if (element.Cached.ControlType != ControlType.Tab) return Next.LookInside;
                tabs = element.FindAll(TreeScope.Descendants, isTab).Cast<AutomationElement>().ToList();
                return tabs.Count > 0 ? Next.Stop : Next.LookInside;
            });
            return tabs;
        }

        private static Toolbar FindToolbar(IntPtr window)
        {
            var found = new Toolbar();
            Walk(window, element =>
            {
                // Chrome's own names for these controls; unlike their labels, the same in every language.
                switch (element.Cached.ClassName)
                {
                    case "OmniboxViewViews": found.Address = element; break;
                    case "AvatarToolbarButton": found.Profile = element; break;
                    default: return element.Cached.ControlType == ControlType.Tab ? Next.Skip : Next.LookInside;
                }
                return found.Address != null && found.Profile != null ? Next.Stop : Next.Skip;
            });
            return found;
        }

        private enum Next { LookInside, Skip, Stop }

        /// <summary>Visits a window's controls level by level, leaving out the web page.</summary>
        private static void Walk(IntPtr window, Func<AutomationElement, Next> visit)
        {
            using (Details().Activate())
            {
                var queue = new Queue<AutomationElement>();
                queue.Enqueue(AutomationElement.FromHandle(window));
                for (int seen = 0; queue.Count > 0 && seen < MaxElements; seen++)
                {
                    foreach (AutomationElement child in queue.Dequeue().FindAll(TreeScope.Children, Condition.TrueCondition))
                    {
                        if (child.Cached.ControlType == ControlType.Document) continue; // large, and none of our business
                        var next = visit(child);
                        if (next == Next.Stop) return;
                        if (next == Next.LookInside) queue.Enqueue(child);
                    }
                }
            }
        }
    }
}
