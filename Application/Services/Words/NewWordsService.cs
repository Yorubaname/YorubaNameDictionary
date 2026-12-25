using Words.Core.Repositories;

namespace Application.Services.Words
{
    public record NewWordCounts(long Today, long ThisWeek);

    /// <summary>Counts words that readers saw for the first time today, and in the last 7 days including today.</summary>
    public class NewWordsService(IWordEntryRepository wordEntryRepository)
    {
        private const int DaysInWeek = 7;

        public async Task<NewWordCounts> GetCounts(DateTime utcNow)
        {
            var today = LagosTime.DateOf(utcNow);
            var todayStart = LagosTime.StartOfDayUtc(today);
            var weekStart = LagosTime.StartOfDayUtc(today.AddDays(1 - DaysInWeek));

            var firstPublished = await wordEntryRepository.GetFirstPublishDatesSinceAsync(weekStart);
            return new NewWordCounts(firstPublished.Count(date => date >= todayStart), firstPublished.Count);
        }
    }
}
