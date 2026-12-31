using Application.Services.Search;
using Microsoft.Extensions.Options;
using Words.Core.Dto.Response;
using Words.Core.Entities;
using Words.Core.Repositories;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Enums;

namespace Application.Services.Words
{
    public class WordSearchService(
        IWordEntryRepository wordsRepository,
        IEnglishTextSearch<WordEntry> englishSearch,
        IOptions<EnglishSearchSettings<WordEntry>> settings) : SearchService<WordEntry>(wordsRepository)
    {
        /// <summary>
        /// Return number of published words
        /// </summary>
        /// <returns></returns>
        public async Task<WordsMetadataDto> GetWordsMetadata()
        {
            return new WordsMetadataDto(0, 0, 0, TotalPublishedWords: await GetTotalEntriesPublished());
        }

        /// <summary>
        /// An exact title match alone, or else Yoruba matches followed by English ones, best first.
        /// </summary>
        public async Task<IReadOnlyList<WordSearchHit>> Search(string searchTerm)
        {
            var exactFound = await EntryRepository.FindByTitleAndState(searchTerm, State.PUBLISHED);
            if (exactFound != null)
            {
                return [new WordSearchHit(exactFound)];
            }

            var yoruba = await FindByTitleOrVariant(searchTerm);
            var english = (await englishSearch.SearchPublishedAsync(searchTerm))
                .Select(entry => (Entry: entry, Match: EnglishMatchLocator.Locate(entry, searchTerm)))
                .Where(found => found.Match != null)
                .ToList();

            var yorubaIds = yoruba.Select(entry => entry.Id).ToHashSet();
            var englishMatches = english.ToDictionary(found => found.Entry.Id, found => found.Match);

            return [.. SearchResultMerger
                .Merge(yoruba, english.Select(found => found.Entry), settings.Value.MaxResults)
                .Select(entry => new WordSearchHit(entry, yorubaIds.Contains(entry.Id) ? null : englishMatches[entry.Id]))];
        }

        private async Task<HashSet<WordEntry>> FindByTitleOrVariant(string searchTerm)
        {
            var startingWithSearchTerm = await EntryRepository.FindByTitleStartingWithAndState(searchTerm, State.PUBLISHED);
            if (startingWithSearchTerm.Count != 0)
            {
                return startingWithSearchTerm;
            }

            var possibleFound = await EntryRepository.FindEntryByTitleContainingAndState(searchTerm, State.PUBLISHED);
            possibleFound.UnionWith(await EntryRepository.FindEntryByVariantsContainingAndState(searchTerm, State.PUBLISHED));
            return possibleFound;
        }
    }
}