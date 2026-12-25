using Api.Configuration;
using Api.Utilities;
using Application.Mappers;
using Application.Mappers.Words;
using Application.Services.Words;
using Microsoft.Extensions.Options;
using Core.Dto.Request;
using Core.Dto.Response;
using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using Words.Core.Dto.Request;
using Words.Core.Dto.Response;
using Words.Core.Entities;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Enums;

namespace Api.Controllers.Words
{
    [Route("api/v1/[controller]")]
    [ApiController]
    [Authorize(Policy = "AdminAndLexicographers")]
    public class WordsController(WordEntryService entryService, IValidator<WordDto> createWordValidator, IValidator<MediaLinkDto> mediaLinkValidator, IOptions<WordsConfig> wordsConfig, GeoLocationsService geoLocationsService, IBackgroundJobClientV2 backgroundJobs, NewWordsService newWordsService) : ControllerBase
    {
        private const int DefaultPage = 1;
        private const int DefaultListCount = 50;
        private readonly int _maxListCount = wordsConfig.Value.MaxListCount;

        /// <summary>
        /// Create a new Word entry. Updates are not possible through this endpoint.
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(string), (int)HttpStatusCode.Created)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        public async Task<IActionResult> Post([FromBody] CreateWordDto request)
        {
            var result = await createWordValidator.ValidateAsync(request);
            if (!result.IsValid)
            {
                result.AddToModelState(ModelState);
                return BadRequest(ModelState);
            }
            else
            {
                if (request.State.HasValue && request.State != State.NEW)
                {
                    return BadRequest("Invalid State: A new entry needs to have the NEW state");
                }

                await entryService.Create(request.MapToEntity());
                EnqueueThumbnails(request.MediaLinks);
                return StatusCode((int)HttpStatusCode.Created, "Word successfully added");
            }
        }

        /// <summary>
        /// Fetch metadata about all words in the system.
        /// </summary>
        [HttpGet("meta")]
        [ProducesResponseType(typeof(WordsMetadataDto), (int)HttpStatusCode.OK)]
        [AllowAnonymous]
        public async Task<IActionResult> GetMetaData()
        {
            var metaData = await entryService.GetMetadata();
            var newWords = await newWordsService.GetCounts(DateTime.UtcNow);
            return Ok(new WordsMetadataDto(
                metaData.TotalEntries,
                metaData.TotalNewEntries,
                metaData.TotalModifiedEntries,
                metaData.TotalPublishedEntries,
                metaData.TotalUnpublishedEntries,
                newWords.Today,
                newWords.ThisWeek
            ));
        }

