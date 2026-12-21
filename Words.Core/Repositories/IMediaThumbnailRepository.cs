using Words.Core.Entities;

namespace Words.Core.Repositories
{
    public interface IMediaThumbnailRepository
    {
        /// <summary>The record without its image bytes, or null.</summary>
        Task<MediaThumbnail?> GetInfoAsync(string id);
        Task<MediaThumbnail?> GetAsync(string id);
        Task<List<MediaThumbnail>> GetInfosAsync(IEnumerable<string> ids);
        Task SaveAsync(MediaThumbnail thumbnail);
    }

    public record FetchedThumbnail(string ContentType, byte[] Data);

    public interface IMediaThumbnailFetcher
    {
        /// <summary>Fetches the thumbnail image at a plan's address; null when there is none or it isn't usable.</summary>
        Task<FetchedThumbnail?> FetchAsync(Utilities.MediaThumbnailPlan plan, CancellationToken cancellationToken = default);
    }
}
