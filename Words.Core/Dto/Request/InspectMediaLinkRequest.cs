using YorubaOrganization.Core.Enums;

namespace Words.Core.Dto.Request
{
    public record InspectMediaLinkRequest(string? Link, MediaType? Type);
}
