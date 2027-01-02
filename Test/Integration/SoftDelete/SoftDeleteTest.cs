using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using Words.Core.Entities;
using Xunit;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Entities.Partials;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Tenants;
using YorubaOrganization.Infrastructure;

namespace Test.Integration.SoftDelete
{
    /// <summary>
    /// YDICT-85: unpublishing to the Unpublished state, soft delete (rename to "-Deleted", Deleted state),
    /// hiding Deleted words from everyone but admins, and the admins' review list with dismiss.
    /// </summary>
    [Collection("Shared_Test_Collection")]
    public class SoftDeleteTest : IAsyncLifetime
    {
        private const string Host = "local.yorubaword.com";
        private const string Prefix = "ydict85";
        private const string Admin = "admin";
        private const string Anonymous = "anonymous";

        private readonly HttpClient _client;
        private readonly IMongoDatabase _wordsDb;
        private IMongoCollection<WordEntry> Words => _wordsDb.GetCollection<WordEntry>("Words");

        public SoftDeleteTest(BootStrappedApiFactory factory)
        {
            _client = factory.HttpClient;
            _wordsDb = factory.Services.GetRequiredService<IMongoDatabaseFactory>().GetDatabaseForTenant(Tenants.YorubaWord);
        }

        public async Task InitializeAsync()
        {
            await DisposeAsync();
            await SignedInAdmin.SeedAsync(_wordsDb);
            await SignedInUser.SeedAsync(_wordsDb);
        }

        public async Task DisposeAsync()
        {
            await Words.DeleteManyAsync(Builders<WordEntry>.Filter.Regex(w => w.Title, new BsonRegularExpression("^" + Prefix)));
            await SignedInAdmin.RemoveAsync(_wordsDb);
            await SignedInUser.RemoveAsync(_wordsDb);
        }

        // ---------- Unpublish ----------

        [Fact]
        public async Task Unpublishing_one_word_sets_Unpublished_without_a_modify_entry()
        {
            await Seed($"{Prefix}unpub", State.PUBLISHED);

            var response = await Send(HttpMethod.Delete, $"/api/v1/words/search/indexes/{Prefix}unpub", SignedInUser.ProLexicographer);

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var stored = await Load($"{Prefix}unpub");
            stored!.State.Should().Be(State.UNPUBLISHED);
            stored.Unpublishers.Should().ContainSingle(s => s.By == SignedInUser.ProLexicographer);
            stored.Modifiers.Should().BeEmpty();
        }

        [Fact]
        public async Task Word_list_and_count_take_several_states()
        {
            await Seed($"{Prefix}listnew", State.NEW);
            await Seed($"{Prefix}listunp", State.UNPUBLISHED);
            await Seed($"{Prefix}listpub", State.PUBLISHED);

            var titles = await ListTitles("/api/v1/words?count=500&state=NEW&state=UNPUBLISHED", SignedInUser.ProLexicographer);
            titles.Should().Contain([$"{Prefix}listnew", $"{Prefix}listunp"]).And.NotContain($"{Prefix}listpub");

            var count = await Count("/api/v1/words/count?state=NEW&state=UNPUBLISHED", SignedInUser.ProLexicographer);
            var newOnly = await Count("/api/v1/words/count?state=NEW", SignedInUser.ProLexicographer);
            count.Should().BeGreaterThan(newOnly);
        }

        [Fact]
        public async Task Unpublishing_takes_the_word_off_the_recently_published_list()
        {
            await Seed($"{Prefix}recentunp", State.NEW);
            (await Send(HttpMethod.Post, $"/api/v1/words/search/indexes/{Prefix}recentunp", SignedInUser.ProLexicographer))
                .StatusCode.Should().Be(HttpStatusCode.Created);
            (await RecentlyPublished()).Should().Contain($"{Prefix}recentunp");

            await Send(HttpMethod.Delete, $"/api/v1/words/search/indexes/{Prefix}recentunp", SignedInUser.ProLexicographer);

            (await RecentlyPublished()).Should().NotContain($"{Prefix}recentunp");
        }

