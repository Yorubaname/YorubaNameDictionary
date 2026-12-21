using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Words.Core.Entities;
using Words.Core.Utilities;
using Xunit;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.MediaLinks
{
    /// <summary>YDICT-114: thumbnails are fetched when a link is inspected or saved, stored, and served anonymously.</summary>
    [Collection("Shared_Test_Collection")]
    public class MediaThumbnailsApiTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private readonly HttpClient _client;
        private readonly IMongoDatabase _wordsDb;
        private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
        private readonly string _word = "ydictthumb" + new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(8).ToArray());

        public MediaThumbnailsApiTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            _wordsDb = factory.Services.GetRequiredService<IMongoDatabaseFactory>().GetDatabaseForTenant(Tenants.YorubaWord);
        }

        private IMongoCollection<MediaThumbnail> Thumbnails => _wordsDb.GetCollection<MediaThumbnail>("MediaThumbnails");

        public Task InitializeAsync() => SignedInAdmin.SeedAsync(_wordsDb);

        public async Task DisposeAsync()
        {
            await _wordsDb.GetCollection<WordEntry>("Words").DeleteManyAsync(w => w.Title == _word);
            await Thumbnails.DeleteManyAsync(t => t.Link.Contains(_suffix));
            await SignedInAdmin.RemoveAsync(_wordsDb);
        }

        [Fact]
        public async Task Inspect_Image_StoresAndServesTheThumbnail()
        {
            var link = $"https://example.com/found-{_suffix}.png";

            var root = await Inspect(link, "IMAGE");

            root.GetProperty("thumbnail").GetString().Should().Be("found");
            var id = root.GetProperty("thumbnailId").GetString();
            id.Should().Be(MediaThumbnailKey.For(link));

            var anonymous = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/words/media/thumbnails/{id}");
            var image = await _client.SendAsync(anonymous);
            image.StatusCode.Should().Be(HttpStatusCode.OK);
            image.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
            (await image.Content.ReadAsByteArrayAsync()).Should().Equal(StubMediaThumbnailFetcher.Png);
            image.Headers.CacheControl!.MaxAge.Should().Be(TimeSpan.FromDays(7));
        }

        [Fact]
        public async Task Inspect_NoThumbnail_SaysNotFound()
        {
            var root = await Inspect($"https://example.com/notfound-{_suffix}.png", "IMAGE");
            root.GetProperty("thumbnail").GetString().Should().Be("notFound");
            root.GetProperty("thumbnailId").ValueKind.Should().Be(JsonValueKind.Null);
        }

        [Fact]
        public async Task Inspect_AudioAndInvalidLinks_AreNotApplicable()
        {
            (await Inspect($"https://example.com/{_suffix}.mp3", "AUDIO")).GetProperty("thumbnail").GetString().Should().Be("notApplicable");
            (await Inspect("https://vm.tiktok.com/ZMabc/", null)).GetProperty("thumbnail").GetString().Should().Be("notApplicable");
        }

        [Fact]
        public async Task Thumbnail_UnknownOrMalformedId_Returns404()
        {
            (await _client.GetAsync($"/api/v1/words/media/thumbnails/{MediaThumbnailKey.For("nothing-" + _suffix)}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await _client.GetAsync("/api/v1/words/media/thumbnails/not-an-id")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task Status_ReturnsOnlyIdsWithAStoredImage_Anonymously()
        {
            var found = $"https://example.com/found-{_suffix}.png";
            var missing = $"https://example.com/notfound-{_suffix}.png";
            await Inspect(found, "IMAGE");
            await Inspect(missing, "IMAGE");

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/words/media/thumbnails/status")
            {
                Content = Json(new[] { MediaThumbnailKey.For(found), MediaThumbnailKey.For(missing), "junk" }),
            };
            var response = await _client.SendAsync(request);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            JsonSerializer.Deserialize<string[]>(await response.Content.ReadAsStringAsync())
                .Should().BeEquivalentTo([MediaThumbnailKey.For(found)]);
        }

        [Fact]
        public async Task SavingAWord_FetchesItsThumbnailsInTheBackground()
        {
            var link = $"https://example.com/found-saved-{_suffix}.png";
            var response = await Send(HttpMethod.Post, "/api/v1/words", WordBody(link, "IMAGE"));
            ((int)response.StatusCode).Should().BeInRange(200, 299, await response.Content.ReadAsStringAsync());

            var id = MediaThumbnailKey.For(link);
            MediaThumbnail? stored = null;
            for (var i = 0; i < 60 && stored is null; i++)
            {
                stored = await Thumbnails.Find(t => t.Id == id).FirstOrDefaultAsync();
                if (stored is null) await Task.Delay(500);
            }
            stored.Should().NotBeNull("Hangfire should have fetched the thumbnail after the save");
            stored!.Status.Should().Be(MediaThumbnailStatus.Found);
        }

        [Fact]
        public async Task Backfill_IsAdminOnly_AndFetchesSavedLinks()
        {
            var link = $"https://example.com/found-backfill-{_suffix}.png";
            (await Send(HttpMethod.Post, "/api/v1/words", WordBody(link, "IMAGE"))).IsSuccessStatusCode.Should().BeTrue();
            var anonymous = new HttpRequestMessage(HttpMethod.Post, "/api/v1/words/media/thumbnails/backfill");
            anonymous.Headers.Host = DictionaryHost;
            (await _client.SendAsync(anonymous)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var response = await Send(HttpMethod.Post, "/api/v1/words/media/thumbnails/backfill", null);

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("links").GetInt32().Should().BeGreaterThan(0);
            (await Thumbnails.Find(t => t.Id == MediaThumbnailKey.For(link)).FirstOrDefaultAsync())!.Status.Should().Be(MediaThumbnailStatus.Found);
        }

        private async Task<JsonElement> Inspect(string link, string? type)
        {
            var response = await Send(HttpMethod.Post, "/api/v1/words/media/inspect", JsonSerializer.Serialize(new { link, type }));
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        }

        private string WordBody(string link, string type) => JsonSerializer.Serialize(new
        {
            word = _word,
            partOfSpeech = "Noun",
            submittedBy = SignedInAdmin.Email,
            definitions = new[] { new { content = "a test word", englishTranslation = "test", examples = Array.Empty<object>() } },
            mediaLinks = new[] { new { link, caption = "c", type } },
        });

        private static StringContent Json(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

        private Task<HttpResponseMessage> Send(HttpMethod method, string url, string? body)
        {
            var request = new HttpRequestMessage(method, url).SignIn();
            request.Headers.Host = DictionaryHost;
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return _client.SendAsync(request);
        }
    }
}
