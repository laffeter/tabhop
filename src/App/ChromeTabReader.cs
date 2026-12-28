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
        private int _pending;

        public Task<List<SeenTab>> ListAsync(IEnumerable<WindowInfo> windows)
        {
            var handles = windows.Where(w => w.IsChromeBrowser).Select(w => w.Handle).ToList();
            return _worker.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                int fresh = handles.Count(Read);
                foreach (var closed in _remembered.Keys.Where(h => !Native.IsWindow(new IntPtr(h))).ToList())
                    _remembered.Remove(closed);
                var result = handles.Where(_remembered.ContainsKey).SelectMany(h => _remembered[h]).ToList();
                int known = handles.Count(_remembered.ContainsKey);
                Log.Write("Chrome windows: " + handles.Count + ", read: " + fresh + ", from memory: " + (known - fresh)
                    + ", tabs: " + result.Count + ", " + clock.ElapsedMilliseconds + " ms");
                return result;
            });
        }

        /// <summary>Updates what we know about one window, in the background.</summary>
        public void Remember(IntPtr window)
        {
            // If Chrome is slow to answer, skip rather than pile up requests.
            if (Interlocked.Exchange(ref _pending, 1) == 1) return;
            _worker.Run(() =>
            {
                Interlocked.Exchange(ref _pending, 0);
                return Read(window.ToInt64());
            });
        }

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

        private bool Read(long window)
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
                return true;
            }
            catch (Exception e) when (e is ElementNotAvailableException || e is InvalidOperationException
                || e is System.Runtime.InteropServices.COMException || e is TimeoutException)
            {
                return false;
            }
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
            request.Add(SelectionItemPattern.IsSelectedProperty);
            return request;
        }

        /// <summary>The tabs with their details as they are at this moment.</summary>
        private static List<AutomationElement> FindTabs(IntPtr window)
        {
            using (Details().Activate()) return SearchTabs(window);
        }

        private static List<AutomationElement> SearchTabs(IntPtr window)
        {
            var isTab = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            var queue = new Queue<AutomationElement>();
            queue.Enqueue(AutomationElement.FromHandle(window));
            for (int seen = 0; queue.Count > 0 && seen < MaxElements; seen++)
            {
                foreach (AutomationElement child in queue.Dequeue().FindAll(TreeScope.Children, Condition.TrueCondition))
                {
                    var type = child.Cached.ControlType;
                    if (type == ControlType.Document) continue; // the web page: large, and none of our business
                    if (type == ControlType.Tab)
                    {
                        var tabs = child.FindAll(TreeScope.Descendants, isTab);
                        if (tabs.Count > 0) return tabs.Cast<AutomationElement>().ToList();
                    }
                    queue.Enqueue(child);
                }
            }
            return new List<AutomationElement>();
        }
    }
}