        /// <summary>
        /// List all words based on different filtering parameters.
        /// </summary>
        [HttpGet]
        [ProducesResponseType(typeof(WordEntryDto[]), (int)HttpStatusCode.OK)]
        [ProducesResponseType(typeof(WordEntryMiniDto[]), (int)HttpStatusCode.OK)]
        [AllowAnonymous]
        public async Task<IActionResult> GetAllWords(
            [FromQuery] int? page,
            [FromQuery] int? count,
            [FromQuery] bool? all,
            [FromQuery] string? submittedBy,
            [FromQuery] string? lastUpdatedBy,
            [FromQuery] string? orderBy,
            [FromQuery] State[]? state)
        {
            if (AnonymousFilterGuard.IsBlocked(User, submittedBy, lastUpdatedBy))
            {
                return Unauthorized();
            }

            if (DeniedSoftDeletedWords(state) is { } denied)
            {
                return denied;
            }

            if (!string.IsNullOrWhiteSpace(orderBy)
                && !string.Equals(orderBy, "createdAt", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(orderBy, "updatedAt", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("orderBy must be either createdAt or updatedAt.");
            }

            IEnumerable<WordEntry> words;
            if (all.HasValue && all.Value)
            {
                words = await entryService.GetAllWordsAsync(state, submittedBy, lastUpdatedBy, orderBy);
                return Ok(words.MapToDtoCollectionMini());
            }

            page ??= DefaultPage;
            count = Math.Min(count ?? DefaultListCount, _maxListCount);
            words = await entryService.ListWordsAsync(page.Value, count.Value, state, submittedBy, lastUpdatedBy, orderBy);
            return Ok(words.MapToDtoCollection());
        }

        [HttpGet("count")]
        [ProducesResponseType(typeof(object), (int)HttpStatusCode.OK)]
        [AllowAnonymous]
        public async Task<IActionResult> CountWords(
            [FromQuery] string? submittedBy,
            [FromQuery] string? lastUpdatedBy,
            [FromQuery] State[]? state)
        {
            if (AnonymousFilterGuard.IsBlocked(User, submittedBy, lastUpdatedBy))
            {
                return Unauthorized();
            }

            if (DeniedSoftDeletedWords(state) is { } denied)
            {
                return denied;
            }

            var totalCount = await entryService.CountWordsAsync(state, submittedBy, lastUpdatedBy);
            return Ok(new { totalCount });
        }

        /// <summary>
        /// Fetch a single word.
        /// </summary>
        [HttpGet("{word}")]
        [ProducesResponseType(typeof(WordEntryDto), (int)HttpStatusCode.OK)]
        [AllowAnonymous]
        public async Task<IActionResult> GetWord([FromRoute] string word)
        {
            var wordEntry = await entryService.LoadEntry(word);

            // Soft-deleted words are visible to admins only.
            if (wordEntry == null || (wordEntry.State == State.DELETED && !IsAdmin))
            {
                string errorMsg = $"{word} not found in the database";
                return NotFound(errorMsg);
            }

            var wordToReturn = wordEntry.Modified ?? wordEntry;
            wordToReturn.State = wordEntry.State;
            wordToReturn.CreatedAt = wordEntry.CreatedAt;
            wordToReturn.UpdatedAt = wordEntry.UpdatedAt;
            // Creation details and the audit trail live on the root entry, not on the staged version.
            wordToReturn.CreatedBy = wordEntry.CreatedBy;
            wordToReturn.UpdatedBy = wordEntry.UpdatedBy;
            wordToReturn.CreatedFieldsCount = wordEntry.CreatedFieldsCount;
            wordToReturn.Publishers = wordEntry.Publishers;
            wordToReturn.Modifiers = wordEntry.Modifiers;
            wordToReturn.Unpublishers = wordEntry.Unpublishers;
            wordToReturn.SoftDeletion = wordEntry.SoftDeletion;

            var wordDto = wordToReturn.MapToDto();
            wordDto.GeoLocation = GeoLocationHider.Apply(wordDto.GeoLocation, await geoLocationsService.GetAll());
            wordDto.Key = wordEntry.Title;
            return Ok(wordDto);
        }

        /// <summary>
        /// Updates a word entry.
        /// </summary>
        [HttpPut("{word}")]
        public async Task<IActionResult> UpdateWord(string word, [FromBody] UpdateWordDto updated)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            // Updates skip the full word validator, but media links must still match their source.
            // A null entry is rejected: the mapper can't map it, so skipping it would crash later.
            var links = updated.MediaLinks ?? [];
            for (var i = 0; i < links.Length; i++)
            {
                if (links[i] is null)
                {
                    ModelState.AddModelError($"MediaLinks[{i}]", "Enter a media link.");
                    continue;
                }
                foreach (var error in (await mediaLinkValidator.ValidateAsync(links[i])).Errors)
                {
                    ModelState.AddModelError($"MediaLinks[{i}]", error.ErrorMessage);
                }
            }
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var oldWordEntry = await entryService.LoadEntry(word);

            if (oldWordEntry == null || (oldWordEntry.State == State.DELETED && !IsAdmin))
            {
                return NotFound($"{word} not in database");
            }

            _ = await entryService.Update(oldWordEntry, updated.MapToEntity(), User?.Identity?.Name);
            EnqueueThumbnails(updated.MediaLinks);
            return Ok(new { Message = "Word successfully updated" });
        }

        // Links normally get their thumbnail when the dashboard inspects them; this covers links saved any other way.
        private void EnqueueThumbnails(IEnumerable<MediaLinkDto?>? links)
        {
            foreach (var link in links ?? [])
            {
                if (link is null || string.IsNullOrWhiteSpace(link.Link)) continue;
                backgroundJobs.Enqueue<MediaThumbnailService>(s => s.EnsureInBackgroundAsync(link.Link, link.Type));
            }
        }

        /// <summary>
        /// Soft-deletes a word: renames it to "{word}-Deleted" (or "-Deleted-2", ...), moves it to the DELETED state
        /// and records the comment. The word's data is kept; only admins can see it afterwards.
        /// </summary>
        [HttpPost("{word}/soft-delete")]
        [Authorize(Policy = "AdminAndProLexicographers")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.BadRequest)]
        [ProducesResponseType((int)HttpStatusCode.NotFound)]
        public async Task<IActionResult> SoftDeleteWord(string word, [FromBody] SoftDeleteWordDto request)
        {
            var wordEntry = await entryService.LoadEntry(word);
            if (wordEntry == null)
            {
                return NotFound($"{word} not found in the system so cannot be deleted");
            }

            var deleted = await entryService.SoftDelete(wordEntry, request.Comment, User!.Identity!.Name!);
            return Ok(new { Message = $"{word} soft-deleted as {deleted!.Title}", deleted.Title });
        }

