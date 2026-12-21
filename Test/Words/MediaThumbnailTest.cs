using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Application.Services.Words;
using FluentAssertions;
using Infrastructure.Media;
using Microsoft.Extensions.Logging.Abstractions;
using Words.Core.Entities;
using Words.Core.Repositories;
using Words.Core.Utilities;
using Xunit;
using YorubaOrganization.Core.Enums;

namespace Test.Words
{
    /// <summary>YDICT-114: thumbnails are fetched once, stored, and served from our own server.</summary>
    public class MediaThumbnailTest
    {
        private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1];

        // ---- Plan: where a link's thumbnail comes from ----

        [Theory]
        [InlineData("https://www.youtube.com/watch?v=mlrstLMJbDk")]
        [InlineData("https://youtu.be/mlrstLMJbDk")]
        public void Plan_YouTube_UsesTheVideoStill(string link)
        {
            MediaThumbnailPlan.For(link, MediaType.YOUTUBE).Should().Be(
                new MediaThumbnailPlan(ThumbnailSourceKind.DirectImage, "https://i.ytimg.com/vi/mlrstLMJbDk/hqdefault.jpg"));
        }

        [Fact]
        public void Plan_TikTok_UsesOEmbed()
        {
            var link = "https://www.tiktok.com/@name/video/7234567890123456789";
            MediaThumbnailPlan.For(link, MediaType.TIKTOK).Should().Be(
                new MediaThumbnailPlan(ThumbnailSourceKind.OEmbed, "https://www.tiktok.com/oembed?url=" + Uri.EscapeDataString(link)));
        }

        [Theory]
        [InlineData("https://www.instagram.com/p/Cabc123/", MediaType.INSTAGRAM)]
        [InlineData("https://www.facebook.com/name/posts/123", MediaType.FACEBOOK)]
        [InlineData("https://x.com/name/status/123", MediaType.X)]
        public void Plan_PlatformsWithoutAThumbnailSource_AreUnavailable(string link, MediaType type)
        {
            MediaThumbnailPlan.For(link, type).Kind.Should().Be(ThumbnailSourceKind.Unavailable);
        }

        [Fact]
        public void Plan_Image_UsesTheImageItself()
        {
            MediaThumbnailPlan.For(" https://example.com/a.jpg ", MediaType.IMAGE).Should().Be(
                new MediaThumbnailPlan(ThumbnailSourceKind.DirectImage, "https://example.com/a.jpg"));
        }

        [Theory]
        [InlineData("https://example.com/a.mp3", MediaType.AUDIO)]
        [InlineData("https://example.com/a.mp4", MediaType.VIDEO_FILE)]
        [InlineData("https://example.com/page", MediaType.LINK)]
        [InlineData("https://www.youtube.com/", MediaType.YOUTUBE)] // fails inspection
        [InlineData("not a link", null)]
        public void Plan_OtherLinks_AreNotApplicable(string link, MediaType? type)
        {
            MediaThumbnailPlan.For(link, type).Kind.Should().Be(ThumbnailSourceKind.NotApplicable);
        }

        // ---- Key ----

        [Fact]
        public void Key_IsHexSha256OfTheTrimmedLink()
        {
            var key = MediaThumbnailKey.For(" https://example.com/a.jpg\n");
            key.Should().Be(MediaThumbnailKey.For("https://example.com/a.jpg")).And.HaveLength(64);
            MediaThumbnailKey.IsValid(key).Should().BeTrue();
            MediaThumbnailKey.IsValid(key.ToUpperInvariant()).Should().BeFalse();
            MediaThumbnailKey.IsValid("../etc").Should().BeFalse();
        }

        // ---- Image sniffing and address guard ----

        [Fact]
        public void Sniffer_RecognisesImagesByTheirBytes()
        {
            ImageSniffer.ContentType(Jpeg).Should().Be("image/jpeg");
            ImageSniffer.ContentType(Png).Should().Be("image/png");
            ImageSniffer.ContentType("GIF89a.."u8).Should().Be("image/gif");
            ImageSniffer.ContentType("RIFF\0\0\0\0WEBPVP8 "u8).Should().Be("image/webp");
            ImageSniffer.ContentType("<html>"u8).Should().BeNull();
        }

        [Theory]
        [InlineData("127.0.0.1", true)]
        [InlineData("10.1.2.3", true)]
        [InlineData("172.20.0.5", true)]
        [InlineData("192.168.1.1", true)]
        [InlineData("169.254.169.254", true)]
        [InlineData("100.64.0.1", true)]
        [InlineData("0.0.0.0", true)]
        [InlineData("::1", true)]
        [InlineData("fd00::1", true)]
        [InlineData("fe80::1", true)]
        [InlineData("::ffff:10.0.0.1", true)]
        [InlineData("8.8.8.8", false)]
        [InlineData("172.32.0.1", false)]
        [InlineData("2001:4860:4860::8888", false)]
        public void IsPrivate_BlocksInternalAddresses(string address, bool expected)
        {
            MediaThumbnailFetcher.IsPrivate(IPAddress.Parse(address)).Should().Be(expected);
        }

