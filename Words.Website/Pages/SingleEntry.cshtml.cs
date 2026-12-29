using Application.Services.MultiLanguage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using System.Web;
using Words.Core.Dto.Response;
using Words.Website.Pages.Shared;
using Words.Website.Pages.Shared.Partials;
using Words.Website.Resources;
using Words.Website.Services;
using YorubaOrganization.Application.Services;

namespace Words.Website.Pages
{
    public class SingleEntryModel(
        IStringLocalizer<Messages> localizer,
        ILanguageService languageService,
        ApiService apiService) : BasePageModel(localizer, languageService)
    {
        private readonly ApiService _apiService = apiService;

        public WordEntryDto Word { get; set; } = new();
        /// <summary>Set when there is no such word; the page then shows this instead of an entry.</summary>
        public NoMatchModel? NoMatch { get; private set; }
        public List<string> Letters { get; private set; } = [];
        public string[] MostPopular { get; set; } = [];
        public IReadOnlyList<MediaTile> Media { get; private set; } = [];

        public async Task<IActionResult> OnGet(string wordEntry)
        {
            if (string.IsNullOrWhiteSpace(wordEntry))
            {
                return RedirectToPage("Index");
            }

            // Try to get word from API
            var matches = await _apiService.GetWordsByTitle(wordEntry) ?? [];

            if (matches.Length == 0)
            {
                // Answer "not found" here rather than redirecting to the search page, which returns 200.
                NoMatch = new(wordEntry, await _apiService.SearchWordAsync(wordEntry) ?? [], YorubaAlphabetService.YorubaAlphabet);
                Response.StatusCode = StatusCodes.Status404NotFound;
                return Page();
            }

            if (matches.Length > 1)
            {
                return RedirectToPage("MultipleEntriesFound", new { q = wordEntry });
            }

            var word = matches[0];

            ViewData["SocialTitle"] = word.Word;
            ViewData["SocialPath"] = $"/entries/{HttpUtility.UrlEncode(word.Word)}";
            ViewData["SocialDescription"] = word.Definitions?.FirstOrDefault()?.Content ?? "";

            Word = word;
            Letters = YorubaAlphabetService.YorubaAlphabet;

            var searchActivity = await _apiService.GetRecentStats();
            MostPopular = searchActivity?.MostPopular ?? [];
            Media = await BuildMediaTiles(word);

            return Page();
        }

        // Thumbnails are served from our own address; a link without a stored one shows a placeholder.
        private async Task<IReadOnlyList<MediaTile>> BuildMediaTiles(WordEntryDto word)
        {
            var tiles = MediaTile.FromLinks(word.MediaLinks);
            var ids = tiles.Select(t => t.ThumbnailId).OfType<string>().Distinct().ToArray();
            var found = ids.Length == 0 ? [] : await _apiService.GetFoundThumbnailIds(ids);
            return tiles
                .Select(t => t.ThumbnailId is { } id && found.Contains(id) ? t.Tile with { ThumbnailUrl = MediaTile.ThumbnailPath + id } : t.Tile)
                .ToList();
        }
    }
}