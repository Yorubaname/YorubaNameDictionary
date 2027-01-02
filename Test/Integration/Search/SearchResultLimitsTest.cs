using System;
using System.Linq;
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

namespace Test.Integration.Search
{
    /// <summary>YDICT-110: a short public search can't be used to copy the dictionaries.</summary>
    [Collection("Shared_Test_Collection")]
    public class SearchResultLimitsTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private const string NamesHost = "localhost";
        // Every test title contains this, and nothing else in the shared test database does.
        private const string Marker = "xvx";
        private const int Inserted = 30, OnlyContaining = 5;

        private readonly HttpClient _client;
        private readonly IMongoCollection<WordEntry> _words;
        private readonly IMongoCollection<NameEntry> _names;

        public SearchResultLimitsTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            var databases = factory.Services.GetRequiredService<IMongoDatabaseFactory>();
            _words = databases.GetDatabaseForTenant(Tenants.YorubaWord).GetCollection<WordEntry>("Words");
            _names = databases.GetDatabaseForTenant(Tenants.YorubaNames).GetCollection<NameEntry>("NameEntries");
        }

        public async Task InitializeAsync()
        {
            await DisposeAsync();
            // The first few only contain the marker. The rest, more than any limit, start with it.
            var titles = Enumerable.Range(0, Inserted).Select(i => i < OnlyContaining ? $"a{Marker}{i}" : $"{Marker}{i}").ToList();
            await _words.InsertManyAsync(titles.Select(title => new WordEntry
            {
                Id = NewId(), Title = title, State = State.PUBLISHED, Definitions = [new Definition { Content = "test" }]
            }));
            await _names.InsertManyAsync(titles.Select(title => new NameEntry
            {
                Id = NewId(), Title = title, Meaning = "test", State = State.PUBLISHED
            }));
        }

        public async Task DisposeAsync()
        {
            await _words.DeleteManyAsync(w => w.Title.Contains(Marker));
            await _names.DeleteManyAsync(n => n.Title.Contains(Marker));
        }

        [Theory]
        [InlineData("/api/v1/words/search/autocomplete", DictionaryHost)]
        [InlineData("/api/v1/search/autocomplete", NamesHost)]
        public async Task Autocomplete_returns_five_at_most_and_prefers_titles_that_start_with_the_search(string path, string host)
        {
            var titles = (await Get(path, host)).EnumerateArray().Select(title => title.GetString()).ToList();

            titles.Should().HaveCount(5).And.OnlyHaveUniqueItems().And.OnlyContain(title => title!.StartsWith(Marker));
        }

        [Theory]
        [InlineData("/api/v1/words/search", DictionaryHost)]
        [InlineData("/api/v1/search", NamesHost)]
        public async Task Search_returns_twenty_at_most(string path, string host)
        {
            (await Get(path, host)).GetArrayLength().Should().Be(20);
        }

        private static string NewId() => Guid.NewGuid().ToString("N")[..24];

        private async Task<JsonElement> Get(string path, string host)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"{path}?q={Marker}");
            request.Headers.Host = host;
            var response = await _client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.Clone();
        }
    }
}
