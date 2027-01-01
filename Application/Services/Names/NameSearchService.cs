using Application.Services.Search;
using Core.Entities;
using Core.Repositories;
using Microsoft.Extensions.Options;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Dto.Response;
using YorubaOrganization.Core.Enums;

namespace Application.Services.Names
{
    public class NameSearchService(
        INameEntryRepository namesRepository,
        IEnglishTextSearch<NameEntry> englishSearch,
        IOptions<EnglishSearchSettings<NameEntry>> settings) : SearchService<NameEntry>(namesRepository)
    {
        /// <summary>
        /// Return number of published names
        /// </summary>
        /// <returns></returns>
        public async Task<SearchMetadataDto> GetNamesMetadata()
        {
            return new SearchMetadataDto { TotalPublishedNames = await GetTotalEntriesPublished() };
        }

        /// <summary>
        /// An exact title match alone, or else the matches ordered by <see cref="SearchResultMerger"/>.
        /// </summary>
        public async Task<IReadOnlyList<NameEntry>> Search(string searchTerm)
        {
            var exactFound = await EntryRepository.FindByTitleAndState(searchTerm, State.PUBLISHED);
            if (exactFound != null)
            {
                return [exactFound];
            }

            var startingWith = await EntryRepository.FindByTitleStartingWithAndState(searchTerm, State.PUBLISHED);
            var containing = startingWith.Count == 0 ? await FindContaining(searchTerm) : [];
            var english = await englishSearch.SearchPublishedAsync(searchTerm);
            return SearchResultMerger.Merge(startingWith, english, containing, settings.Value.MaxResults);
        }

        private async Task<HashSet<NameEntry>> FindContaining(string searchTerm)
        {
            var found = await EntryRepository.FindEntryByTitleContainingAndState(searchTerm, State.PUBLISHED);
            found.UnionWith(await EntryRepository.FindEntryByVariantsContainingAndState(searchTerm, State.PUBLISHED));
            return found;
        }
    }
}
