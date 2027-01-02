using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Application.Services.Words;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Words.Core.Entities;
using Xunit;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.HomePage
{
    /// <summary>YDICT-70 (word counter) and YDICT-88 (word of the day).</summary>
    [Collection("Shared_Test_Collection")]
    public class WordCounterAndWordOfTheDayTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private const string TitlePrefix = "ydict70";

        private readonly HttpClient _client;
        private readonly IMongoCollection<WordEntry> _words;
        private readonly IMongoCollection<WordOfTheDay> _days;
        private readonly IMongoDatabase _database;
        private readonly DateTime _todayStart = LagosTime.StartOfDayUtc(LagosTime.DateOf(DateTime.UtcNow));

        public WordCounterAndWordOfTheDayTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            var database = factory.Services.GetRequiredService<IMongoDatabaseFactory>().GetDatabaseForTenant(Tenants.YorubaWord);
            _database = database;
            _words = database.GetCollection<WordEntry>("Words");
            _days = database.GetCollection<WordOfTheDay>("WordsOfTheDay");
        }

        // The full counts (/words/meta) are for signed-in users only.
        public async Task InitializeAsync()
        {
            await DisposeAsync();
            await SignedInAdmin.SeedAsync(_database);
        }

        public async Task DisposeAsync()
        {
            await _words.DeleteManyAsync(w => w.Title.StartsWith(TitlePrefix));
            await _days.DeleteManyAsync(Builders<WordOfTheDay>.Filter.Empty);
            await SignedInAdmin.RemoveAsync(_database);
        }

        [Theory]
        [InlineData("/api/v1/words/meta")]
        [InlineData("/api/v1/words/search/meta")]
        public async Task Counts_words_first_published_today_and_in_the_last_7_days(string url)
        {
            var before = await Counts(url);
            await Insert("today", publishers: [_todayStart]);
            await Insert("yesterday", publishers: [_todayStart.AddSeconds(-1)]);
            await Insert("six-days-ago", publishers: [_todayStart.AddDays(-6)]);
            await Insert("eight-days-ago", publishers: [_todayStart.AddDays(-6).AddSeconds(-1)]);
            await Insert("republished-today", publishers: [_todayStart.AddDays(-30), _todayStart]);
            await Insert("live-before-dates-were-recorded", publishers: [_todayStart], unpublishers: [_todayStart.AddDays(-1)]);
            await Insert("edited-since-first-publish", publishers: [_todayStart.AddDays(-3), _todayStart], unpublishers: [_todayStart.AddDays(-1)]);
            await Insert("not-live", publishers: [_todayStart], state: State.UNPUBLISHED);
            await Insert("no-history", publishers: []);

            var after = await Counts(url);
            (after.Today - before.Today).Should().Be(1);
            (after.Week - before.Week).Should().Be(4);
        }

        [Fact]
        public async Task Word_of_the_day_is_a_published_word_with_a_reviewed_definition_and_stays_put()
        {
            await Insert("live", publishers: []);
            await Insert("draft", publishers: [], state: State.NEW);
            await Insert("needs-review", publishers: [], needsReview: true);
            await Insert("blank", publishers: [], content: "  ");

            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Get("/api/v1/words/word-of-the-day")));
            var bodies = new List<string>();
            foreach (var response in responses)
            {
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                bodies.Add(await response.Content.ReadAsStringAsync());
            }

            bodies.Distinct().Should().ContainSingle("simultaneous first visitors must all get the same word");
            using var json = JsonDocument.Parse(bodies[0]);
            var definition = json.RootElement.GetProperty("definition");
            definition.GetProperty("content").GetString().Should().NotBeNullOrWhiteSpace();
            json.RootElement.GetProperty("word").GetString().Should()
                .NotBe(Title("draft")).And.NotBe(Title("needs-review")).And.NotBe(Title("blank"));
            (await _days.CountDocumentsAsync(Builders<WordOfTheDay>.Filter.Empty)).Should().Be(1);
        }

        [Fact]
        public async Task Names_site_has_no_word_of_the_day()
        {
            var response = await _client.GetAsync("/api/v1/words/word-of-the-day");
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        private static string Title(string name) => $"{TitlePrefix}-{name}";

        private Task Insert(string name, DateTime[] publishers, DateTime[]? unpublishers = null,
            State state = State.PUBLISHED, bool? needsReview = null, string content = "meaning") =>
            _words.InsertOneAsync(new WordEntry
            {
                Id = Guid.NewGuid().ToString("N")[..24],
                Title = Title(name),
                State = state,
                Publishers = [.. publishers.Select(at => new AuditStamp("staff") { At = at })],
                Unpublishers = [.. (unpublishers ?? []).Select(at => new AuditStamp("staff") { At = at })],
                Definitions = [new Definition { Content = content, NeedsReview = needsReview }]
            });

        private async Task<(long Today, long Week)> Counts(string url)
        {
            using var json = JsonDocument.Parse(await (await Get(url, signedIn: url.EndsWith("/words/meta"))).Content.ReadAsStringAsync());
            return (json.RootElement.GetProperty("newWordsToday").GetInt64(), json.RootElement.GetProperty("newWordsThisWeek").GetInt64());
        }

        private Task<HttpResponseMessage> Get(string url, bool signedIn = false)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Host = DictionaryHost;
            if (signedIn)
            {
                request.SignIn();
            }
            return _client.SendAsync(request);
        }
    }
}
