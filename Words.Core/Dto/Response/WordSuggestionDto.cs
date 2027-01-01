namespace Words.Core.Dto.Response
{
    /// <summary>A word suggested while someone types a search.</summary>
    /// <param name="English">The English meaning that matched, or null when the Yoruba title did.</param>
    public record WordSuggestionDto(string Word, string? English = null);
}
