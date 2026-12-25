using System.Net;
using Application.Services.Words;
using Microsoft.AspNetCore.Mvc;
using Words.Core.Dto.Response;

namespace Api.Controllers.Words
{
    [Route("api/v1/words/word-of-the-day")]
    [ApiController]
    public class WordOfTheDayController(WordOfTheDayService wordOfTheDayService) : ControllerBase
    {
        /// <summary>
        /// Today's word, on Lagos time. No content when no published word has a reviewed definition.
        /// </summary>
        [HttpGet]
        [ProducesResponseType(typeof(WordOfTheDayDto), (int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.NoContent)]
        public async Task<IActionResult> Get()
        {
            var word = await wordOfTheDayService.GetToday();
            return word == null ? NoContent() : Ok(word);
        }
    }
}
