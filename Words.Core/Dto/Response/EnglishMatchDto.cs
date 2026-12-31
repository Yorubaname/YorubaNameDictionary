namespace Words.Core.Dto.Response
{
    /// <summary>The English text that made a word match a search.</summary>
    /// <param name="Field"><c>Definition</c>, <c>Etymology</c> or <c>Example</c>.</param>
    public record EnglishMatchDto(string Text, string Field);
}
