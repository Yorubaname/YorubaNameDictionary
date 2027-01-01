using System.Text.RegularExpressions;
using Words.Core.Dto.Response;
using Words.Core.Entities;

namespace Application.Services.Words
{
    /// <summary>
    /// Works out which English text to show for a word that English search found. MongoDB doesn't say which field
    /// matched, so this compares words more loosely than its stemmer does.
    /// </summary>
    public static class EnglishMatchLocator
    {
        private const string Definition = "Definition", Etymology = "Etymology", Example = "Example";
        private const int ShortestPrefix = 3;

        /// <summary>
        /// The text that best matches the query, or null when only a definition still needing review matches:
        /// the website hides those, so the word shouldn't be found by them.
        /// </summary>
        public static EnglishMatchDto? Locate(WordEntry entry, string query)
        {
            var queryWords = Split(query);
            var visible = Texts(entry, needsReview: false).ToList();

            // MaxBy keeps the first of equals, so definitions win over etymology, and etymology over examples.
            var best = visible.MaxBy(text => Score(text.Text, queryWords));
            if (best != null && Score(best.Text, queryWords) > 0)
            {
                return best;
            }

            var onlyHiddenTextMatches = Texts(entry, needsReview: true).Any(text => Score(text.Text, queryWords) > 0);
            return onlyHiddenTextMatches ? null : visible.FirstOrDefault();
        }

        private static IEnumerable<EnglishMatchDto> Texts(WordEntry entry, bool needsReview)
        {
            var definitions = entry.Definitions.Where(d => (d.NeedsReview == true) == needsReview).ToList();
            var etymology = needsReview ? [] : entry.Etymology;

            return definitions.Select(d => (Text: d.EnglishTranslation, Field: Definition))
                .Concat(etymology.Select(e => (Text: (string?)e.Meaning, Field: Etymology)))
                .Concat(definitions.SelectMany(d => d.Examples).Select(e => (Text: e.EnglishTranslation, Field: Example)))
                .Where(text => !string.IsNullOrWhiteSpace(text.Text))
                .Select(text => new EnglishMatchDto(text.Text!.Trim(), text.Field));
        }

        /// <summary>Longer words count for more, so "palace" decides what is shown for "the palace".</summary>
        private static int Score(string text, HashSet<string> queryWords)
        {
            var textWords = Split(text);
            return queryWords.Sum(word =>
                textWords.Contains(word) ? word.Length + 1
                : textWords.Any(other => SharePrefix(word, other)) ? word.Length
                : 0);
        }

        // "candle" and "candles", "judge" and "judging": the shorter one, less a final "e", starts the longer one.
        private static bool SharePrefix(string a, string b)
        {
            var (shorter, longer) = a.Length <= b.Length ? (a, b) : (b, a);
            var stem = shorter.EndsWith('e') && shorter.Length > ShortestPrefix ? shorter[..^1] : shorter;
            return stem.Length >= ShortestPrefix && longer.StartsWith(stem, StringComparison.Ordinal);
        }

        private static HashSet<string> Split(string text) =>
            [.. Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{M}\p{N}]+").Select(match => match.Value)];
    }
}
