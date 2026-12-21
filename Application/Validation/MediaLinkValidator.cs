using FluentValidation;
using Words.Core.Dto.Response;
using Words.Core.Utilities;

namespace Application.Validation
{
    /// <summary>
    /// A media link's source must match its link. Known platforms are detected from the link and must be
    /// chosen as such; other links need a source an editor can choose. Legacy sources can't be saved.
    /// </summary>
    public class MediaLinkValidator : AbstractValidator<MediaLinkDto>
    {
        public MediaLinkValidator()
        {
            RuleFor(x => x).Custom((dto, context) =>
            {
                var inspection = MediaLinkInspector.Inspect(dto.Link, dto.Type);

                // The inspector's error is the authority; it is reported alone so each link gets one message.
                if (inspection.Error is not null)
                {
                    context.AddFailure(inspection.Error);
                    return;
                }

                if (inspection.DetectedSource is { } detected)
                {
                    if (dto.Type != detected)
                    {
                        var name = MediaLinkInspector.DisplayName(detected);
                        context.AddFailure($"This link is from {name}, so the source must be {name}.");
                    }
                }
                else if (!MediaLinkInspector.ChoosableSources.Contains(dto.Type))
                {
                    context.AddFailure("Choose a source for this link.");
                }
            });
        }
    }
}
