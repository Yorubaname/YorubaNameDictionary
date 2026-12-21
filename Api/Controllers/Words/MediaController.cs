using Application.Services.Words;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using Words.Core.Dto.Request;
using Words.Core.Dto.Response;
using Words.Core.Repositories;
using Words.Core.Utilities;
using YorubaOrganization.Core.Enums;

namespace Api.Controllers.Words
{
    [Route("api/v1/words/media")]
    [ApiController]
    [Authorize(Policy = "AdminAndLexicographers")]
    public class MediaController(MediaThumbnailService thumbnails) : ControllerBase
    {
        /// <summary>
        /// Inspects a media link as it is typed: detected source, whether it is locked, any error, and how it renders.
        /// For a valid link it also fetches and stores the link's thumbnail, and says whether one was found.
        /// </summary>
        [HttpPost("inspect")]
        [ProducesResponseType(typeof(InspectMediaLinkResponse), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> Inspect([FromBody] InspectMediaLinkRequest request, CancellationToken cancellationToken)
        {
            var inspection = MediaLinkInspector.Inspect(request.Link, request.Type);
            var state = ThumbnailState.NotApplicable;
            if (inspection.Error is null && request.Link is not null)
            {
                state = await thumbnails.EnsureAsync(request.Link, request.Type ?? inspection.DetectedSource, cancellationToken);
            }
            var thumbnailId = state == ThumbnailState.Found ? MediaThumbnailKey.For(request.Link!) : null;
            return Ok(new InspectMediaLinkResponse(
                inspection.DetectedSource, inspection.SourceLocked, inspection.SuggestedSource, inspection.Error, inspection.Render,
                ThumbnailText(state), thumbnailId));
        }

        /// <summary>A stored thumbnail image. Anonymous: entry pages show it (through the dictionary website).</summary>
        [HttpGet("thumbnails/{id}")]
        [AllowAnonymous]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> GetThumbnail(string id)
        {
            var thumbnail = await thumbnails.GetFoundAsync(id);
            return thumbnail is null ? NotFound() : File(thumbnail.Data!, thumbnail.ContentType!);
        }

        /// <summary>Of the given thumbnail ids, the ones that have a stored image. Anonymous: the entry page asks.</summary>
        [HttpPost("thumbnails/status")]
        [AllowAnonymous]
        [ProducesResponseType(typeof(string[]), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> ThumbnailStatus([FromBody] string[] ids)
        {
            if (ids is null || ids.Length > 100) return BadRequest("Send at most 100 ids.");
            return Ok((await thumbnails.FoundIdsAsync(ids)).ToArray());
        }

        /// <summary>
        /// Fetches thumbnails for every saved media link that doesn't have one yet. Safe to run again.
        /// Links whose thumbnail wasn't found are retried only after a day.
        /// </summary>
        [HttpPost("thumbnails/backfill")]
        [Authorize(Policy = "AdminOnly")]
        [ProducesResponseType(typeof(MediaThumbnailBackfillResult), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> Backfill([FromServices] IWordEntryRepository words, CancellationToken cancellationToken)
        {
            var links = new List<(string, MediaType)>();
            foreach (var state in Enum.GetValues<State>())
            {
                foreach (var word in await words.FindByStateAsync(state))
                {
                    links.AddRange((word.MediaLinks ?? [])
                        .Where(l => !string.IsNullOrWhiteSpace(l?.Url))
                        .Select(l => (l.Url, l.Type)));
                }
            }
            return Ok(await thumbnails.BackfillAsync(links, cancellationToken));
        }

        private static string ThumbnailText(ThumbnailState state) => state switch
        {
            ThumbnailState.Found => "found",
            ThumbnailState.NotFound => "notFound",
            _ => "notApplicable",
        };
    }
}
