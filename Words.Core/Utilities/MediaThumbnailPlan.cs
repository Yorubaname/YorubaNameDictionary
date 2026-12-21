using YorubaOrganization.Core.Enums;

namespace Words.Core.Utilities
{
    public enum ThumbnailSourceKind
    {
        /// <summary>The page shows a local icon (audio, video file, other link, or a link that doesn't pass inspection).</summary>
        NotApplicable,
        /// <summary>A platform with no thumbnail we can fetch (Instagram, Facebook and X without a Meta app): local placeholder.</summary>
        Unavailable,
        /// <summary>Download <see cref="MediaThumbnailPlan.Url"/> as the image.</summary>
        DirectImage,
        /// <summary>Read thumbnail_url from the oEmbed JSON at <see cref="MediaThumbnailPlan.Url"/>, then download it.</summary>
        OEmbed,
    }

    public record MediaThumbnailPlan(ThumbnailSourceKind Kind, string? Url)
    {
        /// <summary>Decides where a link's thumbnail comes from. Pure: no I/O.</summary>
        public static MediaThumbnailPlan For(string? link, MediaType? type)
        {
            var inspection = MediaLinkInspector.Inspect(link, type);
            var render = inspection.Render;
            if (inspection.Error is not null || render is null)
                return new(ThumbnailSourceKind.NotApplicable, null);

            switch (inspection.DetectedSource)
            {
                case MediaType.YOUTUBE:
                    // The embed address ends with the 11-character video id.
                    var id = render.Url[(render.Url.LastIndexOf('/') + 1)..];
                    return new(ThumbnailSourceKind.DirectImage, $"https://i.ytimg.com/vi/{id}/hqdefault.jpg");
                case MediaType.TIKTOK:
                    return new(ThumbnailSourceKind.OEmbed, $"https://www.tiktok.com/oembed?url={Uri.EscapeDataString(link!.Trim())}");
                case MediaType.INSTAGRAM:
                case MediaType.FACEBOOK:
                case MediaType.X:
                    return new(ThumbnailSourceKind.Unavailable, null);
            }

            return render.Kind == MediaRenderKind.Image
                ? new(ThumbnailSourceKind.DirectImage, render.Url)
                : new(ThumbnailSourceKind.NotApplicable, null);
        }
    }
}
