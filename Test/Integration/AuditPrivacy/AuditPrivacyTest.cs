using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Core.Entities;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Words.Core.Entities;
using Xunit;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.AuditPrivacy
{
    /// <summary>
    /// YDICT-103: callers who aren't signed in must not see who submitted or edited an entry (those are
    /// email addresses), nor filter by them. Signed-in dashboard users keep both.
    /// </summary>
    [Collection("Shared_Test_Collection")]
    public class AuditPrivacyTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private const string Submitter = "submitter@example.com";
        private const string Staff = "staff@example.com";
        private const string WordTitle = "ydicttestword";
        private const string NameTitle = "Ydicttestname";

        private static readonly Regex Email = new(@"[^\s""@]+@[^\s""@]+\.[a-z]{2,}", RegexOptions.IgnoreCase);

        private readonly HttpClient _client;
        private readonly IMongoDatabase _wordsDb;
        private readonly IMongoDatabase _namesDb;
        private readonly string _wordId = Guid.NewGuid().ToString("N")[..24];
        private readonly string _nameId = Guid.NewGuid().ToString("N")[..24];

        public AuditPrivacyTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            var databases = factory.Services.GetRequiredService<IMongoDatabaseFactory>();
            _wordsDb = databases.GetDatabaseForTenant(Tenants.YorubaWord);
            _namesDb = databases.GetDatabaseForTenant(Tenants.YorubaNames);
        }

        public async Task InitializeAsync()
        {
            var stamp = new AuditStamp(Staff);

            await _wordsDb.GetCollection<WordEntry>("Words").InsertOneAsync(new WordEntry
            {
                Id = _wordId,
                Title = WordTitle,
                State = State.PUBLISHED,
                CreatedBy = Submitter,
                UpdatedBy = Staff,
                Publishers = [stamp],
                Modifiers = [stamp],
                Unpublishers = [stamp],
                Definitions = [new Definition { Content = "a test word", EnglishTranslation = "test" }]
            });

            await _namesDb.GetCollection<NameEntry>("NameEntries").InsertOneAsync(new NameEntry
            {
                Id = _nameId,
                Title = NameTitle,
                Meaning = "a test name",
                State = State.PUBLISHED,
                CreatedBy = Submitter,
                UpdatedBy = Staff,
                FamousPeople = []
            });

            await SignedInAdmin.SeedAsync(_wordsDb);
            await SignedInAdmin.SeedAsync(_namesDb);
        }

        public async Task DisposeAsync()
        {
            await _wordsDb.GetCollection<WordEntry>("Words").DeleteOneAsync(w => w.Id == _wordId);
            await _namesDb.GetCollection<NameEntry>("NameEntries").DeleteOneAsync(n => n.Id == _nameId);
            await SignedInAdmin.RemoveAsync(_wordsDb);
            await SignedInAdmin.RemoveAsync(_namesDb);
        }

        [Fact]
        public async Task Anonymous_word_list_has_no_email()
        {
            await AssertNoEmail(await Get("/api/v1/words", DictionaryHost));
        }

        [Theory]
        [InlineData("/api/v1/words/" + WordTitle)]
        [InlineData("/api/v1/words?all=true")]
        [InlineData("/api/v1/words/search/" + WordTitle)]
        [InlineData("/api/v1/words/search?q=" + WordTitle)]
        [InlineData("/api/v1/words/search/alphabet/ydict")]
        public async Task Anonymous_word_endpoints_have_no_email(string url)
        {
            await AssertNoEmail(await Get(url, DictionaryHost));
        }

        [Theory]
        [InlineData("/api/v1/names")]
        [InlineData("/api/v1/names?all=true")]
        [InlineData("/api/v1/names/" + NameTitle)]
        [InlineData("/api/v1/search/" + NameTitle)]
        [InlineData("/api/v1/search/alphabet/ydict")]
        public async Task Anonymous_name_endpoints_have_no_email(string url)
        {
            await AssertNoEmail(await Get(url, host: null));
        }

        [Theory]
        [InlineData("/api/v1/words?submittedBy=" + Submitter, DictionaryHost)]
        [InlineData("/api/v1/words?lastUpdatedBy=" + Staff, DictionaryHost)]
        [InlineData("/api/v1/words?all=true&submittedBy=" + Submitter, DictionaryHost)]
        [InlineData("/api/v1/words/count?submittedBy=" + Submitter, DictionaryHost)]
        [InlineData("/api/v1/words/count?lastUpdatedBy=" + Staff, DictionaryHost)]
        [InlineData("/api/v1/names?submittedBy=" + Submitter, null)]
        public async Task Anonymous_filter_by_person_is_unauthorized(string url, string? host)
        {
            var response = await Get(url, host);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Anonymous_blank_filter_is_ignored()
        {
            var response = await Get("/api/v1/words?submittedBy=%20", DictionaryHost);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Signed_in_user_sees_emails_and_can_filter_words()
        {
            var response = await Get($"/api/v1/words?submittedBy={Submitter}", DictionaryHost, signedIn: true);
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var word = json.RootElement.EnumerateArray().Single();
            word.GetProperty("submittedBy").GetString().Should().Be(Submitter);
            word.GetProperty("updatedBy").GetString().Should().Be(Staff);
            word.GetProperty("publishers")[0].GetProperty("by").GetString().Should().Be(Staff);
        }

        [Fact]
        public async Task Signed_in_user_sees_emails_and_can_filter_names()
        {
            var response = await Get($"/api/v1/names?submittedBy={Submitter}", host: null, signedIn: true);
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            json.RootElement.EnumerateArray().Single().GetProperty("submittedBy").GetString().Should().Be(Submitter);
        }

        private async Task<HttpResponseMessage> Get(string url, string? host, bool signedIn = false)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (host != null)
            {
                request.Headers.Host = host;
            }
            if (signedIn)
            {
                request.SignIn();
            }
            return await _client.SendAsync(request);
        }

        private static async Task AssertNoEmail(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, body);
            body.Should().ContainEquivalentOf("ydicttest", "the seeded entry must be in the response for the check to mean anything");
            Email.Matches(body).Select(m => m.Value).Should().BeEmpty();
        }
    }
}
