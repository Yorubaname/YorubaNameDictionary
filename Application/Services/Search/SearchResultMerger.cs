using YorubaOrganization.Core.Entities;

namespace Application.Services.Search
{
    public static class SearchResultMerger
    {
        /// <summary>Yoruba matches first, then the English matches not already listed, up to <paramref name="max"/>.</summary>
        public static List<TEntry> Merge<TEntry>(IEnumerable<TEntry> yoruba, IEnumerable<TEntry> english, int max)
            where TEntry : BaseEntity =>
            [.. yoruba.Concat(english).DistinctBy(entry => entry.Id).Take(max)];
    }
}
