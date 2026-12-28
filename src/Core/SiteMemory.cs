using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Everytab.Core
{
    /// <summary>
    /// Remembers which site a tab title belongs to, so "chatgpt" finds a tab titled "Trip ideas",
    /// and when that tab was last used.
    /// Titles are only kept as keyed hashes: they can be looked up, but not read back.
    /// Safe to use from several threads.
    /// </summary>
    public sealed class SiteMemory
    {
        public const int KeepDays = 30;
        private const int MaxEntries = 3000;
        private static readonly Regex Counter = new Regex(@"^\(\d+\+?\)\s*");

        private readonly object _gate = new object();
        private Saved _data = Fresh();
        private bool _changed;

        public int Count { get { lock (_gate) return _data.Sites!.Count; } }

        /// <param name="inUse">The user is on this tab now, rather than it being in front in some other window.</param>
        public void Learn(string title, string site, bool inUse, DateTime now)
        {
            if (site.Length == 0 || Clean(title).Length == 0) return;
            lock (_gate)
            {
                var key = Key(title);
                Entry? known = _data.Sites!.TryGetValue(key, out var entry) ? entry : null;
                long used = inUse ? Minute(now) : known?.Used ?? 0;
                if (known != null && known.Site == site && known.Day == Day(now) && known.Used == used) return;
                _data.Sites[key] = new Entry { Site = site, Day = Day(now), Used = used };
                _changed = true;
            }
        }

        /// <summary>The site, or "". Finding one also counts as seeing it, so open tabs never expire.</summary>
        public string Find(string title, DateTime now)
        {
            lock (_gate)
            {
                if (!_data.Sites!.TryGetValue(Key(title), out var known)) return "";
                if (known.Day != Day(now))
                {
                    known.Day = Day(now);
                    _changed = true;
                }
                return known.Site!;
            }
        }

        /// <summary>To the minute. DateTime.MinValue when not known.</summary>
        public DateTime LastUsed(string title)
        {
            lock (_gate)
                return _data.Sites!.TryGetValue(Key(title), out var known) && known.Used > 0 ? Start.AddMinutes(known.Used) : DateTime.MinValue;
        }

        public void Clear()
        {
            lock (_gate)
            {
                _data = Fresh();
                _changed = false;
            }
        }

        /// <summary>What to save, or null when nothing changed since the last time.</summary>
        public byte[]? TakeChanges(DateTime now)
        {
            lock (_gate)
            {
                if (!_changed) return null;
                _changed = false;
                _data.Sites = _data.Sites!.Where(s => Day(now) - s.Value.Day <= KeepDays)
                    .OrderByDescending(s => s.Value.Day).Take(MaxEntries).ToDictionary(s => s.Key, s => s.Value);
                return Json.Write(_data);
            }
        }

        public void Load(Stream file)
        {
            var data = Json.Read<Saved>(file);
            if (data?.Salt == null || data.Salt.Length == 0 || data.Sites == null || data.Sites.Values.Any(e => e?.Site == null))
                throw new SerializationException("Incomplete file");
            lock (_gate) _data = data;
        }

        /// <summary>Sites put counters in titles, as in "(3) Inbox". They change, so ignore them.</summary>
        public static string Clean(string title) => Counter.Replace(title.Trim(), "");

        private string Key(string title)
        {
            using (var hash = new HMACSHA256(Convert.FromBase64String(_data.Salt!)))
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(Clean(title))), 0, 15);
        }

        private static readonly DateTime Start = new DateTime(2020, 1, 1);
        private static int Day(DateTime time) => (int)(time - Start).TotalDays;
        private static long Minute(DateTime time) => (long)(time - Start).TotalMinutes;

        private static Saved Fresh()
        {
            var salt = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(salt);
            return new Saved { Salt = Convert.ToBase64String(salt), Sites = new Dictionary<string, Entry>() };
        }

        [DataContract]
        private sealed class Saved
        {
            [DataMember(Name = "salt")] public string? Salt = null;
            [DataMember(Name = "sites")] public Dictionary<string, Entry>? Sites = null;
        }

        [DataContract]
        private sealed class Entry
        {
            [DataMember(Name = "site")] public string? Site = null;
            /// <summary>Last day the tab was seen open.</summary>
            [DataMember(Name = "day")] public int Day = 0;
            /// <summary>Minute the tab was last in use, or 0.</summary>
            [DataMember(Name = "used")] public long Used = 0;
        }
    }
}
