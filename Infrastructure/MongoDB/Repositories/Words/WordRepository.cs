using System.Text.RegularExpressions;
using MongoDB.Driver;
using YorubaOrganization.Core.Events;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure.Repositories;
using YorubaOrganization.Infrastructure;
using Words.Core.Entities;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Utilities;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Entities;
using Words.Core.Repositories;
using Words.Core.Dto.Response;
using Words.Core.Utilities;

namespace Infrastructure.MongoDB.Repositories.Words
{
    public class WordRepository : DictionaryEntryRepository<WordEntry>, IWordEntryRepository
    {
        private const string CollectionName = "Words";
        private const string YorubaDefinitionPlaceholder = "{{YORUBA-DEFINITION-PLACEHOLDER}}";
        private const string StatusCreated = "created";
        private const string StatusAllDefinitionsAdded = "all-definitions-added";
        private const string StatusSomeDefinitionsAdded = "some-definitions-added";
        private const string StatusSkippedDuplicate = "skipped-duplicate";
        private const string StatusNoValidDefinition = "no-valid-definition";
        private static string AuditUser(string? user) =>
            string.IsNullOrWhiteSpace(user) ? DictionaryEntryService<WordEntry>.SystemUserName : user;

        private const string DefinitionsNeedsReviewStateIndexName = "idx_words_definitions_needsreview_state";
        private static readonly object IndexCreationLock = new();
        private static bool _DoesWordDefinitionsNeedingReviewIndexExist;

        public async Task<List<WordEntry>> ListWordsAsync(
            int pageNumber,
            int pageSize,
            State[]? states,
            string? submittedBy,
            string? lastUpdatedBy,
            string? orderBy)
        {
            var filter = CreateWordsListFilter(states, submittedBy, lastUpdatedBy);
            return await RepoCollection
                .Find(filter)
                .Sort(GetWordsSort(orderBy))
                .Skip((Math.Max(1, pageNumber) - 1) * Math.Max(1, pageSize))
                .Limit(Math.Max(1, pageSize))
                .ToListAsync();
        }

        public async Task<IEnumerable<WordEntry>> GetAllWordsAsync(
            State[]? states,
            string? submittedBy,
            string? lastUpdatedBy,
            string? orderBy)
        {
            var projection = Builders<WordEntry>.Projection
                .Include(word => word.Title)
                .Exclude(word => word.Id);

            return await RepoCollection
                .Find(CreateWordsListFilter(states, submittedBy, lastUpdatedBy))
                .Sort(GetWordsSort(orderBy))
                .Project<WordEntry>(projection)
                .ToListAsync();
        }

        public Task<long> CountWordsAsync(State[]? states, string? submittedBy, string? lastUpdatedBy)
        {
            return RepoCollection.CountDocumentsAsync(CreateWordsListFilter(states, submittedBy, lastUpdatedBy));
        }

