using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Bson;
using MongoDB.Driver;
using Words.Core.Entities;
using Words.Core.Repositories;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Infrastructure.MongoDB.Repositories.Words
{
    /// <summary>
    /// Thumbnails belong to the dictionary only, so this always uses the YorubaWord database, whatever the
    /// request host. That also lets background jobs, which have no request, use it.
    /// </summary>
    public class MediaThumbnailRepository : IMediaThumbnailRepository
    {
        private const string CollectionName = "MediaThumbnails";
        private readonly IMongoCollection<MediaThumbnail> _collection;

        static MediaThumbnailRepository()
        {
            if (!BsonClassMap.IsClassMapRegistered(typeof(MediaThumbnail)))
            {
                BsonClassMap.RegisterClassMap<MediaThumbnail>(map =>
                {
                    map.AutoMap();
                    map.MapIdMember(t => t.Id);
                    map.MapMember(t => t.Status).SetSerializer(new EnumSerializer<MediaThumbnailStatus>(BsonType.String));
                });
            }
        }

        public MediaThumbnailRepository(IMongoDatabaseFactory databaseFactory)
        {
            _collection = databaseFactory.GetDatabaseForTenant(Tenants.YorubaWord).GetCollection<MediaThumbnail>(CollectionName);
        }

        private static readonly ProjectionDefinition<MediaThumbnail> WithoutData =
            Builders<MediaThumbnail>.Projection.Exclude(t => t.Data);

        public async Task<MediaThumbnail?> GetInfoAsync(string id) =>
            await _collection.Find(t => t.Id == id).Project<MediaThumbnail>(WithoutData).FirstOrDefaultAsync();

        public async Task<MediaThumbnail?> GetAsync(string id) =>
            await _collection.Find(t => t.Id == id).FirstOrDefaultAsync();

        public Task<List<MediaThumbnail>> GetInfosAsync(IEnumerable<string> ids) =>
            _collection.Find(Builders<MediaThumbnail>.Filter.In(t => t.Id, ids.Distinct()))
                .Project<MediaThumbnail>(WithoutData).ToListAsync();

        public Task SaveAsync(MediaThumbnail thumbnail) =>
            _collection.ReplaceOneAsync(t => t.Id == thumbnail.Id, thumbnail, new ReplaceOptions { IsUpsert = true });
    }
}
