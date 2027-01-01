using Microsoft.Extensions.DependencyInjection;
using Application.Services.Search;
using Infrastructure.MongoDB.Search;
using YorubaOrganization.Core.Repositories;
using YorubaOrganization.Infrastructure;
using Microsoft.Extensions.Configuration;
using YorubaOrganization.Infrastructure.Repositories;
using Core.Entities;
using Infrastructure.MongoDB.Repositories.Names;
using Infrastructure.MongoDB.Repositories.Words;
using Infrastructure.MongoDB.Repositories;
using Words.Core.Entities;
using Words.Core.Repositories;
using Core.Repositories;

namespace Infrastructure.MongoDB
{
    public static class DependencyInjection
    {
        public static void InitializeDatabase(this IServiceCollection services, IConfiguration configuration)
        {
            services
                .Configure<MongoDBConnections>(configuration.GetSection("MongoDB"))
                .AddSingleton<IMongoDatabaseFactory, MongoDatabaseFactory>()
                .AddScoped<INameEntryRepository, NameEntryRepository>()
                .AddScoped<IGeoLocationsRepository, GeoLocationsRepository>()
                .AddScoped<IEntryFeedbackRepository<NameEntry>, NameEntryFeedbackRepository>()
                .AddScoped<ISuggestedNameRepository, SuggestedNameRepository>()
                .AddScoped<IUserRepository, UserRepository>()
                .AddScoped<IEtymologyRepository, NameEtymologyRepository>(); // TODO YDict: Figure out how this would work for the dictionary.

            services
                .Configure<EnglishSearchSettings<NameEntry>>(configuration.GetSection("Names:Search"))
                .Configure<EnglishSearchSettings<WordEntry>>(configuration.GetSection("Words:Search"))
                .AddScoped<IEnglishTextSearch<NameEntry>, NameEnglishTextSearch>()
                .AddScoped<IEnglishTextSearch<WordEntry>, WordEnglishTextSearch>();

            services
                .AddScoped<IWordEntryRepository, WordRepository>()
                .AddScoped<IEntryFeedbackRepository<WordEntry>, WordFeedbackRepository>()
                .AddScoped<IMediaThumbnailRepository, MediaThumbnailRepository>()
                .AddScoped<IWordOfTheDayRepository, WordOfTheDayRepository>();
            // I decided to use the same Users table for the Names repository and the Words repository.
            // I also decided to use the same GeoLocationsRepository
        }
    }
}
