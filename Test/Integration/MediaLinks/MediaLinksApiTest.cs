using System;
using System.Collections.Generic;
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
using Xunit;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.MediaLinks
{
    /// <summary>YDICT-77: the API refuses media links whose source doesn't match the link.</summary>
    [Collection("Shared_Test_Collection")]
    public class MediaLinksApiTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private const string YouTube = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";

        private readonly HttpClient _client;
        private readonly IMongoDatabase _wordsDb;
        private readonly string _word = "ydictmedia" + new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(8).ToArray());

        public MediaLinksApiTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            _wordsDb = factory.Services.GetRequiredService<IMongoDatabaseFactory>().GetDatabaseForTenant(Tenants.YorubaWord);
        }

        public Task InitializeAsync() => SignedInAdmin.SeedAsync(_wordsDb);

        public async Task DisposeAsync()
        {
            await _wordsDb.GetCollection<WordEntry>("Words").DeleteManyAsync(w => w.Title == _word);
            await SignedInAdmin.RemoveAsync(_wordsDb);
        }

        [Fact]
        public async Task Create_WithDetectedSource_Saves()
        {
            var response = await Send(HttpMethod.Post, "/api/v1/words", Body([(YouTube, "YOUTUBE")]));
            ((int)response.StatusCode).Should().BeInRange(200, 299, await response.Content.ReadAsStringAsync());

            var links = await GetLinks();
            links[0].GetProperty("type").GetString().Should().Be("YOUTUBE");
        }

        [Fact]
        public async Task Create_WithMismatchedSource_Returns400()
        {
            var response = await Send(HttpMethod.Post, "/api/v1/words", Body([(YouTube, "LINK")]));

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("This link is from YouTube, so the source must be YouTube.");
        }

        [Fact]
        public async Task Update_KeepsMediaOrder()
        {
            (await Send(HttpMethod.Post, "/api/v1/words", Body([(YouTube, "YOUTUBE")]))).IsSuccessStatusCode.Should().BeTrue();
            string[] urls = ["https://example.com/c.jpg", "https://example.com/a.jpg", "https://example.com/b.jpg"];

            var response = await Send(HttpMethod.Put, $"/api/v1/words/{_word}", Body(urls.Select(u => (u, "IMAGE")).ToArray()));
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

            var links = await GetLinks();
            links.Select(l => l.GetProperty("link").GetString()).Should().Equal(urls);
        }

        [Fact]
        public async Task Update_WithMismatchedSource_Returns400()
        {
            (await Send(HttpMethod.Post, "/api/v1/words", Body([(YouTube, "YOUTUBE")]))).IsSuccessStatusCode.Should().BeTrue();

            var response = await Send(HttpMethod.Put, $"/api/v1/words/{_word}", Body([(YouTube, "LINK")]));

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("MediaLinks[0]")[0].GetString()
                .Should().Be("This link is from YouTube, so the source must be YouTube.");
        }

        [Fact]
        public async Task Create_WithNullLink_Returns400()
        {
            var body = Body([(YouTube, "YOUTUBE")]).Replace("\"mediaLinks\":[{", "\"mediaLinks\":[null,{");

            var response = await Send(HttpMethod.Post, "/api/v1/words", body);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
            (await response.Content.ReadAsStringAsync()).Should().Contain("Enter a media link.");
        }

        [Fact]
        public async Task Update_WithNullLink_Returns400()
        {
            (await Send(HttpMethod.Post, "/api/v1/words", Body([(YouTube, "YOUTUBE")]))).IsSuccessStatusCode.Should().BeTrue();
            var body = Body([(YouTube, "YOUTUBE")]).Replace("\"mediaLinks\":[{", "\"mediaLinks\":[null,{");

            var response = await Send(HttpMethod.Put, $"/api/v1/words/{_word}", body);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.TryGetProperty("MediaLinks[0]", out _).Should().BeTrue();
        }

        [Fact]
        public async Task Inspect_Anonymous_Returns401()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/words/media/inspect");
            request.Headers.Host = DictionaryHost;
            request.Content = new StringContent(InspectBody(YouTube), Encoding.UTF8, "application/json");

            var response = await _client.SendAsync(request);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Inspect_SignedIn_ReturnsDetectedYouTube()
        {
            var response = await Send(HttpMethod.Post, "/api/v1/words/media/inspect", InspectBody("https://www.youtube.com/watch?v=mlrstLMJbDk"));

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            root.GetProperty("detectedSource").GetString().Should().Be("YOUTUBE");
            root.GetProperty("sourceLocked").GetBoolean().Should().BeTrue();
            root.GetProperty("suggestedSource").ValueKind.Should().Be(JsonValueKind.Null);
            root.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
            var render = root.GetProperty("render");
            render.GetProperty("kind").GetString().Should().Be("Iframe");
            render.GetProperty("url").GetString().Should().Be("https://www.youtube-nocookie.com/embed/mlrstLMJbDk");
            render.GetProperty("platform").GetString().Should().Be("YouTube");
            render.GetProperty("shape").GetString().Should().Be("Landscape");
        }

        [Fact]
        public async Task Inspect_SignedIn_InvalidLink_ReturnsErrorWith200()
        {
            var response = await Send(HttpMethod.Post, "/api/v1/words/media/inspect", InspectBody("https://vm.tiktok.com/ZMabc/"));

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.GetProperty("error").GetString().Should().NotBeNullOrEmpty();
            json.RootElement.GetProperty("render").GetProperty("kind").GetString().Should().Be("Link");
        }

        private static string InspectBody(string link) => JsonSerializer.Serialize(new { link, type = (string?)null });

        private string Body((string Link, string Type)[] links) => JsonSerializer.Serialize(new
        {
            word = _word,
            partOfSpeech = "Noun",
            submittedBy = SignedInAdmin.Email,
            definitions = new[] { new { content = "a test word", englishTranslation = "test", examples = Array.Empty<object>() } },
            mediaLinks = links.Select(l => new { link = l.Link, caption = "c", type = l.Type }).ToArray(),
        });

        private async Task<List<JsonElement>> GetLinks()
        {
            var response = await Send(HttpMethod.Get, $"/api/v1/words/{_word}", null);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("mediaLinks").EnumerateArray().Select(e => e.Clone()).ToList();
        }

        private Task<HttpResponseMessage> Send(HttpMethod method, string url, string? body)
        {
            var request = new HttpRequestMessage(method, url).SignIn();
            request.Headers.Host = DictionaryHost;
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return _client.SendAsync(request);
        }
    }
}
