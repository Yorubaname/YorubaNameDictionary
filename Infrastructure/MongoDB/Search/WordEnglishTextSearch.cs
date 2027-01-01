using Application.Services.Search;
using Microsoft.Extensions.Options;
using Words.Core.Entities;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Infrastructure.MongoDB.Search
{
    public sealed class WordEnglishTextSearch(
        IMongoDatabaseFactory databaseFactory,
        ITenantProvider tenantProvider,
        IOptions<EnglishSearchSettings<WordEntry>> settings)
        : MongoEnglishTextSearch<WordEntry>(databaseFactory, tenantProvider, settings, "Words", "IX_Words_EnglishText_v1",
        [
            ("Definitions.EnglishTranslation", 10),
            ("Etymology.Meaning", 5),
            ("Definitions.Examples.EnglishTranslation", 1)
        ]);
}