        /// <summary>
        /// Soft-deleted words for admins to review, most recently deleted first.
        /// </summary>
        [HttpGet("soft-deleted")]
        [Authorize(Policy = "AdminOnly")]
        [ProducesResponseType(typeof(object), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> GetSoftDeletedWords(
            [FromQuery] bool dismissed = false,
            [FromQuery] int? page = null,
            [FromQuery] int? count = null)
        {
            var pageNumber = page ?? DefaultPage;
            var pageSize = Math.Min(count ?? DefaultListCount, _maxListCount);
            var words = await entryService.ListSoftDeletedAsync(dismissed, pageNumber, pageSize);
            var totalCount = await entryService.CountSoftDeletedAsync(dismissed);
            return Ok(new { Words = words.MapToDtoCollection(), TotalCount = totalCount });
        }

        /// <summary>
        /// Marks a soft-deleted word as reviewed: it stays deleted and hidden but leaves the review list.
        /// </summary>
        [HttpPost("{word}/dismiss")]
        [Authorize(Policy = "AdminOnly")]
        [ProducesResponseType((int)HttpStatusCode.OK)]
        [ProducesResponseType((int)HttpStatusCode.NotFound)]
        public async Task<IActionResult> DismissSoftDeletedWord(string word)
        {
            var wordEntry = await entryService.LoadEntry(word);
            if (wordEntry == null || wordEntry.State != State.DELETED)
            {
                return NotFound($"{word} is not a soft-deleted word");
            }

            await entryService.Dismiss(wordEntry, User!.Identity!.Name!);
            return Ok(new { Message = $"{word} dismissed" });
        }

        private bool IsAdmin => User.IsInRole(Role.ADMIN.ToString());

        /// <summary>
        /// Listing by the DELETED state is for admins only: 401 for anonymous callers, 403 for other users.
        /// </summary>
        private IActionResult? DeniedSoftDeletedWords(State[]? states)
        {
            if (states == null || !states.Contains(State.DELETED) || IsAdmin)
            {
                return null;
            }
            return User.Identity?.IsAuthenticated == true ? Forbid() : Unauthorized();
        }

        [HttpDelete("{word}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DeleteWord(string word)
        {
            var wordEntry = await entryService.LoadEntry(word);
            if (wordEntry == null)
            {
                return NotFound($"{word} not found in the system so cannot be deleted");
            }

            await entryService.Delete(word);
            return Ok(new { Message = $"{word} Deleted" });
        }

        [HttpDelete("batch")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DeleteWordsBatch(string[] words)
        {
            var foundWords = (await entryService.LoadEntries(words))?.Select(f => f.Title)?.ToArray();

            if (foundWords is null || foundWords.Length == 0)
            {
                return BadRequest("No deletion as none of the words were found in the database");
            }

            var notFoundWords = words.Where(d => !foundWords.Contains(d)).ToList();

            await entryService.DeleteEntriesBatch(foundWords);

            string responseMessage = string.Join(", ", foundWords) + " deleted";
            if (notFoundWords.Count > 0)
            {
                responseMessage += Environment.NewLine + string.Join(", ", notFoundWords) + " not deleted as they were not found in the database";
            }

            return Ok(new { Message = responseMessage });
        }
    }
}
