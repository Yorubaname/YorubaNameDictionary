namespace Words.Core.Dto.Response
{
    public record WordsMetadataDto(
        long TotalWords,
        long TotalNewWords,
        long TotalModifiedWords,
        long TotalPublishedWords,
        long TotalUnpublishedWords = 0,
        long NewWordsToday = 0,
        long NewWordsThisWeek = 0);
}
