using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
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
    /// <summary>
    /// YDICT-129 (ṣ, m̀, ḿ) and YDICT-160 (the vowels added to the dashboards' keyboard): partial searches typed
    /// with plain letters find entries spelled with marked ones.
    /// </summary>
    [Collection("Shared_Test_Collection")]
    public class MarkedLettersSearchTest : IAsyncLifetime
    {
        private const string DictionaryHost = "local.yorubaword.com";
        private const string NamesHost = "localhost";
        // Every test title contains this, and nothing else in the shared test database does.
        private const string Marker = "zq";

        private static readonly Dictionary<string, string[]> MarkedLetters = new()
        {
            ["a"] = ["á", "à", "ā", "ǎ", "â"],
            ["e"] = ["é", "è", "ē", "ě", "ê", "ẹ", "ẹ́", "ẹ̀", "ẹ̄", "ẹ̌", "ệ"],
            ["i"] = ["í", "ì", "ī", "ǐ", "î"],
            ["o"] = ["ó", "ò", "ō", "ǒ", "ô", "ọ", "ọ́", "ọ̀", "ọ̄", "ọ̌", "ộ"],
            ["u"] = ["ú", "ù", "ū", "ǔ", "û"],
            ["n"] = ["ń", "ǹ", "n̄"],
            ["m"] = ["ḿ", "m̀", "m̄"],
            ["s"] = ["ṣ"],
        };

        private readonly HttpClient _client;
        private readonly IMongoCollection<WordEntry> _words;
        private readonly IMongoCollection<NameEntry> _names;

        public MarkedLettersSearchTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            var databases = factory.Services.GetRequiredService<IMongoDatabaseFactory>();
            _words = databases.GetDatabaseForTenant(Tenants.YorubaWord).GetCollection<WordEntry>("Words");
            _names = databases.GetDatabaseForTenant(Tenants.YorubaNames).GetCollection<NameEntry>("NameEntries");
        }

        public Task InitializeAsync() => DisposeAsync();

        public async Task DisposeAsync()
        {
            await _words.DeleteManyAsync(w => w.Title.ToLower().Contains(Marker));
            await _names.DeleteManyAsync(n => n.Title.ToLower().Contains(Marker));
        }

        // Each letter in both ways Unicode can store it: composed (one character where there is one) and decomposed.
        public static IEnumerable<object[]> Letters() =>
            from entry in MarkedLetters
            from letter in entry.Value
            from form in new[] { NormalizationForm.FormC, NormalizationForm.FormD }
            select new object[] { entry.Key, letter.Normalize(form), form };

        [Theory]
        [MemberData(nameof(Letters))]
        public async Task Autocomplete_finds_a_word_by_its_start_or_middle(string plain, string marked, NormalizationForm form)
        {
            var title = $"{marked}{Marker}{marked}k";
            await InsertWord(title);

            string[] searches =
            [
                $"{plain}{Marker}", $"{Marker}{plain}k",
                $"{plain}{Marker}".ToUpperInvariant(), $"{Marker}{plain}k".ToUpperInvariant(),
                $"{marked}{Marker}", $"{Marker}{marked}k",
                $"{marked}{Marker}".Normalize(NormalizationForm.FormC), $"{marked}{Marker}".Normalize(NormalizationForm.FormD),
            ];
            foreach (var search in searches)
            {
                (await Suggestions("/api/v1/words/search/autocomplete", DictionaryHost, search))
                    .Should().Equal([title], "typing '{0}' should suggest the word stored in {1}", search, form);
            }
        }

        [Theory]
        [MemberData(nameof(Letters))]
        public async Task Autocomplete_finds_a_word_that_starts_with_a_capital(string plain, string marked, NormalizationForm form)
        {
            var title = $"{marked}{Marker}k".ToUpperInvariant();
            await InsertWord(title);

            (await Suggestions("/api/v1/words/search/autocomplete", DictionaryHost, $"{plain}{Marker}"))
                .Should().Equal([title], "the word is stored in {0}", form);
        }

        [Theory]
        [MemberData(nameof(Letters))]
        public async Task Autocomplete_finds_a_name(string plain, string marked, NormalizationForm form)
        {
            var title = $"{marked}{Marker}k";
            await _names.InsertOneAsync(new NameEntry { Id = NewId(), Title = title, Meaning = "test", State = State.PUBLISHED });

            (await Suggestions("/api/v1/search/autocomplete", NamesHost, $"{plain}{Marker}"))
                .Should().Equal([title], "the name is stored in {0}", form);
        }

        [Theory]
        [MemberData(nameof(Letters))]
        public async Task Letter_page_lists_words_that_start_with_a_marked_form(string plain, string marked, NormalizationForm form)
        {
            var title = $"{marked}{Marker}k";
            await InsertWord(title);

            using var json = JsonDocument.Parse(await Get($"/api/v1/words/search/alphabet/{plain}", DictionaryHost));
            json.RootElement.EnumerateArray().Select(w => w.GetProperty("word").GetString())
                .Should().Contain(title, "the word is stored in {0}", form);
        }

        [Theory]
        [InlineData("zqǎtǎ", "zqàtá")]
        [InlineData("zqǎtǎ", "zqata")]
        [InlineData("ṣẹ̌zqộ", "sézqò")]
        [InlineData("ṣẹ̌zqộ", "ṣẹ́zqọ̀")]
        public async Task Autocomplete_finds_a_word_typed_with_different_marks(string title, string search)
        {
            await InsertWord(title);

            (await Suggestions("/api/v1/words/search/autocomplete", DictionaryHost, search)).Should().Equal([title]);
        }

        [Fact]
        public async Task Different_letters_still_do_not_match()
        {
            await InsertWord($"ṣ{Marker}ẹk");

            foreach (var search in new[] { $"z{Marker}", $"e{Marker}", $"{Marker}ak", $"{Marker}k", $"s{Marker}ekk" })
            {
                (await Suggestions("/api/v1/words/search/autocomplete", DictionaryHost, search))
                    .Should().BeEmpty("'{0}' is not part of the word", search);
            }
        }

        private Task InsertWord(string title) =>
            _words.InsertOneAsync(new WordEntry { Id = NewId(), Title = title, State = State.PUBLISHED, Definitions = [new Definition { Content = "test" }] });

        private static string NewId() => Guid.NewGuid().ToString("N")[..24];

        private async Task<string[]> Suggestions(string path, string host, string search) =>
            JsonSerializer.Deserialize<string[]>(await Get($"{path}?q={Uri.EscapeDataString(search)}", host))!;

        private async Task<string> Get(string url, string host)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Host = host;
            var response = await _client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }
    }
}