        [Fact]
        public async Task RealHandler_RefusesLoopback()
        {
            using var client = new HttpClient(MediaThumbnailFetcher.CreateHandler(allowPrivateNetworks: false));
            var act = () => client.GetAsync("http://127.0.0.1:9/");
            (await act.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().Contain("private address");
        }

        // ---- Fetcher ----

        [Fact]
        public async Task Fetch_DirectImage_ReturnsSniffedType()
        {
            var fetcher = Fetcher(_ => Ok(Png, "image/jpeg")); // header is wrong; bytes win
            var result = await fetcher.FetchAsync(new(ThumbnailSourceKind.DirectImage, "https://example.com/a.png"));
            result!.ContentType.Should().Be("image/png");
            result.Data.Should().Equal(Png);
        }

        [Fact]
        public async Task Fetch_OEmbed_FollowsThumbnailUrl()
        {
            var fetcher = Fetcher(req => req.RequestUri!.Host == "www.tiktok.com"
                ? Ok(Encoding.UTF8.GetBytes("{\"thumbnail_url\":\"https://cdn.example/t.jpg\"}"), "application/json")
                : req.RequestUri!.ToString() == "https://cdn.example/t.jpg" ? Ok(Jpeg, "image/jpeg") : new HttpResponseMessage(HttpStatusCode.NotFound));
            var result = await fetcher.FetchAsync(MediaThumbnailPlan.For("https://www.tiktok.com/@a/video/123", MediaType.TIKTOK));
            result!.Data.Should().Equal(Jpeg);
        }

        [Fact]
        public async Task Fetch_OEmbedWithoutThumbnail_ReturnsNull()
        {
            var fetcher = Fetcher(_ => Ok("{\"title\":\"x\"}"u8.ToArray(), "application/json"));
            (await fetcher.FetchAsync(new(ThumbnailSourceKind.OEmbed, "https://www.tiktok.com/oembed?url=x"))).Should().BeNull();
        }

        [Fact]
        public async Task Fetch_NotAnImage_ReturnsNull()
        {
            var fetcher = Fetcher(_ => Ok("<html></html>"u8.ToArray(), "image/png"));
            (await fetcher.FetchAsync(new(ThumbnailSourceKind.DirectImage, "https://example.com/a.png"))).Should().BeNull();
        }

        [Fact]
        public async Task Fetch_TooLarge_ReturnsNull()
        {
            var big = Jpeg.Concat(new byte[MediaThumbnailFetcher.MaxStoredBytes]).ToArray();
            var fetcher = Fetcher(_ => Ok(big, "image/jpeg"));
            (await fetcher.FetchAsync(new(ThumbnailSourceKind.DirectImage, "https://example.com/a.jpg"))).Should().BeNull();
        }

        [Fact]
        public async Task Fetch_Error404OrTimeout_ReturnsNull()
        {
            (await Fetcher(_ => new HttpResponseMessage(HttpStatusCode.NotFound))
                .FetchAsync(new(ThumbnailSourceKind.DirectImage, "https://example.com/a.jpg"))).Should().BeNull();
            (await Fetcher(_ => throw new TaskCanceledException("timeout"))
                .FetchAsync(new(ThumbnailSourceKind.DirectImage, "https://example.com/a.jpg"))).Should().BeNull();
        }

        // ---- Service ----

        [Fact]
        public async Task Ensure_StoresFoundThumbnail_AndDoesNotFetchAgain()
        {
            var repo = new FakeRepo();
            var fetcher = new CountingFetcher(new FetchedThumbnail("image/png", Png));
            var service = new MediaThumbnailService(repo, fetcher, NullLogger<MediaThumbnailService>.Instance);
            var link = "https://example.com/a.png";

            (await service.EnsureAsync(link, MediaType.IMAGE)).Should().Be(ThumbnailState.Found);
            (await service.EnsureAsync(link, MediaType.IMAGE)).Should().Be(ThumbnailState.Found);

            fetcher.Calls.Should().Be(1);
            var stored = repo.Items[MediaThumbnailKey.For(link)];
            stored.Status.Should().Be(MediaThumbnailStatus.Found);
            stored.Data.Should().Equal(Png);
            (await service.GetFoundAsync(stored.Id))!.ContentType.Should().Be("image/png");
        }

        [Fact]
        public async Task Ensure_NotFound_IsRetriedOnlyAfterADay()
        {
            var repo = new FakeRepo();
            var fetcher = new CountingFetcher(null);
            var service = new MediaThumbnailService(repo, fetcher, NullLogger<MediaThumbnailService>.Instance);
            var link = "https://example.com/a.png";

            (await service.EnsureAsync(link, MediaType.IMAGE)).Should().Be(ThumbnailState.NotFound);
            (await service.EnsureAsync(link, MediaType.IMAGE)).Should().Be(ThumbnailState.NotFound);
            fetcher.Calls.Should().Be(1);

            repo.Items[MediaThumbnailKey.For(link)].FetchedAt = DateTime.UtcNow - TimeSpan.FromDays(2);
            await service.EnsureAsync(link, MediaType.IMAGE);
            fetcher.Calls.Should().Be(2);
            (await service.GetFoundAsync(MediaThumbnailKey.For(link))).Should().BeNull();
        }

        [Fact]
        public async Task Ensure_UnavailablePlatform_StoresNotFoundWithoutFetching()
        {
            var repo = new FakeRepo();
            var fetcher = new CountingFetcher(new FetchedThumbnail("image/png", Png));
            var service = new MediaThumbnailService(repo, fetcher, NullLogger<MediaThumbnailService>.Instance);

            (await service.EnsureAsync("https://x.com/a/status/1", MediaType.X)).Should().Be(ThumbnailState.NotFound);
            fetcher.Calls.Should().Be(0);
        }

        [Fact]
        public async Task Ensure_AudioLink_IsNotApplicable_AndStoresNothing()
        {
            var repo = new FakeRepo();
            var service = new MediaThumbnailService(repo, new CountingFetcher(null), NullLogger<MediaThumbnailService>.Instance);
            (await service.EnsureAsync("https://example.com/a.mp3", MediaType.AUDIO)).Should().Be(ThumbnailState.NotApplicable);
            repo.Items.Should().BeEmpty();
        }

        [Fact]
        public async Task Backfill_CountsEachDistinctLinkOnce()
        {
            var repo = new FakeRepo();
            var fetcher = new CountingFetcher(new FetchedThumbnail("image/png", Png));
            var service = new MediaThumbnailService(repo, fetcher, NullLogger<MediaThumbnailService>.Instance);

            var result = await service.BackfillAsync([
                ("https://example.com/a.png", MediaType.IMAGE),
                (" https://example.com/a.png", MediaType.IMAGE),
                ("https://x.com/a/status/1", MediaType.X),
                ("https://example.com/a.mp3", MediaType.AUDIO),
            ]);

            result.Should().Be(new MediaThumbnailBackfillResult(3, 1, 1, 1));
            (await service.BackfillAsync([("https://example.com/a.png", MediaType.IMAGE)])).Found.Should().Be(1);
            fetcher.Calls.Should().Be(1);
        }

        [Fact]
        public async Task FoundIds_IgnoresInvalidAndMissingIds()
        {
            var repo = new FakeRepo();
            var service = new MediaThumbnailService(repo, new CountingFetcher(new FetchedThumbnail("image/png", Png)), NullLogger<MediaThumbnailService>.Instance);
            await service.EnsureAsync("https://example.com/a.png", MediaType.IMAGE);
            var id = MediaThumbnailKey.For("https://example.com/a.png");

            (await service.FoundIdsAsync([id, MediaThumbnailKey.For("https://example.com/b.png"), "nope"]))
                .Should().BeEquivalentTo([id]);
        }

        // ---- helpers ----

        private static HttpResponseMessage Ok(byte[] body, string contentType)
        {
            var content = new ByteArrayContent(body);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }

        private static MediaThumbnailFetcher Fetcher(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
            new(new SingleClientFactory(new HttpClient(new StubHandler(respond))), NullLogger<MediaThumbnailFetcher>.Instance);

        private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(respond(request));
        }

        private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => client;
        }

        private sealed class CountingFetcher(FetchedThumbnail? result) : IMediaThumbnailFetcher
        {
            public int Calls { get; private set; }
            public Task<FetchedThumbnail?> FetchAsync(MediaThumbnailPlan plan, CancellationToken cancellationToken = default)
            {
                Calls++;
                return Task.FromResult(result);
            }
        }

        private sealed class FakeRepo : IMediaThumbnailRepository
        {
            public Dictionary<string, MediaThumbnail> Items { get; } = [];
            public Task<MediaThumbnail?> GetInfoAsync(string id) => Task.FromResult(Items.GetValueOrDefault(id));
            public Task<MediaThumbnail?> GetAsync(string id) => Task.FromResult(Items.GetValueOrDefault(id));
            public Task<List<MediaThumbnail>> GetInfosAsync(IEnumerable<string> ids) =>
                Task.FromResult(ids.Where(Items.ContainsKey).Select(i => Items[i]).ToList());
            public Task SaveAsync(MediaThumbnail thumbnail) { Items[thumbnail.Id] = thumbnail; return Task.CompletedTask; }
        }
    }
}
