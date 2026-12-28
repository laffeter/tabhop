using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Everytab.Core;

namespace Everytab
{
    /// <summary>
    /// Finds the site of open tabs by looking up their titles in Chrome's history, so that
    /// "chatgpt" finds a tab titled "Trip ideas". Off unless the user turns it on.
    /// Only sites of open tabs are kept, in memory. Use from the UI thread.
    /// </summary>
    internal sealed class SiteFinder
    {
        private static readonly string TempFolder = Path.Combine(Settings.Folder, "temp");

        private readonly Worker _worker = new Worker("Sites");
        private readonly Dictionary<string, string> _known = new Dictionary<string, string>();
        private readonly HashSet<string> _asked = new HashSet<string>();
        private DateTime _lastLookup;
        private bool _enabled, _busy;

        public bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                _known.Clear();
                _asked.Clear();
                _lastLookup = default;
            }
        }

        /// <summary>Fills in the sites we already know.</summary>
        public void Apply(IList<SeenTab> tabs, IEnumerable<WindowInfo> windows)
        {
            var folders = FolderByWindow(windows);
            foreach (var tab in tabs) tab.Site = _known.TryGetValue(Key(folders, tab), out var site) ? site : "";
        }

        /// <summary>Looks up tabs whose site is not known yet. True when that found something new.</summary>
        public async Task<bool> LookUpAsync(IList<SeenTab> tabs, IEnumerable<WindowInfo> windows)
        {
            if (!_enabled || _busy) return false;
            var folders = FolderByWindow(windows);
            var missing = tabs.Where(t => t.Site.Length == 0).Select(t => new { Id = Key(folders, t), Folder = FolderOf(folders, t), Title = Sites.Key(t.Title) })
                .GroupBy(t => t.Id).Select(g => g.First()).ToList();
            var age = DateTime.UtcNow - _lastLookup;
            // Chrome saves history with some delay, so retry misses now and then, not every time.
            bool due = missing.Any(t => !_asked.Contains(t.Id)) ? age.TotalSeconds > 5 : age.TotalSeconds > 60;
            if (missing.Count == 0 || !due) return false;

            _busy = true;
            _lastLookup = DateTime.UtcNow;
            try
            {
                var clock = Stopwatch.StartNew();
                var wanted = missing.GroupBy(t => t.Folder).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(t => t.Title)));
                var all = ChromeProfiles.Folders;
                var found = await _worker.Run(() => wanted.ToDictionary(w => w.Key,
                    w => Search(w.Key.Length > 0 ? new List<string> { w.Key } : all, w.Value)));
                if (!_enabled) return false; // turned off while we were looking
                foreach (var tab in missing)
                {
                    _asked.Add(tab.Id);
                    if (found[tab.Folder].TryGetValue(tab.Title, out var site)) _known[tab.Id] = site;
                }
                Log.Write("Sites known for " + tabs.Count(t => _known.ContainsKey(Key(folders, t))) + " of " + tabs.Count
                    + " open tabs, " + clock.ElapsedMilliseconds + " ms");
                return found.Values.Any(f => f.Count > 0);
            }
            finally { _busy = false; }
        }

        private static Dictionary<string, string> Search(List<string> folders, HashSet<string> wanted)
        {
            var result = new Dictionary<string, string>();
            foreach (var folder in folders)
            {
                try
                {
                    // Chrome keeps the file in use, so work on a copy and remove it straight after.
                    Directory.CreateDirectory(TempFolder);
                    var copy = Path.Combine(TempFolder, "History");
                    var source = Path.Combine(ChromeProfiles.Folder, folder, "History");
                    foreach (var part in new[] { "", "-journal", "-wal" })
                        if (File.Exists(source + part)) Copy(source + part, copy + part);
                    foreach (var match in Sites.Match(wanted, HistoryFile.Pages(copy)))
                        if (!result.ContainsKey(match.Key)) result.Add(match.Key, match.Value);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException)
                {
                    Log.Write("Chrome history: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8"));
                }
                finally { DeleteCopies(); }
            }
            return result;
        }

        private static void Copy(string from, string to)
        {
            using (var source = ChromeProfiles.OpenShared(from))
            using (var target = File.Create(to)) source.CopyTo(target, 1 << 20);
        }

        /// <summary>Also called at startup, in case the app was stopped half-way through a lookup.</summary>
        public static void DeleteCopies()
        {
            try { if (Directory.Exists(TempFolder)) Directory.Delete(TempFolder, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Could not delete the history copy: " + e.GetType().Name); }
        }

        private static Dictionary<long, string> FolderByWindow(IEnumerable<WindowInfo> windows) =>
            windows.ToDictionary(w => w.Handle, w => w.ProfileFolder);

        private static string FolderOf(Dictionary<long, string> folders, SeenTab tab) =>
            folders.TryGetValue(tab.WindowHandle, out var folder) ? folder : "";

        private static string Key(Dictionary<long, string> folders, SeenTab tab) => FolderOf(folders, tab) + "\n" + Sites.Key(tab.Title);
    }
}
