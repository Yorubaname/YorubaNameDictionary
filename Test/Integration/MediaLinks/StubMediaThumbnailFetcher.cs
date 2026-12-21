using System.Threading;
using System.Threading.Tasks;
using Words.Core.Repositories;
using Words.Core.Utilities;

namespace Test
{
    /// <summary>
    /// Stands in for the real fetcher in integration tests: addresses containing "found" or YouTube stills
    /// return a small PNG; everything else has no thumbnail.
    /// </summary>
    public class StubMediaThumbnailFetcher : IMediaThumbnailFetcher
    {
        public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

        public Task<FetchedThumbnail?> FetchAsync(MediaThumbnailPlan plan, CancellationToken cancellationToken = default) =>
            Task.FromResult(plan.Url is { } url && (url.Contains("found") && !url.Contains("notfound") || url.StartsWith("https://i.ytimg.com/"))
                ? new FetchedThumbnail("image/png", Png)
                : null);
    }
}
