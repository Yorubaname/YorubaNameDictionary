using Application.Exceptions;
using Application.Services.MultiLanguage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Words.Core.Dto.Request;
using Words.Core.Dto.Response;
using Words.Core.Entities;
using Words.Website.Pages.Shared;
using Words.Website.Resources;
using Words.Website.Services;
using YorubaOrganization.Core.Dto.Request;
using YorubaOrganization.Core.Dto.Response;

namespace Words.Website.Pages
{
    public class SubmitWordModel(
        IStringLocalizer<Messages> localizer,
        ILanguageService languageService,
        ApiService apiService,
        ILogger<SubmitWordModel> logger) : BasePageModel(localizer, languageService)
    {
        private readonly ApiService _apiService = apiService;

        [BindProperty(SupportsGet = true)]
        [FromQuery(Name = "missing")]
        public string? MissingWord { get; set; }

        [BindProperty(SupportsGet = true)]
        [FromQuery(Name = "meaning")]
        public string? SuggestedMeaning { get; set; }

        // Personal data: carried across the redirect in TempData, never in the page address,
        // which ends up in analytics, server logs and browser history.
        [TempData]
        public string? SuggestedEmail { get; set; }

        [BindProperty(SupportsGet = true)]
        [FromQuery(Name = "pos")]
        public int? SuggestedPartOfSpeech { get; set; }

        [BindProperty(SupportsGet = true)]
        [FromQuery(Name = "geo")]
        public string[] SuggestedGeoLocation { get; set; } = [];

        public GeoLocationDto[] GeoLocations { get; private set; } = [];

        [TempData]
        public string? SuccessMessage { get; set; }

        [TempData]
        public string? ErrorMessage { get; set; }

        public async Task OnGet()
        {
            GeoLocations = await _apiService.GetGeoLocations() ?? [];
        }

        public async Task<IActionResult> OnPost(
            string word,
            string suggestedMeaning,
            string? suggestedEmail,
            int partOfSpeech,
            string[] suggestedGeoLocation)
        {
            if (!ModelState.IsValid)
            {
                ErrorMessage = _localizer["submit.error-required"];
                return RedirectToRefilledForm();
            }

            if (!Enum.IsDefined(typeof(PartOfSpeech), partOfSpeech))
            {
                ErrorMessage = _localizer["submit.error-part-of-speech"];
                return RedirectToRefilledForm();
            }

            try
            {
                var dto = new CreateWordDto
                {
                    Word = word,
                    SubmittedBy = string.IsNullOrWhiteSpace(suggestedEmail) ? "Anonymous" : suggestedEmail,
                    PartOfSpeech = (PartOfSpeech)partOfSpeech,
                };

                if (!string.IsNullOrWhiteSpace(suggestedMeaning))
                {
                    dto.Definitions.Add(new DefinitionDto(suggestedMeaning, null, [], DateTime.UtcNow));
                }

                foreach (var geo in suggestedGeoLocation ?? [])
                {
                    var parts = geo.Split('.', 2);
                    var place = parts.Length > 1 ? parts[1] : geo;
                    var region = parts.Length > 0 ? parts[0] : geo;
                    dto.GeoLocation.Add(new CreateGeoLocationDto(place, region));
                }

                await _apiService.SuggestWordAsync(dto);
                SuccessMessage = _localizer["submit.success"];
                return RedirectToPage();
            }
            catch (WordAlreadyExistsException)
            {
                ErrorMessage = _localizer["submit.error-duplicate", word];
                return RedirectToRefilledForm();
            }
            catch(Exception ex)
            {
                ErrorMessage = _localizer["submit.error-generic"];
                logger.LogError(ex, "Submitting word {Word} failed", word);
                return RedirectToRefilledForm();
            }

            RedirectToPageResult RedirectToRefilledForm()
            {
                SuggestedEmail = suggestedEmail;
                return RedirectToPage(new
                {
                    missing = word,
                    meaning = suggestedMeaning,
                    pos = partOfSpeech,
                    geo = suggestedGeoLocation
                });
            }
        }
    }
}
