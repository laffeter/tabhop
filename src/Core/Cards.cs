using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Everytab.Core
{
    public enum CardKind { ChromeProfile, Explorer, App, OtherApps }

    public enum RowKind
    {
        Item,
        /// <summary>One of several windows on a card; its tabs are the rows below it.</summary>
        Window,
        /// <summary>Stands in for rows left out to keep the card short.</summary>
        More,
    }

    public sealed class TreeRow
    {
        public RowKind Kind;
        public string Key = "";
        public string Text = "";
        public Item? Item;
        public int Depth = 1;
        /// <summary>Last child of its parent: the tree line ends here.</summary>
        public bool IsLast;
        /// <summary>For depth 2: the parent has siblings below, so its line continues past this row.</summary>
        public bool ParentContinues;
    }

    public sealed class Card
    {
        public CardKind Kind;
        public string Key = "";
        public string Title = "";
        public string Subtitle = "";
        /// <summary>Which colour a Chrome profile gets.</summary>
        public int Color;
        public string ExePath = "";
        public List<TreeRow> Rows = new List<TreeRow>();
    }

    /// <summary>Which parts of the tree the user opened or closed.</summary>
    public sealed class TreeState
    {
        public readonly HashSet<string> Collapsed = new HashSet<string>();
        public readonly HashSet<string> ShowAll = new HashSet<string>();
    }

    public sealed class Overview
    {
        public List<Card> Cards = new List<Card>();
        /// <summary>What Enter should open if the user does nothing else.</summary>
        public string? SuggestedId;
        public int WindowCount, TabCount;

        /// <summary>Equal for two overviews that look and behave the same, so redrawing can be skipped.</summary>
        public string Fingerprint()
        {
            var text = new StringBuilder();
            foreach (var card in Cards)
            {
                text.Append('\u0002').Append(card.Key).Append('\u0001').Append(card.Title).Append('\u0001')
                    .Append(card.Subtitle).Append('\u0001').Append(card.Color);
                foreach (var row in card.Rows)
                    text.Append('\u0003').Append((int)row.Kind).Append(row.Key).Append('\u0001').Append(row.Text)
                        .Append('\u0001').Append(row.Item?.Detail).Append(row.Item?.IsActive).Append(row.IsLast);
            }
            return text.ToString();
        }
    }

    /// <summary>Turns the window groups into cards, each holding a small tree.</summary>
    public static class CardBuilder
    {
        public const int RowLimit = 14;
        private const int SearchRowLimit = 40;
        private const string OnlyCurrent = "current tab only";

        /// <param name="groups">Most recently used window first.</param>
        public static Overview Build(IList<Group> groups, string query, TreeState state)
        {
            var overview = new Overview
            {
                WindowCount = groups.Count,
                TabCount = groups.SelectMany(g => g.Items).Count(i => i.Kind != ItemKind.Window),
            };
            var words = Search.Words(query);
            bool searching = words.Length > 0;
            if (searching)
            {
                var scored = groups
                    .Select(g => new { Group = g, Hits = g.Items.Select(i => new { Item = i, Score = Search.Score(i, words) }).Where(x => x.Score > 0).ToList() })
                    .Where(x => x.Hits.Count > 0).ToList();
                overview.SuggestedId = scored.SelectMany(x => x.Hits).OrderByDescending(h => h.Score).FirstOrDefault()?.Item.Id;
                groups = scored.Select(x => With(x.Group, x.Hits.Select(h => h.Item))).ToList();
            }
            else
            {
                // The first group is where the user already is, so offer the one before it.
                var previous = groups.Skip(1).FirstOrDefault() ?? groups.FirstOrDefault();
                overview.SuggestedId = (previous?.Items.FirstOrDefault(i => i.IsActive) ?? previous?.Items.FirstOrDefault())?.Id;
            }

            var others = new List<Group>();
            foreach (var same in groups.GroupBy(g => g.CardKey))
            {
                var kind = KindOf(same.First());
                if (kind == CardKind.App && same.Count() == 1) others.Add(same.First());
                else overview.Cards.Add(MakeCard(kind, same.Key, same.ToList(), state, searching));
            }
            if (others.Count > 0)
                overview.Cards.Add(MakeCard(CardKind.OtherApps, "apps", others, state, searching));

            // A fixed order, not most recent first: cards should stay where the eye expects them.
            overview.Cards = overview.Cards.OrderBy(c => c.Kind).ThenBy(c => c.Color)
                .ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            return overview;
        }

        /// <summary>Spreads cards over columns, filling the shortest one each time.</summary>
        public static List<List<Card>> Arrange(IList<Card> cards, int columns)
        {
            columns = Math.Max(1, Math.Min(columns, cards.Count));
            var result = Enumerable.Range(0, columns).Select(_ => new List<Card>()).ToList();
            var heights = new int[columns];
            foreach (var card in cards)
            {
                int shortest = Array.IndexOf(heights, heights.Min());
                result[shortest].Add(card);
                heights[shortest] += card.Rows.Count + 2; // the header and gap take about two rows
            }
            return result;
        }

        private static CardKind KindOf(Group group) =>
            group.CardKey.StartsWith("chrome:", StringComparison.Ordinal) ? CardKind.ChromeProfile
            : group.CardKey == "explorer" ? CardKind.Explorer
            : CardKind.App;

        private static Card MakeCard(CardKind kind, string key, List<Group> groups, TreeState state, bool searching)
        {
            var first = groups[0];
            int items = groups.Sum(g => g.Items.Count);
            bool tabs = kind == CardKind.ChromeProfile || kind == CardKind.Explorer;
            string count = items + (tabs ? " tab" : " window") + (items == 1 ? "" : "s");
            var card = new Card
            {
                Kind = kind,
                Key = key,
                Title = kind == CardKind.OtherApps ? "Other apps" : first.Badge.Length > 0 ? first.Badge : first.Title,
                Subtitle = first.Badge.Length > 0 && kind == CardKind.ChromeProfile ? first.Title + ", " + count : count,
                Color = first.BadgeColor,
                ExePath = kind == CardKind.OtherApps ? "" : first.ExePath,
            };
            if (groups.Count == 1 && first.TabsUnknown) card.Subtitle = OnlyCurrent;
            if (!searching && state.Collapsed.Contains(key)) return card;

            int limit = searching ? SearchRowLimit : RowLimit;
            if (tabs && groups.Count > 1)
            {
                int number = 0;
                int perWindow = Math.Max(4, limit / groups.Count);
                // Not by last use, so windows keep their number each time the pop-up opens.
                foreach (var group in groups.OrderBy(g => g.Items[0].WindowHandle))
                {
                    number++;
                    var windowKey = key + "/" + group.Items[0].WindowHandle;
                    bool last = number == groups.Count;
                    card.Rows.Add(new TreeRow { Kind = RowKind.Window, Key = windowKey, Text = "Window " + number + "  (" + (group.TabsUnknown ? OnlyCurrent : group.Items.Count.ToString()) + ")", IsLast = last });
                    if (!searching && state.Collapsed.Contains(windowKey)) continue;
                    AddItems(card.Rows, group.Items, windowKey, 2, !last, perWindow, state);
                }
            }
            else
            {
                AddItems(card.Rows, groups.SelectMany(g => g.Items).ToList(), key, 1, false, limit, state);
            }

            return card;
        }

        private static void AddItems(List<TreeRow> rows, List<Item> items, string key, int depth, bool parentContinues, int limit, TreeState state)
        {
            var shown = items;
            // Hiding only a row or two would not save any space.
            if (items.Count > limit + 2 && !state.ShowAll.Contains(key))
                shown = items.Where((item, i) => i < limit || item.IsActive && item.Kind != ItemKind.Window).ToList();
            foreach (var item in shown)
                rows.Add(new TreeRow { Kind = RowKind.Item, Key = item.Id, Text = item.Title, Item = item, Depth = depth, ParentContinues = parentContinues });
            if (shown.Count < items.Count)
                rows.Add(new TreeRow { Kind = RowKind.More, Key = key, Text = (items.Count - shown.Count) + " more…", Depth = depth, ParentContinues = parentContinues });
            rows[rows.Count - 1].IsLast = true;
        }

        private static Group With(Group g, IEnumerable<Item> items) => new Group
        {
            Title = g.Title, Badge = g.Badge, BadgeColor = g.BadgeColor, ExePath = g.ExePath,
            CardKey = g.CardKey, TabsUnknown = g.TabsUnknown, Items = items.ToList(),
        };
    }
}