        // ---------- Soft delete ----------

        [Fact]
        public async Task Soft_delete_renames_and_moves_the_word_to_Deleted_keeping_its_data()
        {
            await Seed($"{Prefix}sd", State.PUBLISHED);

            var response = await SoftDelete($"{Prefix}sd", "A duplicate of another entry", SignedInUser.ProLexicographer);

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            (await Json(response)).GetProperty("title").GetString().Should().Be($"{Prefix}sd-Deleted");

            (await Load($"{Prefix}sd")).Should().BeNull();
            var stored = await Load($"{Prefix}sd-Deleted");
            stored!.State.Should().Be(State.DELETED);
            stored.Definitions.Should().ContainSingle(d => d.Content == "a test word");
            stored.Modified.Should().BeNull();
            stored.Modifiers.Should().BeEmpty();
            stored.SoftDeletion!.OriginalTitle.Should().Be($"{Prefix}sd");
            stored.SoftDeletion.Comment.Should().Be("A duplicate of another entry");
            stored.SoftDeletion.DeletedBy.Should().Be(SignedInUser.ProLexicographer);
            stored.SoftDeletion.DeletedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
            stored.SoftDeletion.Dismissed.Should().BeFalse();
        }

        [Fact]
        public async Task Soft_delete_picks_the_next_free_title()
        {
            await Seed($"{Prefix}clash", State.NEW);
            await Seed($"{Prefix}clash-Deleted", State.DELETED);

            var response = await SoftDelete($"{Prefix}clash", "Second copy", Admin);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await Load($"{Prefix}clash-Deleted-2"))!.State.Should().Be(State.DELETED);
        }

        [Fact]
        public async Task Soft_delete_renames_a_pending_edit_too()
        {
            await Seed($"{Prefix}draft", State.MODIFIED, modified: new WordEntry { Title = $"{Prefix}draft", State = State.MODIFIED });

            (await SoftDelete($"{Prefix}draft", "Not a real word", Admin)).StatusCode.Should().Be(HttpStatusCode.OK);

            (await Load($"{Prefix}draft-Deleted"))!.Modified!.Title.Should().Be($"{Prefix}draft-Deleted");
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task Soft_delete_needs_a_comment(string comment)
        {
            await Seed($"{Prefix}nocomment", State.NEW);

            var response = await SoftDelete($"{Prefix}nocomment", comment, SignedInUser.ProLexicographer);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Load($"{Prefix}nocomment"))!.State.Should().Be(State.NEW);
        }

        [Theory]
        [InlineData(SignedInUser.BasicLexicographer, HttpStatusCode.Forbidden)]
        [InlineData(Anonymous, HttpStatusCode.Unauthorized)]
        public async Task Only_pro_lexicographers_and_admins_can_soft_delete(string user, HttpStatusCode expected)
        {
            await Seed($"{Prefix}denied", State.NEW);

            (await SoftDelete($"{Prefix}denied", "No", user)).StatusCode.Should().Be(expected);
            (await Load($"{Prefix}denied"))!.State.Should().Be(State.NEW);
        }

        [Fact]
        public async Task Soft_delete_takes_the_word_off_the_recently_published_list()
        {
            await Seed($"{Prefix}recentsd", State.NEW);
            await Send(HttpMethod.Post, $"/api/v1/words/search/indexes/{Prefix}recentsd", SignedInUser.ProLexicographer);
            (await RecentlyPublished()).Should().Contain($"{Prefix}recentsd");

            await SoftDelete($"{Prefix}recentsd", "Wrong entry", SignedInUser.ProLexicographer);

            (await RecentlyPublished()).Should().NotContain($"{Prefix}recentsd");
        }

        [Fact]
        public async Task A_deleted_word_cannot_be_published()
        {
            await Seed($"{Prefix}nopub-Deleted", State.DELETED);

            var single = await Send(HttpMethod.Post, $"/api/v1/words/search/indexes/{Prefix}nopub-Deleted", Admin);
            var batch = await Send(HttpMethod.Post, "/api/v1/words/search/indexes/batch", Admin, new[] { $"{Prefix}nopub-Deleted" });

            single.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            batch.IsSuccessStatusCode.Should().BeFalse();
            (await Load($"{Prefix}nopub-Deleted"))!.State.Should().Be(State.DELETED);
        }

