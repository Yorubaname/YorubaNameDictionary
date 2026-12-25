using MongoDB.Bson;
using MongoDB.Driver;
using Words.Core.Entities;
using Words.Core.Repositories;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Infrastructure.MongoDB.Repositories.Words
{
    public class WordOfTheDayRepository : IWordOfTheDayRepository
    {
        private static readonly FilterDefinition<WordEntry> Eligible =
            Builders<WordEntry>.Filter.Eq(word => word.State, State.PUBLISHED) &
            Builders<WordEntry>.Filter.ElemMatch(word => word.Definitions,
                Builders<Definition>.Filter.Ne(definition => definition.NeedsReview, true) &
                Builders<Definition>.Filter.Regex(definition => definition.Content, new BsonRegularExpression(@"\S")));

        private readonly IMongoCollection<WordOfTheDay> _days;
        private readonly IMongoCollection<WordEntry> _words;

        public WordOfTheDayRepository(IMongoDatabaseFactory databaseFactory, ITenantProvider tenantProvider)
        {
            var database = databaseFactory.GetDatabaseForTenant(tenantProvider.GetCurrentTenant());
            _days = database.GetCollection<WordOfTheDay>("WordsOfTheDay");
            _words = database.GetCollection<WordEntry>("Words");
        }

        public async Task<WordOfTheDay?> FindAsync(string id) =>
            await _days.Find(day => day.Id == id).FirstOrDefaultAsync();

        public async Task<WordOfTheDay?> GetLatestAsync() =>
            await _days.Find(Builders<WordOfTheDay>.Filter.Empty).SortByDescending(day => day.Id).FirstOrDefaultAsync();

        public Task<List<string>> GetWordIdsInRoundAsync(int round) =>
            _days.Find(day => day.Round == round).Project(day => day.WordId).ToListAsync();

        public async Task<bool> TrySaveAsync(WordOfTheDay wordOfTheDay, string? replacedWordId)
        {
            if (replacedWordId != null)
            {
                var result = await _days.ReplaceOneAsync(
                    day => day.Id == wordOfTheDay.Id && day.WordId == replacedWordId, wordOfTheDay);
                return result.MatchedCount > 0;
            }

            try
            {
                await _days.InsertOneAsync(wordOfTheDay);
                return true;
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        }

        public Task<List<string>> GetEligibleWordIdsAsync() =>
            _words.Find(Eligible).Project(word => word.Id).ToListAsync();

        public async Task<WordEntry?> GetEligibleWordAsync(string wordId) =>
            await _words.Find(Eligible & Builders<WordEntry>.Filter.Eq(word => word.Id, wordId)).FirstOrDefaultAsync();
    }
}
