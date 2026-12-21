using Words.Core.Utilities;
using YorubaOrganization.Core.Enums;

namespace Words.Core.Dto.Response
{
    /// <param name="Thumbnail">"found", "notFound" (the entry shows a placeholder) or "notApplicable" (the entry shows an icon).</param>
    /// <param name="ThumbnailId">Set when Thumbnail is "found": GET api/v1/words/media/thumbnails/{id}.</param>
    public record InspectMediaLinkResponse(
        MediaType? DetectedSource,
        bool SourceLocked,
        MediaType? SuggestedSource,
        string? Error,
        MediaRender? Render,
        string Thumbnail,
        string? ThumbnailId);
}
