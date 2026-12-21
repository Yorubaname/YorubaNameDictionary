using Microsoft.Extensions.Logging;
using Words.Core.Entities;
using Words.Core.Repositories;
using Words.Core.Utilities;
using YorubaOrganization.Core.Enums;

namespace Application.Services.Words
{
    /// <summary>What a media link's preview shows: its stored thumbnail, a placeholder, or a local icon.</summary>
    public enum ThumbnailState { Found, NotFound, NotApplicable }

    public record MediaThumbnailBackfillResult(int Links, int Found, int NotFound, int NotApplicable);

    public class MediaThumbnailService(
        IMediaThumbnailRepository repository,
        IMediaThumbnailFetcher fetcher,
        ILogger<MediaThumbnailService> logger)
    {
        /// <summary>A link whose thumbnail wasn't found is tried again after this long, if it is checked again.</summary>
        public static readonly TimeSpan RetryNotFoundAfter = TimeSpan.FromDays(1);

        /// <summary>Makes sure a link has a stored thumbnail record, fetching it if needed. Never throws for fetch failures.</summary>
        public async Task<ThumbnailState> EnsureAsync(string link, MediaType? type, CancellationToken cancellationToken = default)
        {
            var plan = MediaThumbnailPlan.For(link, type);
            if (plan.Kind == ThumbnailSourceKind.NotApplicable) return ThumbnailState.NotApplicable;

            var id = MediaThumbnailKey.For(link);
            var existing = await repository.GetInfoAsync(id);
            if (existing?.Status == MediaThumbnailStatus.Found) return ThumbnailState.Found;
            if (existing is not null && DateTime.UtcNow - existing.FetchedAt < RetryNotFoundAfter) return ThumbnailState.NotFound;

            var fetched = plan.Kind == ThumbnailSourceKind.Unavailable ? null : await fetcher.FetchAsync(plan, cancellationToken);
            await repository.SaveAsync(new MediaThumbnail
            {
                Id = id,
                Link = link.Trim(),
                Status = fetched is null ? MediaThumbnailStatus.NotFound : MediaThumbnailStatus.Found,
                ContentType = fetched?.ContentType,
                Data = fetched?.Data,
                FetchedAt = DateTime.UtcNow,
            });
            logger.LogInformation("MediaThumbnail.Stored id={Id} found={Found}", id, fetched is not null);
            return fetched is null ? ThumbnailState.NotFound : ThumbnailState.Found;
        }

        /// <summary>For Hangfire: runs <see cref="EnsureAsync"/> after a word is saved.</summary>
        public Task EnsureInBackgroundAsync(string link, MediaType? type) => EnsureAsync(link, type);

        public async Task<MediaThumbnail?> GetFoundAsync(string id)
        {
            if (!MediaThumbnailKey.IsValid(id)) return null;
            var thumbnail = await repository.GetAsync(id);
            return thumbnail is { Status: MediaThumbnailStatus.Found, Data: not null, ContentType: not null } ? thumbnail : null;
        }

        /// <summary>Thumbnail ids that have a stored image, out of the given ids.</summary>
        public async Task<HashSet<string>> FoundIdsAsync(IEnumerable<string> ids)
        {
            var valid = ids.Where(MediaThumbnailKey.IsValid).ToList();
            if (valid.Count == 0) return [];
            var infos = await repository.GetInfosAsync(valid);
            return infos.Where(i => i.Status == MediaThumbnailStatus.Found).Select(i => i.Id).ToHashSet();
        }

        public async Task<MediaThumbnailBackfillResult> BackfillAsync(IEnumerable<(string Link, MediaType Type)> links, CancellationToken cancellationToken = default)
        {
            int total = 0, found = 0, notFound = 0, notApplicable = 0;
            foreach (var (link, type) in links.DistinctBy(l => l.Link.Trim()))
            {
                cancellationToken.ThrowIfCancellationRequested();
                total++;
                switch (await EnsureAsync(link, type, cancellationToken))
                {
                    case ThumbnailState.Found: found++; break;
                    case ThumbnailState.NotFound: notFound++; break;
                    default: notApplicable++; break;
                }
            }
            return new MediaThumbnailBackfillResult(total, found, notFound, notApplicable);
        }
    }
}
