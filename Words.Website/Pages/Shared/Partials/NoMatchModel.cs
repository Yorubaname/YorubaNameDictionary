using Words.Core.Dto.Response;

namespace Words.Website.Pages.Shared.Partials
{
    /// <summary>
    /// A word that isn't in the dictionary, with published words similar to it.
    /// </summary>
    public record NoMatchModel(string? Query, WordEntryDto[] Words, List<string> Letters);
}
