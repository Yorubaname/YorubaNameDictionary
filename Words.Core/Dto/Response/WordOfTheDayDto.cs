namespace Words.Core.Dto.Response
{
    /// <param name="Date">The day in Lagos, as yyyy-MM-dd.</param>
    /// <param name="Definition">The word's first reviewed definition.</param>
    public record WordOfTheDayDto(string Date, string Word, DefinitionDto Definition);
}
