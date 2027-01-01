using Words.Core.Entities;
using Words.Core.Dto.Response;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Repositories;

namespace Words.Core.Repositories
{
    public interface IWordEntryRepository : IDictionaryEntryRepository<WordEntry>
    {
        Task<HashSet<WordEntry>> FindEntryByDefinitionsContentContainingAndStateAsync(string title, State state);
        Task<List<WordEntry>> GetPublishedWithEtymologyPageAsync(int page, int count);
        Task<IDictionary<string, string[]>> GetEnglishDefinitionsOfAsync(IEnumerable<string> words);
        Task<IDictionary<string, string>> AddEnglishDefinitionsAsync(IDictionary<string, string> definitionsByWord, string? currentUser = null);
        Task<IDictionary<string, string>> AddEnglishDefinitionsAsync(IDictionary<string, string[]> definitionsByWord, string? currentUser = null);
        Task<WordDefinitionsNeedingReviewPageDto> GetWordsWithDefinitionsNeedingReviewAsync(int page, int count);
        /// <summary>
        /// When each currently published word was first published, for those first published at or after
        /// <paramref name="sinceUtc"/>. Skips words whose history shows they were on the website before publish
        /// dates were recorded (November 2026).
        /// </summary>
        Task<List<DateTime>> GetFirstPublishDatesSinceAsync(DateTime sinceUtc);
        Task<int> CountByStateAsync(State state);
        Task<List<WordEntry>> FindByStateAsync(State state);
        /// <summary>
        /// Words in any of <paramref name="states"/>; with no states, every word except soft-deleted ones.
        /// </summary>
        Task<List<WordEntry>> ListWordsAsync(int pageNumber, int pageSize, State[]? states, string? submittedBy, string? lastUpdatedBy, string? orderBy);
        Task<IEnumerable<WordEntry>> GetAllWordsAsync(State[]? states, string? submittedBy, string? lastUpdatedBy, string? orderBy);
        Task<long> CountWordsAsync(State[]? states, string? submittedBy, string? lastUpdatedBy);

        /// <summary>
        /// Soft-deleted words, most recently deleted first, either awaiting review or already dismissed.
        /// </summary>
        Task<List<WordEntry>> ListSoftDeletedAsync(bool dismissed, int pageNumber, int pageSize);
        Task<long> CountSoftDeletedAsync(bool dismissed);
        /// <summary>
        /// Published words with an English definition in which some word starts with <paramref name="start"/>, each
        /// with its shortest such definition, shortest first. Definitions that still need review don't count.
        /// </summary>
        Task<List<WordSuggestionDto>> SuggestByEnglishDefinitionAsync(string start);
        Task<WordEntry?> GetByIdAsync(string id);
        Task<WordEntry?> AcceptSuggestionAsync(string id, string? acceptedBy = null);
        Task<bool> DeleteAsync(string id);
        Task<string[]> DeleteSuggestedWordsBatchAsync(IEnumerable<string> words);
        Task<int> DeleteByStateAsync(State state);
    }
}