        // ---------- Hiding Deleted words ----------

        [Theory]
        [InlineData(SignedInUser.BasicLexicographer)]
        [InlineData(SignedInUser.ProLexicographer)]
        public async Task Deleted_words_are_left_out_of_unfiltered_lists(string user)
        {
            await Seed($"{Prefix}hidden-Deleted", State.DELETED);

            (await ListTitles("/api/v1/words?count=500", user)).Should().NotContain($"{Prefix}hidden-Deleted");
            var all = await Send(HttpMethod.Get, "/api/v1/words?all=true", user);
            (await all.Content.ReadAsStringAsync()).Should().NotContain($"{Prefix}hidden-Deleted");
        }

        [Fact]
        public async Task Deleted_words_are_left_out_of_counts()
        {
            var countBefore = await Count("/api/v1/words/count", SignedInUser.ProLexicographer);
            var metaBefore = await TotalWords();

            await Seed($"{Prefix}uncounted-Deleted", State.DELETED);

            (await Count("/api/v1/words/count", SignedInUser.ProLexicographer)).Should().Be(countBefore);
            (await TotalWords()).Should().Be(metaBefore);
        }

        [Fact]
        public async Task Meta_counts_unpublished_words()
        {
            var before = await Meta("totalUnpublishedWords");
            await Seed($"{Prefix}metaunp", State.UNPUBLISHED);
            (await Meta("totalUnpublishedWords")).Should().Be(before + 1);
        }

        [Theory]
        [InlineData(SignedInUser.ProLexicographer, HttpStatusCode.NotFound)]
        [InlineData(Anonymous, HttpStatusCode.Unauthorized)]
        [InlineData(Admin, HttpStatusCode.OK)]
        public async Task Only_admins_can_open_a_deleted_word(string user, HttpStatusCode expected)
        {
            await Seed($"{Prefix}open-Deleted", State.DELETED);

            (await Send(HttpMethod.Get, $"/api/v1/words/{Prefix}open-Deleted", user)).StatusCode.Should().Be(expected);
        }

        [Theory]
        [InlineData(SignedInUser.ProLexicographer, HttpStatusCode.Forbidden)]
        [InlineData(Anonymous, HttpStatusCode.Unauthorized)]
        public async Task Only_admins_can_list_by_the_Deleted_state(string user, HttpStatusCode expected)
        {
            (await Send(HttpMethod.Get, "/api/v1/words?state=DELETED", user)).StatusCode.Should().Be(expected);
            (await Send(HttpMethod.Get, "/api/v1/words/count?state=DELETED", user)).StatusCode.Should().Be(expected);
        }

        // ---------- Admins' review list ----------

        [Fact]
        public async Task Admins_list_soft_deleted_words_and_dismiss_them()
        {
            await Seed($"{Prefix}review", State.PUBLISHED);
            await SoftDelete($"{Prefix}review", "Misspelt", SignedInUser.ProLexicographer);

            var listed = await SoftDeletedList(dismissed: false);
            var entry = listed.Single(w => w.GetProperty("word").GetString() == $"{Prefix}review-Deleted");
            var softDeletion = entry.GetProperty("softDeletion");
            softDeletion.GetProperty("comment").GetString().Should().Be("Misspelt");
            softDeletion.GetProperty("originalTitle").GetString().Should().Be($"{Prefix}review");
            softDeletion.GetProperty("deletedBy").GetString().Should().Be(SignedInUser.ProLexicographer);

            var dismiss = await Send(HttpMethod.Post, $"/api/v1/words/{Prefix}review-Deleted/dismiss", Admin);
            dismiss.StatusCode.Should().Be(HttpStatusCode.OK, await dismiss.Content.ReadAsStringAsync());

            (await SoftDeletedList(dismissed: false)).Select(Title).Should().NotContain($"{Prefix}review-Deleted");
            (await SoftDeletedList(dismissed: true)).Select(Title).Should().Contain($"{Prefix}review-Deleted");
            var stored = await Load($"{Prefix}review-Deleted");
            stored!.State.Should().Be(State.DELETED);
            stored.SoftDeletion!.Dismissed.Should().BeTrue();
            stored.SoftDeletion.DismissedBy.Should().Be(SignedInAdmin.Email);
        }

