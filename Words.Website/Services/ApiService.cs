using Microsoft.Extensions.Options;
using System.Net;
using System.Text.Json;
using Application.Services.MultiLanguage;
using Words.Core.Dto.Request;
using Words.Core.Dto.Response;
using Words.Website.Config;
using YorubaOrganization.Core.Dto.Response;
using Application.Exceptions;

namespace Words.Website.Services
{
    public class ApiService(
        IHttpClientFactory httpClientFactory,
        IOptions<ApiSettings> apiSettings,
        JsonSerializerOptions jsonSerializerOptions,
        ILanguageService languageService,
        ILogger<ApiService> logger)
    {
        private readonly HttpClient _httpClient = httpClientFactory.CreateClient();
        private readonly ApiSettings _apiSettings = apiSettings.Value;
        private readonly JsonSerializerOptions _jsonSerializerOptions = jsonSerializerOptions;
        private readonly ILanguageService _languageService = languageService;
        private readonly ILogger<ApiService> _logger = logger;

        private async Task<T?> GetApiResponse<T>(string endpoint)
        {
            try
            {
                var url = $"{_apiSettings.BaseUrl}{endpoint}";

                // Create the request message with language header (like the old Website)
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("X-Tenant", _languageService.CurrentTenant);
                var response = await _httpClient.SendAsync(request);

                var rawContent = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("GET '{Url}' Failed with '{Status}'; Response: '{Content}'", endpoint, response.StatusCode, rawContent);
                    throw new Exception($"Error calling API.");
                }

                if (string.IsNullOrEmpty(rawContent))
                {
                    return default;
                }

                return JsonSerializer.Deserialize<T>(rawContent, _jsonSerializerOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling API endpoint: {Endpoint}", endpoint);
                throw;
            }
        }

        public Task<WordEntryDto[]?> GetWordsByTitle(string wordEntry)
        {
            return GetFilteredWordsResponse($"/words/search/{Uri.EscapeDataString(wordEntry)}");
        }

        public Task<WordEntryDto[]?> GetAllWordsByAlphabet(string letter)
        {
            return GetFilteredWordsResponse($"/words/search/alphabet/{letter}");
        }

        public Task<WordEntryDto[]?> SearchWordAsync(string query)
        {
            return GetFilteredWordsResponse($"/words/search?q={Uri.EscapeDataString(query)}");
        }

        public Task<WordsMetadataDto?> GetIndexedWordCount()
        {
            return GetApiResponse<WordsMetadataDto>("/words/search/meta");
        }

        /// <summary>
        /// Today's word, or null when there is none. Never throws: the home page works without it.
        /// </summary>
        public async Task<WordOfTheDayDto?> GetWordOfTheDay()
        {
            try
            {
                return await GetApiResponse<WordOfTheDayDto>("/words/word-of-the-day");
            }
            catch (Exception)
            {
                return null; // Already logged by GetApiResponse.
            }
        }

        public Task<RecentStats?> GetRecentStats()
        {
            return GetApiResponse<RecentStats>("/words/search/activity/all");
        }

        public Task<GeoLocationDto[]?> GetGeoLocations()
        {
            return GetApiResponse<GeoLocationDto[]>("/geolocations");
        }

        public async Task SuggestWordAsync(CreateWordDto dto)
        {
            var url = $"{_apiSettings.BaseUrl}/words/suggestions";
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("X-Tenant", _languageService.CurrentTenant);
            request.Content = JsonContent.Create(dto, options: _jsonSerializerOptions);
            var response = await _httpClient.SendAsync(request);
            var rawContent = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("POST '{Url}' failed with '{Status}'; Response: '{Content}'", url, response.StatusCode, rawContent);
                if (response.StatusCode == HttpStatusCode.Conflict)
                {
                    throw new WordAlreadyExistsException(dto.Word);
                }
                throw new Exception("Error submitting word suggestion.");
            }
        }

        /// <summary>
        /// Of the given thumbnail ids, the ones the API has an image for. Never throws: on failure the page
        /// shows placeholders instead of thumbnails.
        /// </summary>
        public async Task<HashSet<string>> GetFoundThumbnailIds(string[] ids)
        {
            var url = $"{_apiSettings.BaseUrl}/words/media/thumbnails/status";
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Add("X-Tenant", _languageService.CurrentTenant);
                request.Content = JsonContent.Create(ids);
                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("POST '{Url}' failed with '{Status}'", url, response.StatusCode);
                    return [];
                }
                return (await response.Content.ReadFromJsonAsync<string[]>() ?? []).ToHashSet();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                _logger.LogWarning(ex, "POST '{Url}' failed", url);
                return [];
            }
        }

        private async Task<WordEntryDto[]?> GetFilteredWordsResponse(string endpoint)
        {
            var words = await GetApiResponse<WordEntryDto[]?>(endpoint);
            if (words == null)
            {
                return null;
            }

            return WordDefinitionFilter.KeepOnlyReviewedDefinitions(words);
        }
    }
}