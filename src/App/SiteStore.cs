using System;
using System.IO;
using System.Runtime.Serialization;
using Everytab.Core;

namespace Everytab
{
    /// <summary>Keeps the learned sites in a small file, so a restart does not start from zero.</summary>
    internal sealed class SiteStore
    {
        private static readonly string FilePath = Path.Combine(Settings.Folder, "sites.json");

        private readonly object _gate = new object();
        private volatile bool _enabled;

        public readonly SiteMemory Memory = new SiteMemory();

        public SiteStore(bool enabled)
        {
            _enabled = enabled;
            if (!enabled) return;
            Try(() =>
            {
                if (!File.Exists(FilePath)) return;
                using (var file = File.OpenRead(FilePath)) Memory.Load(file);
            });
        }

        /// <summary>Turning it off also forgets everything learned, on disk too.</summary>
        public bool Enabled
        {
            get => _enabled;
            set
            {
                lock (_gate)
                {
                    _enabled = value;
                    if (value) return;
                    Memory.Clear();
                    Try(() => File.Delete(FilePath));
                }
            }
        }

        public void Learn(string title, string site, bool inUse)
        {
            lock (_gate) { if (_enabled) Memory.Learn(title, site, inUse, DateTime.Now); }
        }

        public DateTime LastUsed(string title) => _enabled ? Memory.LastUsed(title) : DateTime.MinValue;

        public string Find(string title) => _enabled ? Memory.Find(title, DateTime.Now) : "";

        public void Save()
        {
            lock (_gate)
            {
                if (!_enabled) return;
                var data = Memory.TakeChanges(DateTime.Now);
                if (data == null) return;
                Try(() =>
                {
                    // Write next to it first: being stopped half-way must not damage the real file.
                    Directory.CreateDirectory(Settings.Folder);
                    File.WriteAllBytes(FilePath + ".new", data);
                    if (File.Exists(FilePath)) File.Replace(FilePath + ".new", FilePath, null);
                    else File.Move(FilePath + ".new", FilePath);
                });
            }
        }

        private static void Try(Action action)
        {
            try { action(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SerializationException || e is FormatException)
            {
                Log.Write("Site memory: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8"));
            }
        }
    }
}