        [Fact]
        public async Task Admins_can_permanently_delete_a_soft_deleted_word()
        {
            await Seed($"{Prefix}purge-Deleted", State.DELETED);

            (await Send(HttpMethod.Delete, $"/api/v1/words/{Prefix}purge-Deleted", Admin)).StatusCode.Should().Be(HttpStatusCode.OK);

            (await Load($"{Prefix}purge-Deleted")).Should().BeNull();
        }

        [Fact]
        public async Task Only_admins_can_review_soft_deleted_words()
        {
            await Seed($"{Prefix}notyours-Deleted", State.DELETED);

            (await Send(HttpMethod.Get, "/api/v1/words/soft-deleted", SignedInUser.ProLexicographer))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(HttpMethod.Post, $"/api/v1/words/{Prefix}notyours-Deleted/dismiss", SignedInUser.ProLexicographer))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Send(HttpMethod.Delete, $"/api/v1/words/{Prefix}notyours-Deleted", SignedInUser.ProLexicographer))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // ---------- helpers ----------

        private Task Seed(string title, State state, WordEntry? modified = null) =>
            Words.InsertOneAsync(new WordEntry
            {
                Id = ObjectId.GenerateNewId().ToString(),
                Title = title,
                State = state,
                Modified = modified,
                Definitions = [new Definition { Content = "a test word", EnglishTranslation = "test" }],
                SoftDeletion = state == State.DELETED
                    ? new SoftDeletion { OriginalTitle = title, Comment = "seeded", DeletedBy = "seed", DeletedAt = DateTime.UtcNow }
                    : null
            });

        private async Task<WordEntry?> Load(string title) =>
            await Words.Find(w => w.Title == title).FirstOrDefaultAsync();

        private Task<HttpResponseMessage> SoftDelete(string title, string comment, string user) =>
            Send(HttpMethod.Post, $"/api/v1/words/{title}/soft-delete", user, new { comment });

        private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string user, object? body = null)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.Host = Host;
            if (user == Admin)
            {
                request.SignIn();
            }
            else if (user != Anonymous)
            {
                request.SignInAs(user);
            }
            if (body != null)
            {
                request.Content = JsonContent.Create(body);
            }
            return await _client.SendAsync(request);
        }

        private static async Task<JsonElement> Json(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            response.IsSuccessStatusCode.Should().BeTrue(body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }

        private static string? Title(JsonElement word) => word.GetProperty("word").GetString();

        private async Task<List<string?>> ListTitles(string url, string user) =>
            (await Json(await Send(HttpMethod.Get, url, user))).EnumerateArray().Select(Title).ToList();

        private async Task<long> Count(string url, string user) =>
            (await Json(await Send(HttpMethod.Get, url, user))).GetProperty("totalCount").GetInt64();

        private async Task<long> Meta(string property) =>
            (await Json(await Send(HttpMethod.Get, "/api/v1/words/meta", Admin))).GetProperty(property).GetInt64();

        private Task<long> TotalWords() => Meta("totalWords");

        private async Task<List<string?>> RecentlyPublished() =>
            (await Json(await Send(HttpMethod.Get, "/api/v1/words/search/activity?q=index", Anonymous)))
                .EnumerateArray().Select(e => e.GetString()).ToList();

        private async Task<List<JsonElement>> SoftDeletedList(bool dismissed) =>
            (await Json(await Send(HttpMethod.Get, $"/api/v1/words/soft-deleted?count=500&dismissed={dismissed.ToString().ToLowerInvariant()}", Admin)))
                .GetProperty("words").EnumerateArray().ToList();
    }
}
