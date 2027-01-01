using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Application.Services.Search;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Infrastructure.MongoDB.Search
{
    /// <summary>
    /// English search on a weighted MongoDB text index, which stems words and skips filler words such as "the".
    /// </summary>
    /// <param name="indexName">
    /// Ends in a version. Raise it when the fields or weights change, so that the old index is replaced.
    /// </param>
    /// <param name="fieldWeights">The English fields to index. The first one is the entry's main English field.</param>
    public abstract class MongoEnglishTextSearch<TEntry>(
        IMongoDatabaseFactory databaseFactory,
        ITenantProvider tenantProvider,
        IOptions<EnglishSearchSettings<TEntry>> settings,
        string collectionName,
        string indexName,
        (string Field, int Weight)[] fieldWeights) : IEnglishTextSearch<TEntry>
        where TEntry : DictionaryEntry<TEntry>
    {
        private const string ScoreField = "_searchScore";
        private const int IndexNotFoundCode = 27;
        private static readonly ConcurrentDictionary<string, bool> ReadyIndexes = new();

        private readonly IMongoCollection<TEntry> _collection =
            databaseFactory.GetDatabaseForTenant(tenantProvider.GetCurrentTenant()).GetCollection<TEntry>(collectionName);
        private readonly EnglishSearchSettings<TEntry> _settings = settings.Value;

        public async Task<IReadOnlyList<TEntry>> SearchPublishedAsync(string query)
        {
            // MongoDB reads "..." as a phrase and -word as "without this word". Visitors mean neither.
            var words = query.Replace('"', ' ').Replace('-', ' ').Trim();
            if (words.Length == 0)
            {
                return [];
            }

            await EnsureIndex();

            var published = Builders<TEntry>.Filter.Eq(entry => entry.State, State.PUBLISHED);
            var documents = await _collection
                .Find(Builders<TEntry>.Filter.Text(words) & published)
                .Project<BsonDocument>(Builders<TEntry>.Projection.MetaTextScore(ScoreField))
                .Sort(Builders<TEntry>.Sort.MetaTextScore(ScoreField))
                // More than are shown, because some may be dropped later as duplicates of Yoruba matches.
                .Limit(_settings.MaxResults * 3)
                .ToListAsync();

            if (documents.Count == 0)
            {
                return await FindByWholeText(query.Trim(), published);
            }

            var minScore = Math.Max(_settings.MinScore, documents[0][ScoreField].ToDouble() * _settings.MinRelativeScore);
            return [.. documents.TakeWhile(document => document[ScoreField].ToDouble() >= minScore).Select(ToEntry)];
        }

        private static TEntry ToEntry(BsonDocument document)
        {
            document.Remove(ScoreField);
            return BsonSerializer.Deserialize<TEntry>(document);
        }

        /// <summary>
        /// Text search ignores filler words, so a query of nothing else ("to be") finds an entry only when that is
        /// its whole meaning.
        /// </summary>
        private async Task<List<TEntry>> FindByWholeText(string query, FilterDefinition<TEntry> published)
        {
            var wholeText = new BsonRegularExpression($@"^\s*{Regex.Escape(query)}\s*[.!]?\s*$", "i");
            return await _collection
                .Find(Builders<TEntry>.Filter.Regex(fieldWeights[0].Field, wholeText) & published)
                .Limit(_settings.MaxResults)
                .ToListAsync();
        }

        private async Task EnsureIndex()
        {
            var key = $"{_collection.CollectionNamespace.FullName}/{indexName}";
            if (ReadyIndexes.ContainsKey(key))
            {
                return;
            }

            var indexes = await (await _collection.Indexes.ListAsync()).ToListAsync();
            if (indexes.All(index => index["name"] != indexName))
            {
                // A collection can have only one text index, so an older version has to go first.
                foreach (var oldIndex in indexes.Where(index => index["key"].AsBsonDocument.Contains("_fts")))
                {
                    try
                    {
                        await _collection.Indexes.DropOneAsync(oldIndex["name"].AsString);
                    }
                    catch (MongoCommandException e) when (e.Code == IndexNotFoundCode)
                    {
                        // Another request dropped it first.
                    }
                }

                await _collection.Indexes.CreateOneAsync(new CreateIndexModel<TEntry>(
                    Builders<TEntry>.IndexKeys.Combine(fieldWeights.Select(f => Builders<TEntry>.IndexKeys.Text(f.Field))),
                    new CreateIndexOptions
                    {
                        Name = indexName,
                        DefaultLanguage = "english",
                        // By default a field named "language" on an entry would change, or reject, its indexing.
                        LanguageOverride = "_searchLanguage",
                        Weights = new BsonDocument(fieldWeights.Select(f => new BsonElement(f.Field, f.Weight)))
                    }));
            }

            ReadyIndexes[key] = true;
        }
    }
}
