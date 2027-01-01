using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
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
    /// <summary>YDICT-162: suggestions while typing that also match English meanings.</summary>
    [Collection("Shared_Test_Collection")]
    public class WordSuggestionsTest : IAsyncLifetime
    {
        private const string Prefix = "ydict162";

        private readonly HttpClient _client;
        private readonly IMongoCollection<WordEntry> _words;

        public WordSuggestionsTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            _words = factory.Services.GetRequiredService<IMongoDatabaseFactory>()
                .GetDatabaseForTenant(Tenants.YorubaWord).GetCollection<WordEntry>("Words");
        }

        public Task InitializeAsync() => DisposeAsync();

        public Task DisposeAsync() => _words.DeleteManyAsync(w => w.Title.Contains(Prefix));

        [Theory]
        [InlineData("wom")]
        [InlineData("WOMBAT")]
        [InlineData("furry wom")]
        [InlineData(" wom ")]
        public async Task An_English_match_says_which_definition_matched(string typed)
        {
            await Insert($"{Prefix}a", Meaning("House"), Meaning("A large furry wombat, seen from far away"), Meaning("A furry wombat"));

            (await Suggest(typed)).Should().Equal(($"{Prefix}a", "A furry wombat"));
        }

        [Theory]
        [InlineData("wo")]
        [InlineData("omb")]
        [InlineData("wom.at")]
        [InlineData("(wom")]
        [InlineData("")]
        public async Task Too_short_or_not_the_start_of_a_word_finds_nothing(string typed)
        {
            await Insert($"{Prefix}a", Meaning("A wombat"));

            (await Suggest(typed)).Should().NotContain(s => s.Word == $"{Prefix}a");
        }

        [Fact]
        public async Task Title_starts_come_first_then_English_then_titles_containing_the_text()
        {
            await Insert($"a-wombat-{Prefix}", Meaning("Tool"));
            await Insert($"{Prefix}long", Meaning("Like a wombat"));
            await Insert($"{Prefix}short", Meaning("Wombat"));
            await Insert($"wombat-{Prefix}", Meaning("Wombat"));

            (await Suggest("wombat")).Should().Equal(
                ($"wombat-{Prefix}", null),
                ($"{Prefix}short", "Wombat"),
                ($"{Prefix}long", "Like a wombat"),
                ($"a-wombat-{Prefix}", null));
        }

        [Fact]
        public async Task Unpublished_words_hidden_definitions_glosses_and_examples_do_not_match()
        {
            await Insert($"{Prefix}draft", State.NEW, Meaning("Wombat"));
            await Insert($"{Prefix}needs-review", Meaning("Wombat", needsReview: true), Meaning("House"));
            await Insert($"{Prefix}other-fields", Meaning("House"));

            (await Suggest("wombat")).Should().BeEmpty();
        }

        [Fact]
        public async Task At_most_four_are_suggested()
        {
            for (var i = 0; i < 6; i++)
            {
                await Insert($"{Prefix}{i}", Meaning("Wombat"));
            }

            (await Suggest("wombat")).Should().HaveCount(4);
            (await Suggest(Prefix)).Should().HaveCount(4).And.OnlyContain(s => s.English == null);
        }

        private static Definition Meaning(string english, bool? needsReview = null) => new()
        {
            Content = "x",
            EnglishTranslation = english,
            NeedsReview = needsReview,
            Examples = [new DefinitionExample { Content = "x", EnglishTranslation = english == "House" ? "My wombat" : "" }]
        };

        private Task Insert(string title, params Definition[] definitions) => Insert(title, State.PUBLISHED, definitions);

        private Task Insert(string title, State state, params Definition[] definitions) =>
            _words.InsertOneAsync(new WordEntry
            {
                Id = Guid.NewGuid().ToString("N")[..24],
                Title = title,
                State = state,
                Definitions = [.. definitions],
                Etymology = [new Etymology("x", "wombat")]
            });

        private async Task<(string Word, string? English)[]> Suggest(string typed)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/words/search/suggest?q={Uri.EscapeDataString(typed)}");
            request.Headers.Host = "local.yorubaword.com";
            var response = await _client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return [.. json.RootElement.EnumerateArray().Select(s => (
                s.GetProperty("word").GetString()!,
                s.TryGetProperty("english", out var english) ? english.GetString() : null))];
        }
    }
}
