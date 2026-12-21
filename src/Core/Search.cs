using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Everytab.Core
{
    public static class Search
    {
        /// <summary>
        /// Every word must match somewhere: title, address, app or profile. Ties keep the
        /// incoming order, which is most recently used window first.
        /// </summary>
        public static List<Item> Find(IEnumerable<Item> items, string query)
        {
            var words = Words(query);
            if (words.Length == 0) return items.ToList();
            return items
                .Select(item => new { item, score = Score(item, words) })
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.score)
                .Select(x => x.item)
                .ToList();
        }

        internal static string[] Words(string query) =>
            Fold(query).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        internal static int Score(Item item, string[] words)
        {
            string title = Fold(item.Title), detail = Fold(item.Detail);
            string context = Fold(item.AppName + " " + item.Badge);
            int total = 0;
            foreach (var word in words)
            {
                int best = Math.Max(Place(title, word, 100), Math.Max(Place(detail, word, 60), Place(context, word, 40)));
                if (best == 0) return 0;
                total += best;
            }
            return total;
        }

        private static int Place(string text, string word, int weight)
        {
            int at = text.IndexOf(word, StringComparison.Ordinal);
            if (at < 0) return 0;
            if (at == 0) return weight;
            for (; at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
                if (!char.IsLetterOrDigit(text[at - 1])) return weight * 8 / 10;
            return weight / 2;
        }

        /// <summary>Lower-cases and strips accents, so "sisli" finds "Şişli".</summary>
        public static string Fold(string text)
        {
            var result = new StringBuilder(text.Length);
            foreach (char c in text.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                result.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
            }
            return result.ToString();
        }
    }
}
