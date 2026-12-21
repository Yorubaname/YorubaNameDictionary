using Words.Core.Dto.Response;
using Words.Core.Utilities;
using YorubaOrganization.Core.Enums;

namespace Words.Website.Pages.Shared
{
    /// <summary>One media link as a same-size tile in the entry page's sidebar (YDICT-114).</summary>
    /// <param name="Kind">iframe, image, audio, video or link (lowercase <see cref="MediaRenderKind"/>).</param>
    /// <param name="Src">What the popup loads: the embed address, or the image/audio/video address.</param>
    /// <param name="OpenUrl">The link as the editor entered it.</param>
    /// <param name="ProviderKey">youtube, tiktok, instagram, facebook or x for platform embeds (consent is per provider); otherwise null.</param>
    /// <param name="ThumbnailUrl">Our own address for the stored thumbnail, or null to show a placeholder.</param>
    public record MediaTile(
        string Kind,
        string Src,
        string OpenUrl,
        string? Platform,
        string? ProviderKey,
        string Shape,
        string? Caption,
        string? ThumbnailUrl,
        bool IsVideo)
    {
        public const string ThumbnailPath = "/api/v1/words/media/thumbnails/";

        public static List<(MediaTile Tile, string? ThumbnailId)> FromLinks(IEnumerable<MediaLinkDto>? links)
        {
            var tiles = new List<(MediaTile, string?)>();
            foreach (var link in links ?? [])
            {
                if (link is null || string.IsNullOrWhiteSpace(link.Link)) continue;
                var inspection = MediaLinkInspector.Inspect(link.Link, link.Type);
                var render = inspection.Render;
                if (render is null) continue;

                var plan = MediaThumbnailPlan.For(link.Link, link.Type);
                var thumbnailId = plan.Kind is ThumbnailSourceKind.DirectImage or ThumbnailSourceKind.OEmbed
                    ? MediaThumbnailKey.For(link.Link)
                    : null;
                var caption = string.IsNullOrWhiteSpace(link.Caption) ? null : link.Caption.Trim();
                var providerKey = render.Kind == MediaRenderKind.Iframe ? inspection.DetectedSource?.ToString().ToLowerInvariant() : null;
                // YouTube, TikTok and Facebook videos are played; Instagram, X and Facebook posts are viewed.
                var isVideo = render.Kind == MediaRenderKind.Video
                    || render.Platform is "YouTube" or "TikTok"
                    || (render.Platform == "Facebook" && render.Url.Contains("/plugins/video.php", StringComparison.Ordinal));

                tiles.Add((new MediaTile(
                    render.Kind.ToString().ToLowerInvariant(),
                    render.Url,
                    link.Link.Trim(),
                    render.Platform,
                    providerKey,
                    render.Shape.ToString().ToLowerInvariant(),
                    caption,
                    null,
                    isVideo), thumbnailId));
            }
            return tiles;
        }
    }

    public record RightSidebarModel(string[] MostPopular, IReadOnlyList<MediaTile> Media);
}
