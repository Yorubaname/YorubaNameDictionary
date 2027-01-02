using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Core.Entities;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Words.Core.Entities;
using Xunit;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.UnpublishedContent
{
    /// <summary>
    /// YDICT-107: callers who aren't signed in must not reach unpublished entries, their counts, or unreviewed
    /// edits. Every dashboard role keeps the access it had.
    /// </summary>
    [Collection("Shared_Test_Collection")]
    public class UnpublishedContentAccessTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private const string NewWord = "ydictunpubnew", EditedWord = "ydictunpubedited";
        private const string NewName = "Ydictunpubnew", EditedName = "Ydictunpubedited";
        private const string Live = "live meaning", Draft = "unreviewed draft meaning";

        private readonly HttpClient _client;
        private readonly IMongoDatabase _wordsDb;
        private readonly IMongoDatabase _namesDb;

        public UnpublishedContentAccessTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            var databases = factory.Services.GetRequiredService<IMongoDatabaseFactory>();
            _wordsDb = databases.GetDatabaseForTenant(Tenants.YorubaWord);
            _namesDb = databases.GetDatabaseForTenant(Tenants.YorubaNames);
        }

        public async Task InitializeAsync()
        {
            await _wordsDb.GetCollection<WordEntry>("Words").InsertManyAsync(
            [
                Word(NewWord, State.NEW, Draft),
                Word(EditedWord, State.PUBLISHED, Live, Word(EditedWord, State.MODIFIED, Draft))
            ]);
            await _namesDb.GetCollection<NameEntry>("NameEntries").InsertManyAsync(
            [
                Name(NewName, State.NEW, Draft),
                Name(EditedName, State.PUBLISHED, Live, Name(EditedName, State.MODIFIED, Draft))
            ]);

            foreach (var database in new[] { _wordsDb, _namesDb })
            {
                await SignedInAdmin.SeedAsync(database);
                await SignedInUser.SeedAsync(database);
            }
        }

        public async Task DisposeAsync()
        {
            await _wordsDb.GetCollection<WordEntry>("Words").DeleteManyAsync(w => w.Title.StartsWith("ydictunpub"));
            await _namesDb.GetCollection<NameEntry>("NameEntries").DeleteManyAsync(n => n.Title.StartsWith("Ydictunpub"));
            foreach (var database in new[] { _wordsDb, _namesDb })
            {
                await SignedInAdmin.RemoveAsync(database);
                await SignedInUser.RemoveAsync(database);
            }
        }

        [Theory]
        [InlineData("/api/v1/words", DictionaryHost)]
        [InlineData("/api/v1/words?state=NEW", DictionaryHost)]
        [InlineData("/api/v1/words?state=PUBLISHED", DictionaryHost)]
        [InlineData("/api/v1/words?all=true", DictionaryHost)]
        [InlineData("/api/v1/words/count?state=NEW", DictionaryHost)]
        [InlineData("/api/v1/words/meta", DictionaryHost)]
        [InlineData("/api/v1/words/" + NewWord, DictionaryHost)]
        [InlineData("/api/v1/words/" + EditedWord, DictionaryHost)]
        [InlineData("/api/v1/words/definitions/in-english?words=" + NewWord, DictionaryHost)]
        [InlineData("/api/v1/names", null)]
        [InlineData("/api/v1/names?state=NEW", null)]
        [InlineData("/api/v1/names?all=true", null)]
        [InlineData("/api/v1/names/meta", null)]
        [InlineData("/api/v1/names/" + NewName, null)]
        [InlineData("/api/v1/names/" + EditedName, null)]
        [InlineData("/api/v1/etymology/meanings?parts=" + NewWord, null)]
        [InlineData("/api/v1/etymology/latest-meaning?parts=" + NewWord, null)]
        public async Task Anonymous_callers_are_turned_away(string url, string? host)
        {
            var response = await Get(url, host);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await response.Content.ReadAsStringAsync()).Should().NotContain(Draft);
        }

        [Theory]
        [InlineData("/api/v1/words/search/" + EditedWord, DictionaryHost)]
        [InlineData("/api/v1/words/search?q=ydictunpub", DictionaryHost)]
        [InlineData("/api/v1/words/search/alphabet/ydictunpub", DictionaryHost)]
        [InlineData("/api/v1/search/" + EditedName, null)]
        [InlineData("/api/v1/search?q=ydictunpub", null)]
        [InlineData("/api/v1/search/alphabet/ydictunpub", null)]
        public async Task The_websites_endpoints_stay_open_and_show_only_the_published_version(string url, string? host)
        {
            var response = await Get(url, host);
            var body = await response.Content.ReadAsStringAsync();

            response.StatusCode.Should().Be(HttpStatusCode.OK, body);
            body.Should().Contain(Live).And.NotContain(Draft).And.NotContainEquivalentOf(NewWord);
        }

        [Theory]
        [InlineData(SignedInAdmin.Email)]
        [InlineData(SignedInUser.ProLexicographer)]
        [InlineData(SignedInUser.BasicLexicographer)]
        public async Task Every_dashboard_role_still_sees_new_entries_and_pending_edits(string user)
        {
            (await Body("/api/v1/words?state=NEW&count=500", DictionaryHost, user)).Should().Contain(NewWord);
            (await Body("/api/v1/words/" + EditedWord, DictionaryHost, user)).Should().Contain(Draft);
            (await Body("/api/v1/names?state=NEW&count=500", null, user)).Should().Contain(NewName);
            (await Body("/api/v1/names/" + EditedName, null, user)).Should().Contain(Draft);

            using var count = JsonDocument.Parse(await Body("/api/v1/words/count?state=NEW", DictionaryHost, user));
            count.RootElement.GetProperty("totalCount").GetInt64().Should().BePositive();
            (await Body("/api/v1/words/meta", DictionaryHost, user)).Should().Contain("totalNewWords");
            (await Body("/api/v1/names/meta", null, user)).Should().Contain("totalNewNames");
            (await Body("/api/v1/words/definitions/in-english?words=" + NewWord, DictionaryHost, user)).Should().Contain("english " + Draft);
        }

        private static WordEntry Word(string title, State state, string meaning, WordEntry? modified = null) => new()
        {
            Id = Guid.NewGuid().ToString("N")[..24],
            Title = title,
            State = state,
            Modified = modified,
            Definitions = [new Definition { Content = meaning, EnglishTranslation = "english " + meaning }]
        };

        private static NameEntry Name(string title, State state, string meaning, NameEntry? modified = null) => new()
        {
            Id = Guid.NewGuid().ToString("N")[..24],
            Title = title,
            State = state,
            Modified = modified,
            Meaning = meaning,
            FamousPeople = []
        };

        private async Task<string> Body(string url, string? host, string user)
        {
            var response = await Get(url, host, user);
            var body = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, $"{user} opened {url}: {body}");
            return body;
        }

        private Task<HttpResponseMessage> Get(string url, string? host, string? user = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (host != null)
            {
                request.Headers.Host = host;
            }
            if (user != null)
            {
                request.SignInAs(user);
            }
            return _client.SendAsync(request);
        }
    }
}
