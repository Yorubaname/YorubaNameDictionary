using System.Globalization;
using Application.Mappers.Words;
using Words.Core.Dto.Response;
using Words.Core.Entities;
using Words.Core.Repositories;

namespace Application.Services.Words
{
    /// <summary>
    /// Picks one published word a day and remembers it, so the word stays the same all day. No word is picked
    /// again until every eligible word has had a turn.
    /// </summary>
    public class WordOfTheDayService(IWordOfTheDayRepository repository)
    {
        private const int MaxAttempts = 3;

        public Task<WordOfTheDayDto?> GetToday() => GetFor(LagosTime.DateOf(DateTime.UtcNow));

        public async Task<WordOfTheDayDto?> GetFor(DateOnly date)
        {
            var id = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            // Another request can save the day's pick first; then read theirs instead.
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var saved = await repository.FindAsync(id);
                if (saved != null)
                {
                    var word = await repository.GetEligibleWordAsync(saved.WordId);
                    if (word != null)
                    {
                        return ToDto(id, word);
                    }
                }

                // Nothing is picked yet, or the picked word has since left the website.
                var pick = await Pick(id);
                if (pick == null)
                {
                    return null;
                }
                await repository.TrySaveAsync(pick, replacedWordId: saved?.WordId);
            }

            return null;
        }

        private async Task<WordOfTheDay?> Pick(string id)
        {
            var eligible = await repository.GetEligibleWordIdsAsync();
            if (eligible.Count == 0)
            {
                return null;
            }

            var latest = await repository.GetLatestAsync();
            var round = latest?.Round ?? 1;
            var shown = await repository.GetWordIdsInRoundAsync(round);
            var candidates = eligible.Except(shown).ToList();

            if (candidates.Count == 0)
            {
                round++;
                // Don't open a new round with the word that closed the last one.
                candidates = eligible.Count == 1 ? eligible : [.. eligible.Where(wordId => wordId != latest!.WordId)];
            }

            return new WordOfTheDay { Id = id, WordId = candidates[Random.Shared.Next(candidates.Count)], Round = round };
        }

        private static WordOfTheDayDto ToDto(string date, WordEntry word)
        {
            var definition = word.Definitions.First(d => d.NeedsReview != true && !string.IsNullOrWhiteSpace(d.Content));
            return new WordOfTheDayDto(date, word.Title, definition.MapToDto(word));
        }
    }
}
