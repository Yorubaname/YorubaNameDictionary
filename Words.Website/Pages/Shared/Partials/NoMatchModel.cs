using Words.Core.Dto.Response;

namespace Words.Website.Pages.Shared.Partials
{
    /// <summary>
    /// A word that isn't in the dictionary, with published words similar to it.
    /// </summary>
    /// <param name="IsSearch">True on the search page, where the words found are the results rather than a consolation.</param>
    public record NoMatchModel(string? Query, WordEntryDto[] Words, List<string> Letters, bool IsSearch = false);
}
