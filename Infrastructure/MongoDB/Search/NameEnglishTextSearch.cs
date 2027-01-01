using Application.Services.Search;
using Core.Entities;
using Microsoft.Extensions.Options;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Infrastructure.MongoDB.Search
{
    public sealed class NameEnglishTextSearch(
        IMongoDatabaseFactory databaseFactory,
        ITenantProvider tenantProvider,
        IOptions<EnglishSearchSettings<NameEntry>> settings)
        : MongoEnglishTextSearch<NameEntry>(databaseFactory, tenantProvider, settings, "NameEntries", "IX_NameEntries_EnglishText_v1",
        [
            ("Meaning", 10),
            ("ExtendedMeaning", 5),
            ("Etymology.Meaning", 1)
        ]);
}
