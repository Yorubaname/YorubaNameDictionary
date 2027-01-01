using YorubaOrganization.Core.Entities;

namespace Application.Services.Search
{
    public static class SearchResultMerger
    {
        /// <summary>
        /// Titles starting with the search come first, then English matches, then entries that merely contain the
        /// search: "law" is in the middle of adúláwọ̀, which has nothing to do with law.
        /// </summary>
        public static List<TEntry> Merge<TEntry>(
            IEnumerable<TEntry> startingWith, IEnumerable<TEntry> english, IEnumerable<TEntry> containing, int max)
            where TEntry : BaseEntity =>
            [.. startingWith.Concat(english).Concat(containing).DistinctBy(entry => entry.Id).Take(max)];
    }
}
