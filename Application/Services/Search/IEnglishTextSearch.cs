namespace Application.Services.Search
{
    /// <summary>Finds published entries by their English text. The search engine behind it can be swapped.</summary>
    public interface IEnglishTextSearch<TEntry>
    {
        /// <summary>The entries that match well enough, best first.</summary>
        Task<IReadOnlyList<TEntry>> SearchPublishedAsync(string query);
    }
}