        public async Task<List<WordSuggestionDto>> SuggestByEnglishDefinitionAsync(string start)
        {
            // MongoDB and .NET both understand this pattern: the text, where no letter, mark or digit comes before it.
            var wordStart = $@"(?<![\p{{L}}\p{{M}}\p{{N}}]){Regex.Escape(start)}";
            var definitionFilter = Builders<Definition>.Filter;
            var matchingDefinition =
                definitionFilter.Regex(definition => definition.EnglishTranslation, new BsonRegularExpression(wordStart, "i"))
                & definitionFilter.Ne(definition => definition.NeedsReview, true);

            var words = await RepoCollection
                .Find(Builders<WordEntry>.Filter.Eq(word => word.State, State.PUBLISHED)
                    & Builders<WordEntry>.Filter.ElemMatch(word => word.Definitions, matchingDefinition))
                .Project(word => new { word.Title, word.Definitions })
                .ToListAsync();

            return [.. words
                .Select(word => new WordSuggestionDto(word.Title, word.Definitions
                    .Where(definition => definition.NeedsReview != true && definition.EnglishTranslation != null
                        && Regex.IsMatch(definition.EnglishTranslation, wordStart, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    .Select(definition => definition.EnglishTranslation!.Trim())
                    .MinBy(text => text.Length)))
                .Where(suggestion => suggestion.English != null)
                .OrderBy(suggestion => suggestion.English!.Length)
                .ThenBy(suggestion => suggestion.Word, StringComparer.Ordinal)];
        }

        public Task<List<WordEntry>> ListSoftDeletedAsync(bool dismissed, int pageNumber, int pageSize)
        {
            return RepoCollection
                .Find(SoftDeletedFilter(dismissed))
                .Sort(Builders<WordEntry>.Sort.Descending(word => word.SoftDeletion!.DeletedAt))
                .Skip((Math.Max(1, pageNumber) - 1) * Math.Max(1, pageSize))
                .Limit(Math.Max(1, pageSize))
                .ToListAsync();
        }

        public Task<long> CountSoftDeletedAsync(bool dismissed)
        {
            return RepoCollection.CountDocumentsAsync(SoftDeletedFilter(dismissed));
        }

        private static FilterDefinition<WordEntry> SoftDeletedFilter(bool dismissed)
        {
            var filterBuilder = Builders<WordEntry>.Filter;
            var filter = filterBuilder.Eq(word => word.State, State.DELETED);
            // Words soft-deleted before dismissal existed, or seeded without the record, count as not dismissed.
            return dismissed
                ? filter & filterBuilder.Eq(word => word.SoftDeletion!.Dismissed, true)
                : filter & filterBuilder.Ne(word => word.SoftDeletion!.Dismissed, true);
        }

        private static FilterDefinition<WordEntry> CreateWordsListFilter(
            State[]? states,
            string? submittedBy,
            string? lastUpdatedBy)
        {
            var filterBuilder = Builders<WordEntry>.Filter;

            // Soft-deleted words are only listed when asked for by state (an admin-only request).
            var filter = states is { Length: > 0 }
                ? filterBuilder.In(word => word.State, states)
                : filterBuilder.Ne(word => word.State, State.DELETED);

            if (!string.IsNullOrWhiteSpace(submittedBy))
            {
                filter &= filterBuilder.Eq(word => word.CreatedBy, submittedBy.Trim());
            }

            if (!string.IsNullOrWhiteSpace(lastUpdatedBy))
            {
                var wordClassMap = BsonClassMap.LookupClassMap(typeof(WordEntry));
                var auditClassMap = BsonClassMap.LookupClassMap(typeof(AuditStamp));
                var modifiersField = wordClassMap.AllMemberMaps
                    .Single(member => member.MemberName == nameof(WordEntry.Modifiers))
                    .ElementName;
                var updatedByField = wordClassMap.AllMemberMaps
                    .Single(member => member.MemberName == nameof(WordEntry.UpdatedBy))
                    .ElementName;
                var modifierByField = auditClassMap.GetMemberMap(nameof(AuditStamp.By)).ElementName;
                var latestModifierBy = new BsonDocument("$let", new BsonDocument
                {
                    {
                        "vars",
                        new BsonDocument("latestModifier", new BsonDocument("$arrayElemAt", new BsonArray
                        {
                            "$" + modifiersField,
                            -1
                        }))
                    },
                    {
                        "in",
                        new BsonDocument("$ifNull", new BsonArray
                        {
                            "$$latestModifier." + modifierByField,
                            "$" + updatedByField
                        })
                    }
                });
                var lastUpdatedByFilter = new BsonDocument("$expr", new BsonDocument("$eq", new BsonArray
                {
                    latestModifierBy,
                    lastUpdatedBy.Trim()
                }));

                filter &= new BsonDocumentFilterDefinition<WordEntry>(lastUpdatedByFilter);
            }

            return filter;
        }

        private static SortDefinition<WordEntry> GetWordsSort(string? orderBy)
        {
            // Id is a tiebreaker so skip/limit paging is stable when timestamps collide (e.g. bulk imports).
            var sort = Builders<WordEntry>.Sort;
            return string.Equals(orderBy, nameof(WordEntry.CreatedAt), StringComparison.OrdinalIgnoreCase)
                ? sort.Combine(sort.Descending(word => word.CreatedAt), sort.Descending(word => word.Id))
                : sort.Combine(sort.Descending(word => word.UpdatedAt), sort.Descending(word => word.Id));
        }

        public WordRepository(IMongoDatabaseFactory databaseFactory, ITenantProvider tenantProvider, IEventPubService eventPubService)
            : base(CollectionName, databaseFactory, tenantProvider, eventPubService)
        {
            EnsureIndexesCreated();
        }

        private sealed class UnwoundWordDefinition
        {
            public string Title { get; set; } = string.Empty;
            public State State { get; set; }
            public Definition Definitions { get; set; } = null!;
        }

        public async Task<List<DateTime>> GetFirstPublishDatesSinceAsync(DateTime sinceUtc)
        {
            var filter = Builders<WordEntry>.Filter.Eq(word => word.State, State.PUBLISHED)
                & Builders<WordEntry>.Filter.ElemMatch(word => word.Publishers, stamp => stamp.At >= sinceUtc);

            var histories = await RepoCollection.Find(filter)
                .Project(word => new { word.Publishers, word.Unpublishers })
                .ToListAsync();

            return [.. histories
                .Select(history => new
                {
                    FirstPublished = history.Publishers.Min(stamp => stamp.At),
                    // Unpublished before its first recorded publish means it was already on the website.
                    WasPublishedBefore = (history.Unpublishers ?? []).Any(stamp => stamp.At < history.Publishers.Min(p => p.At))
                })
                .Where(word => word.FirstPublished >= sinceUtc && !word.WasPublishedBefore)
                .Select(word => word.FirstPublished)];
        }

        public async Task<int> CountByStateAsync(State state)
        {
            var filter = Builders<WordEntry>.Filter.Eq(ne => ne.State, state);
            return (int)await RepoCollection.CountDocumentsAsync(filter);
        }

        public async Task<List<WordEntry>> FindByStateAsync(State state)
        {
            var filter = Builders<WordEntry>.Filter.Eq(ne => ne.State, state);
            return await RepoCollection.Find(filter).ToListAsync();
        }

        public async Task<WordEntry?> GetByIdAsync(string id)
        {
            var filter = Builders<WordEntry>.Filter.Eq(ne => ne.Id, id);
            return await RepoCollection.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<WordEntry?> AcceptSuggestionAsync(string id, string? acceptedBy = null)
        {
            var suggestedFilter = Builders<WordEntry>.Filter.Eq(w => w.Id, id)
                & Builders<WordEntry>.Filter.Eq(w => w.State, State.SUGGESTED);

            var suggestedWord = await RepoCollection.Find(suggestedFilter).FirstOrDefaultAsync();
            if (suggestedWord == null)
            {
                return null;
            }

            suggestedWord.State = State.NEW;

            var replaceResult = await RepoCollection.ReplaceOneAsync(suggestedFilter, suggestedWord);
            if (replaceResult.MatchedCount == 0)
            {
                return null;
            }

            await AppendAudit(suggestedWord.Id, AuditKind.Modify, new AuditStamp(AuditUser(acceptedBy)));

            return suggestedWord;
        }

        public async Task<bool> DeleteAsync(string id)
        {
            var filter = Builders<WordEntry>.Filter.Eq(ne => ne.Id, id);
            var result = await RepoCollection.DeleteOneAsync(filter);
            return result.DeletedCount > 0;
        }

        public async Task<string[]> DeleteSuggestedWordsBatchAsync(IEnumerable<string> words)
        {
            var requestedWords = words
                .Where(w => !string.IsNullOrWhiteSpace(w))
                .Select(w => w.Trim())
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();

            if (requestedWords.Length == 0)
            {
                return [];
            }

            var matchingTitlesFilter = Builders<WordEntry>.Filter.In(w => w.Title, requestedWords)
                & Builders<WordEntry>.Filter.Eq(w => w.State, State.SUGGESTED);

            var existingWords = (await RepoCollection
                    .Find(matchingTitlesFilter)
                    .Project(w => w.Title)
                    .ToListAsync())
                .OfType<string>()
                .Where(w => !string.IsNullOrWhiteSpace(w))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();

            if (existingWords.Length == 0)
            {
                return [];
            }

            var deleteFilter = Builders<WordEntry>.Filter.In(w => w.Title, existingWords)
                & Builders<WordEntry>.Filter.Eq(w => w.State, State.SUGGESTED);

            await RepoCollection.DeleteManyAsync(deleteFilter);

            return existingWords;
        }

        public async Task<int> DeleteByStateAsync(State state)
        {
            var filter = Builders<WordEntry>.Filter.Eq(ne => ne.State, state);
            var result = await RepoCollection.DeleteManyAsync(filter);
            return (int)result.DeletedCount;
        }

        // TODO YDict: Test that this definition content search works as expected.
        public async Task<HashSet<WordEntry>> FindEntryByDefinitionsContentContainingAndStateAsync(string title, State state)
        {
            var filter = Builders<WordEntry>.Filter.ElemMatch(ne => ne.Definitions,
            Builders<Definition>.Filter.Regex(d => d.Content, new BsonRegularExpression(title.ReplaceYorubaVowelsWithPattern(), "i")))
            & Builders<WordEntry>.Filter.Eq(ne => ne.State, state);
            var result = await RepoCollection.Find(filter).ToListAsync();
            return [.. result];
        }

        public async Task<List<WordEntry>> GetPublishedWithEtymologyPageAsync(int page, int count)
        {
            page = Math.Max(1, page);
            count = Math.Max(1, count);
            var skip = (page - 1) * count;

            var filter = Builders<WordEntry>.Filter.Eq(ne => ne.State, State.PUBLISHED);

            return await RepoCollection
                .Find(filter)
                .SortBy(ne => ne.Id)
                .Skip(skip)
                .Limit(count)
                .Project(ne => new WordEntry
                {
                    Id = ne.Id,
                    Title = ne.Title,
                    Etymology = ne.Etymology,
                    Definitions = ne.Definitions
                })
                .ToListAsync();
        }

        public async Task<IDictionary<string, string[]>> GetEnglishDefinitionsOfAsync(IEnumerable<string> words)
        {
            var requestedWords = words
                .Where(w => !string.IsNullOrWhiteSpace(w))
                .Select(w => w.Trim())
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();

            if (requestedWords.Length == 0)
            {
                return new Dictionary<string, string[]>();
            }

            var matchingWords = await RepoCollection
                .Find(Builders<WordEntry>.Filter.In(w => w.Title, requestedWords), SetCollationSecondary<FindOptions>(new FindOptions()))
                .Project(w => new
                {
                    w.Title,
                    w.Definitions
                })
                .ToListAsync();

            var result = requestedWords.ToDictionary(
                keySelector: word => word,
                elementSelector: _ => Array.Empty<string>());

            foreach (var matchingWord in matchingWords)
            {
                var englishDefinitions = matchingWord.Definitions
                    .Where(d => !string.IsNullOrWhiteSpace(d.EnglishTranslation))
                    .Select(d => d.EnglishTranslation!.Trim())
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .ToArray();

                result[matchingWord.Title] = englishDefinitions;
            }

            return result;
        }

        public async Task<IDictionary<string, string>> AddEnglishDefinitionsAsync(IDictionary<string, string> definitionsByWord, string? currentUser = null)
        {
            var requestWithManyMeanings = definitionsByWord
                .Where(kvp => !string.IsNullOrWhiteSpace(kvp.Key))
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => new[] { kvp.Value });

            return await AddEnglishDefinitionsAsync(requestWithManyMeanings, currentUser);
        }

        public async Task<IDictionary<string, string>> AddEnglishDefinitionsAsync(IDictionary<string, string[]> definitionsByWord, string? currentUser = null)
        {
            var requests = definitionsByWord
                .Where(kvp => !string.IsNullOrWhiteSpace(kvp.Key))
                .GroupBy(kvp => WordTitleNormalizer.Normalize(kvp.Key), StringComparer.CurrentCultureIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g
                        .SelectMany(kvp => kvp.Value ?? [])
                        .Where(value => !string.IsNullOrWhiteSpace(value))
                        .Select(value => value.Trim())
                        .Distinct(StringComparer.CurrentCultureIgnoreCase)
                        .ToArray(),
                    StringComparer.CurrentCultureIgnoreCase);

            var statuses = new Dictionary<string, string>();

            if (requests.Count == 0)
            {
                return statuses;
            }

            var requestedWords = requests.Keys.ToArray();
            var existingWords = await RepoCollection
                .Find(Builders<WordEntry>.Filter.In(w => w.Title, requestedWords), SetCollationSecondary<FindOptions>(new FindOptions()))
                .ToListAsync();

            var existingByTitle = existingWords.ToDictionary(w => w.Title, StringComparer.CurrentCultureIgnoreCase);

            foreach (var request in requests)
            {
                var meanings = request.Value;
                if (meanings.Length == 0)
                {
                    statuses[request.Key] = StatusNoValidDefinition;
                    continue;
                }

                if (!existingByTitle.TryGetValue(request.Key, out var wordEntry))
                {
                    await CreateWord(request.Key, meanings, currentUser);
                    statuses[request.Key] = StatusCreated;
                    continue;
                }

                var existingTranslations = wordEntry.Definitions
                    .Where(d => !string.IsNullOrWhiteSpace(d.EnglishTranslation))
                    .Select(d => d.EnglishTranslation!.Trim())
                    .ToHashSet(StringComparer.CurrentCultureIgnoreCase);

                var definitionsBefore = wordEntry.Definitions.ToList();
                var createdCount = 0;
                var skippedCount = 0;

                foreach (var meaning in meanings)
                {
                    if (existingTranslations.Contains(meaning))
                    {
                        skippedCount++;
                        continue;
                    }

                    wordEntry.Definitions.Add(new Definition
                    {
                        Content = YorubaDefinitionPlaceholder,
                        EnglishTranslation = meaning,
                        NeedsReview = true
                    });

                    existingTranslations.Add(meaning);
                    createdCount++;
                }

                if (createdCount == 0)
                {
                    statuses[request.Key] = StatusSkippedDuplicate;
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(currentUser))
                {
                    wordEntry.UpdatedBy = currentUser;
                }

                await RepoCollection.ReplaceOneAsync(
                    Builders<WordEntry>.Filter.Eq(w => w.Id, wordEntry.Id),
                    wordEntry);

                await AppendAudit(wordEntry.Id, AuditKind.Modify,
                    new AuditStamp(AuditUser(currentUser), EntryDiff.CountChangedFields(definitionsBefore, wordEntry.Definitions)));

                statuses[request.Key] = skippedCount == 0 ? StatusAllDefinitionsAdded : StatusSomeDefinitionsAdded;
            }

            return statuses;
        }

        public async Task<WordDefinitionsNeedingReviewPageDto> GetWordsWithDefinitionsNeedingReviewAsync(int page, int count)
        {
            page = Math.Max(1, page);
            count = Math.Max(1, count);
            var skip = (page - 1) * count;

            var groupedDefinitionsNeedingReview = RepoCollection
                .Aggregate(SetCollationSecondary<AggregateOptions>(new AggregateOptions()))
                .Unwind<WordEntry, UnwoundWordDefinition>(w => w.Definitions)
                .Match(x => x.Definitions.NeedsReview == true)
                .Group(
                    x => new { x.Title, x.State },
                    g => new WordDefinitionNeedsReviewDto(
                        g.Key.State,
                        g.Key.Title,
                        g.Max(x => x.Definitions.CreatedAt),
                        g.Count()));

            var totalItemsTask = groupedDefinitionsNeedingReview
                .Count()
                .FirstOrDefaultAsync();

            var itemsTask = groupedDefinitionsNeedingReview
                .SortBy(x => x.WordTitle)
                .Skip(skip)
                .Limit(count)
                .ToListAsync();

            await Task.WhenAll(totalItemsTask, itemsTask);

            return new WordDefinitionsNeedingReviewPageDto(
                page,
                count,
                totalItemsTask.Result?.Count ?? 0,
                itemsTask.Result);
        }

        private async Task CreateWord(string title, IEnumerable<string> meanings, string? currentUser)
        {
            var newWordEntry = new WordEntry
            {
                Title = title,
                State = State.NEW,
                Definitions = meanings
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value.Trim())
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .Select(value => new Definition
                    {
                        Content = YorubaDefinitionPlaceholder,
                        EnglishTranslation = value,
                        NeedsReview = true
                    })
                    .ToList()
            };

            if (!string.IsNullOrWhiteSpace(currentUser))
            {
                newWordEntry.CreatedBy = currentUser;
                newWordEntry.UpdatedBy = currentUser;
            }

            await Create(newWordEntry);
        }

        private bool EnsureIndexesCreated()
        {
            if (_DoesWordDefinitionsNeedingReviewIndexExist)
            {
                return true;
            }

            lock (IndexCreationLock)
            {
                if (_DoesWordDefinitionsNeedingReviewIndexExist)
                {
                    return true;
                }

                var indexKeys = Builders<WordEntry>.IndexKeys
                    .Ascending("Definitions.NeedsReview")
                    .Ascending(x => x.State);

                var indexModel = new CreateIndexModel<WordEntry>(
                    indexKeys,
                    new CreateIndexOptions { Name = DefinitionsNeedsReviewStateIndexName });

                RepoCollection.Indexes.CreateOne(indexModel);
                _DoesWordDefinitionsNeedingReviewIndexExist = true;
                return true;
            }
        }

        // TODO YDict: Implement the custom FindBy methods (which are commented out in the interface) here (based on definitions).

        protected override UpdateDefinition<WordEntry> GenerateCustomUpdateStatement(WordEntry newEntry) => Builders<WordEntry>.Update
                        .Set(ne => ne.PartOfSpeech, newEntry.PartOfSpeech)
                        .Set(ne => ne.Style, newEntry.Style)
                        .Set(ne => ne.GrammaticalFeature, newEntry.GrammaticalFeature)
                        .Set(ne => ne.Definitions, newEntry.Definitions);
    }
}
