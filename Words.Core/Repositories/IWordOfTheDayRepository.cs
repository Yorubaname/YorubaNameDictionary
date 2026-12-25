using Words.Core.Entities;

namespace Words.Core.Repositories
{
    /// <summary>A word is eligible when it is published and has a definition that doesn't need review.</summary>
    public interface IWordOfTheDayRepository
    {
        Task<WordOfTheDay?> FindAsync(string id);
        Task<WordOfTheDay?> GetLatestAsync();
        Task<List<string>> GetWordIdsInRoundAsync(int round);

        /// <summary>
        /// Saves the day's word. Pass <paramref name="replacedWordId"/> to replace an earlier pick. Does nothing,
        /// and returns false, when another request changed that day's word first.
        /// </summary>
        Task<bool> TrySaveAsync(WordOfTheDay wordOfTheDay, string? replacedWordId);

        Task<List<string>> GetEligibleWordIdsAsync();
        Task<WordEntry?> GetEligibleWordAsync(string wordId);
    }
}
