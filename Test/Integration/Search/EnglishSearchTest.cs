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
using YorubaOrganization.Core.Entities.Partials;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.Search
{
    /// <summary>YDICT-50: searching both dictionaries with English words.</summary>
    [Collection("Shared_Test_Collection")]
    public class EnglishSearchTest : IAsyncLifetime
    {
        private const string WordsUrl = "/api/v1/words/search", WordsHost = "local.yorubaword.com";
        private const string NamesUrl = "/api/v1/search", NamesHost = "localhost";
        private const string Prefix = "ydict50";

        private readonly HttpClient _client;
        private readonly IMongoCollection<WordEntry> _words;
        private readonly IMongoCollection<NameEntry> _names;

        public EnglishSearchTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            var databases = factory.Services.GetRequiredService<IMongoDatabaseFactory>();
            _words = databases.GetDatabaseForTenant(Tenants.YorubaWord).GetCollection<WordEntry>("Words");
            _names = databases.GetDatabaseForTenant(Tenants.YorubaNames).GetCollection<NameEntry>("NameEntries");
        }

        public Task InitializeAsync() => DisposeAsync();

        public async Task DisposeAsync()
        {
            await _words.DeleteManyAsync(w => w.Title.StartsWith(Prefix));
            await _names.DeleteManyAsync(n => n.Title.StartsWith(Prefix));
        }

        [Fact]
        public async Task Words_rank_definitions_above_etymology_and_say_what_matched()
        {
            await InsertWord("etymology", "House", etymology: "wombat");
            await InsertWord("definition", "Wombat");

            (await EnglishMatches("wombats")).Should().Equal(
                ($"{Prefix}definition", "Wombat", "Definition"),
                ($"{Prefix}etymology", "wombat", "Etymology"));
        }

        [Fact]
        public async Task Words_matching_only_in_an_example_show_when_nothing_much_stronger_matches()
        {
            await InsertWord("example", "Tool", example: "Give me that wombat.");
            (await EnglishMatches("wombat")).Should().Equal(($"{Prefix}example", "Give me that wombat.", "Example"));

            await InsertWord("definition", "Wombat");
            (await EnglishMatches("wombat")).Should().Equal(($"{Prefix}definition", "Wombat", "Definition"));
        }

        [Fact]
        public async Task Words_starting_with_the_search_come_first_once_and_without_an_English_match()
        {
            await InsertWord("english", $"{Prefix}yoruba");
            await InsertWord("yoruba-and-english", $"{Prefix}yoruba");

            using var json = JsonDocument.Parse(await Get(WordsUrl, WordsHost, $"{Prefix}yoruba"));
            var words = json.RootElement.EnumerateArray().ToList();
            words.Select(w => w.GetProperty("word").GetString())
                .Should().Equal($"{Prefix}yoruba-and-english", $"{Prefix}english");
            words[0].TryGetProperty("englishMatch", out var match);
            match.ValueKind.Should().BeOneOf(JsonValueKind.Null, JsonValueKind.Undefined);
        }

        [Fact]
        public async Task Entries_merely_containing_the_search_come_after_English_matches()
        {
            await InsertWord("-wombat", "Tool");
            await InsertWord("english", "Wombat");
            await InsertName("-wombat", "Wealth");
            await InsertName("english", "Wombat");

            (await Titles(WordsUrl, WordsHost, "wombat")).Should().Equal($"{Prefix}english", $"{Prefix}-wombat");
            (await Titles(NamesUrl, NamesHost, "wombat")).Should().Equal($"{Prefix}english", $"{Prefix}-wombat");
        }

        [Fact]
        public async Task Words_not_published_or_matching_only_in_a_hidden_definition_are_left_out()
        {
            await InsertWord("draft", "Wombat", state: State.NEW);
            await InsertWord("needs-review", "Wombat", needsReview: true);

            (await Titles(WordsUrl, WordsHost, "wombat")).Should().BeEmpty();
        }

        [Fact]
        public async Task An_exact_title_is_still_returned_alone()
        {
            await InsertWord("exact", "Tool");
            await InsertWord("other", $"{Prefix}exact");

            (await Titles(WordsUrl, WordsHost, $"{Prefix}exact")).Should().Equal($"{Prefix}exact");
        }

        [Fact]
        public async Task Names_match_whole_words_and_rank_meaning_above_extended_meaning()
        {
            await InsertName("extended", "Wealth", "The wombat gave wealth");
            await InsertName("meaning", "Child of the wombat");
            await InsertName("inside-another-word", "Wombatland");
            await InsertName("draft", "Wombat", state: State.NEW);

            (await Titles(NamesUrl, NamesHost, "wombat")).Should().Equal($"{Prefix}meaning", $"{Prefix}extended");
        }

        [Fact]
        public async Task A_search_of_only_filler_words_finds_a_name_with_exactly_that_meaning()
        {
            await InsertName("whole-meaning", "To be.");
            await InsertName("part-of-meaning", "To be crowned");

            (await Titles(NamesUrl, NamesHost, "to be")).Should().Equal($"{Prefix}whole-meaning");
        }

        [Theory]
        [InlineData("(wombat")]
        [InlineData("-wombat")]
        [InlineData("\"wombat")]
        [InlineData("wombat's")]
        public async Task Punctuation_in_a_search_is_ignored(string search)
        {
            await InsertName("meaning", "Child of the wombat");

            (await Titles(NamesUrl, NamesHost, search)).Should().Equal($"{Prefix}meaning");
        }

        [Fact]
        public async Task Results_are_capped_at_20()
        {
            await _names.InsertManyAsync(Enumerable.Range(0, 25).Select(i => Name($"cap{i}", "Wombat")));

            (await Titles(NamesUrl, NamesHost, "wombat")).Should().HaveCount(20);
            (await Titles(NamesUrl, NamesHost, $"{Prefix}cap")).Should().HaveCount(20);
        }

        private async Task<(string?, string?, string?)[]> EnglishMatches(string search)
        {
            using var json = JsonDocument.Parse(await Get(WordsUrl, WordsHost, search));
            return [.. json.RootElement.EnumerateArray().Select(w => (
                w.GetProperty("word").GetString(),
                w.GetProperty("englishMatch").GetProperty("text").GetString(),
                w.GetProperty("englishMatch").GetProperty("field").GetString()))];
        }

        private Task InsertWord(string name, string definition, string etymology = "", string example = "",
            State state = State.PUBLISHED, bool? needsReview = null) =>
            _words.InsertOneAsync(new WordEntry
            {
                Id = NewId(),
                Title = Prefix + name,
                State = state,
                Definitions =
                [
                    new Definition
                    {
                        Content = "x",
                        EnglishTranslation = definition,
                        NeedsReview = needsReview,
                        Examples = [new DefinitionExample { Content = "x", EnglishTranslation = example }]
                    }
                ],
                Etymology = [new Etymology("x", etymology)]
            });

        private Task InsertName(string name, string meaning, string? extended = null, State state = State.PUBLISHED) =>
            _names.InsertOneAsync(Name(name, meaning, extended, state));

        private static NameEntry Name(string name, string meaning, string? extended = null, State state = State.PUBLISHED) =>
            new() { Id = NewId(), Title = Prefix + name, Meaning = meaning, ExtendedMeaning = extended, State = state };

        private static string NewId() => Guid.NewGuid().ToString("N")[..24];

        private async Task<string?[]> Titles(string url, string host, string search)
        {
            using var json = JsonDocument.Parse(await Get(url, host, search));
            return [.. json.RootElement.EnumerateArray().Select(e => e.GetProperty(host == WordsHost ? "word" : "name").GetString())];
        }

        private async Task<string> Get(string url, string host, string search)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"{url}?q={Uri.EscapeDataString(search)}");
            request.Headers.Host = host;
            var response = await _client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }
    }
}
