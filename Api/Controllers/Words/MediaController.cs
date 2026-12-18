using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using Words.Core.Dto.Request;
using Words.Core.Utilities;

namespace Api.Controllers.Words
{
    [Route("api/v1/words/media")]
    [ApiController]
    [Authorize(Policy = "AdminAndLexicographers")]
    public class MediaController : ControllerBase
    {
        /// <summary>
        /// Inspects a media link as it is typed: detected source, whether it is locked, any error, and how it renders.
        /// </summary>
        [HttpPost("inspect")]
        [ProducesResponseType(typeof(MediaLinkInspection), (int)HttpStatusCode.OK)]
        public IActionResult Inspect([FromBody] InspectMediaLinkRequest request) =>
            Ok(MediaLinkInspector.Inspect(request.Link, request.Type));
    }
}
