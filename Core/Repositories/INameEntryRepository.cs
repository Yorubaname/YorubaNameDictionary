using Core.Entities;
using YorubaOrganization.Core.Repositories;

namespace Core.Repositories
{
    public interface INameEntryRepository : IDictionaryEntryRepository<NameEntry>
    {
        Task<List<NameEntry>> GetPublishedWithEtymologyPageAsync(int page, int count);
    }
}
