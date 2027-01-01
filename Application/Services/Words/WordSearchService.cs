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
        private const int MaxSuggestions = 4, ShortestTitleSearch = 2, ShortestEnglishSearch = 3;

        /// <summary>
        /// Return number of published words
        /// </summary>
        /// <returns></returns>
        public async Task<WordsMetadataDto> GetWordsMetadata()
        {
            return new WordsMetadataDto(0, 0, 0, TotalPublishedWords: await GetTotalEntriesPublished());
        }

        /// <summary>
        /// An exact title match alone, or else the matches ordered by <see cref="SearchResultMerger"/>.
        /// </summary>
        public async Task<IReadOnlyList<WordSearchHit>> Search(string searchTerm)
        {
            var exactFound = await EntryRepository.FindByTitleAndState(searchTerm, State.PUBLISHED);
            if (exactFound != null)
            {
                return [new WordSearchHit(exactFound)];
            }

            var startingWith = await EntryRepository.FindByTitleStartingWithAndState(searchTerm, State.PUBLISHED);
            var containing = startingWith.Count == 0 ? await FindContaining(searchTerm) : [];
            var english = (await englishSearch.SearchPublishedAsync(searchTerm))
                .Select(entry => new WordSearchHit(entry, EnglishMatchLocator.Locate(entry, searchTerm)))
                .Where(hit => hit.EnglishMatch != null)
                .ToList();

            var startingIds = startingWith.Select(entry => entry.Id).ToHashSet();
            var englishMatches = english
                .Where(hit => !startingIds.Contains(hit.Entry.Id))
                .ToDictionary(hit => hit.Entry.Id, hit => hit.EnglishMatch);

            return [.. SearchResultMerger
                .Merge(startingWith, english.Select(hit => hit.Entry), containing, settings.Value.MaxResults)
                .Select(entry => new WordSearchHit(entry, englishMatches.GetValueOrDefault(entry.Id)))];
        }

        /// <summary>
        /// What to suggest while someone types, in the order of <see cref="Search"/>: titles starting with the typed
        /// text, then words whose English meaning matches, then titles that merely contain it.
        /// </summary>
        public async Task<IReadOnlyList<WordSuggestionDto>> Suggest(string typed)
        {
            typed = typed.Trim();
            if (typed.Length < ShortestTitleSearch)
            {
                return [];
            }

            var startingWith = await EntryRepository.FindByTitleStartingWithAndState(typed, State.PUBLISHED);
            var suggestions = startingWith.Select(entry => new WordSuggestionDto(entry.Title)).Take(MaxSuggestions).ToList();

            if (suggestions.Count < MaxSuggestions)
            {
                var english = typed.Length < ShortestEnglishSearch
                    ? []
                    : await wordsRepository.SuggestByEnglishDefinitionAsync(typed);
                var containing = await EntryRepository.FindEntryByTitleContainingAndState(typed, State.PUBLISHED);
                suggestions = [.. suggestions
                    .Concat(english)
                    .Concat(containing.Select(entry => new WordSuggestionDto(entry.Title)))
                    .DistinctBy(suggestion => suggestion.Word)
                    .Take(MaxSuggestions)];
            }

            return suggestions;
        }

        private async Task<HashSet<WordEntry>> FindContaining(string searchTerm)
        {
            var found = await EntryRepository.FindEntryByTitleContainingAndState(searchTerm, State.PUBLISHED);
            found.UnionWith(await EntryRepository.FindEntryByVariantsContainingAndState(searchTerm, State.PUBLISHED));
            return found;
        }
    }
}