using Words.Core.Utilities;
using YorubaOrganization.Core.Enums;
using Xunit;

namespace Test.Words
{
    public class MediaLinkInspectorTest
    {
        private const string YtId = "mlrstLMJbDk";
        private const string YtEmbed = "https://www.youtube-nocookie.com/embed/" + YtId;

        [Theory]
        [InlineData("https://www.youtube.com/watch?v=mlrstLMJbDk")]
        [InlineData("https://www.youtube.com/shorts/mlrstLMJbDk")]
        [InlineData("https://www.youtube.com/embed/mlrstLMJbDk")]
        [InlineData("https://www.youtube.com/live/mlrstLMJbDk")]
        [InlineData("https://youtu.be/mlrstLMJbDk")]
        [InlineData("https://m.youtube.com/watch?v=mlrstLMJbDk")]
        public void Inspect_DetectsYouTubeForms(string link)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Equal(MediaType.YOUTUBE, r.DetectedSource);
            Assert.True(r.SourceLocked);
            Assert.Null(r.Error);
            Assert.Equal(MediaRenderKind.Iframe, r.Render!.Kind);
            Assert.Equal(YtEmbed, r.Render.Url);
            Assert.Equal("YouTube", r.Render.Platform);
            Assert.Equal(FrameShape.Landscape, r.Render.Shape);
        }

        [Theory]
        [InlineData("https://www.youtube.com/watch?v=mlrstLMJbDk&t=30s&list=PL1")]
        [InlineData("https://www.youtube.com/watch?list=PL1&v=mlrstLMJbDk")]
        [InlineData("https://youtu.be/mlrstLMJbDk?si=abc")]
        public void Inspect_YouTubeIgnoresExtraParameters(string link)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Null(r.Error);
            Assert.Equal(YtEmbed, r.Render!.Url);
        }

        [Theory]
        [InlineData("https://www.youtube.com/watch?v=mlrstLMJbDk%0A")]
        [InlineData("https://youtu.be/mlrstLMJbDk%0A")]
        [InlineData("https://www.youtube.com/shorts/mlrstLMJbDk%0A")]
        public void Inspect_YouTubeIdWithTrailingNewlineIsNotEmbedded(string link)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.NotNull(r.Error);
            Assert.Equal(MediaRenderKind.Link, r.Render!.Kind);
        }

        [Fact]
        public void Inspect_YouTubeChannelPageIsRejected()
        {
            var link = "https://www.youtube.com/@somechannel";
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Equal(MediaType.YOUTUBE, r.DetectedSource);
            Assert.True(r.SourceLocked);
            Assert.NotNull(r.Error);
            Assert.Equal(MediaRenderKind.Link, r.Render!.Kind);
            Assert.Equal(link, r.Render.Url);
        }

        [Fact]
        public void Inspect_TikTok()
        {
            var r = MediaLinkInspector.Inspect("https://www.tiktok.com/@user/video/7300000000000000000", null);
            Assert.Equal(MediaType.TIKTOK, r.DetectedSource);
            Assert.Null(r.Error);
            Assert.Equal("https://www.tiktok.com/player/v1/7300000000000000000", r.Render!.Url);
            Assert.Equal(FrameShape.Portrait, r.Render.Shape);

            foreach (var host in new[] { "vm", "vt" })
            {
                var link = $"https://{host}.tiktok.com/ZMabc/";
                var s = MediaLinkInspector.Inspect(link, null);
                Assert.Equal(MediaType.TIKTOK, s.DetectedSource);
                Assert.True(s.SourceLocked);
                Assert.Contains("full TikTok video link", s.Error);
                Assert.Equal(MediaRenderKind.Link, s.Render!.Kind);
                Assert.Equal(link, s.Render.Url);
            }
        }

        [Theory]
        [InlineData("https://www.instagram.com/p/C0abc_1-/")]
        [InlineData("https://www.instagram.com/reel/C0abc_1-/")]
        [InlineData("https://www.instagram.com/tv/C0abc_1-/")]
        public void Inspect_Instagram(string link)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Equal(MediaType.INSTAGRAM, r.DetectedSource);
            Assert.Null(r.Error);
            Assert.Equal("https://www.instagram.com/p/C0abc_1-/embed", r.Render!.Url);
            Assert.Equal(FrameShape.Portrait, r.Render.Shape);
        }

        [Theory]
        [InlineData("https://www.facebook.com/user/videos/123/", "https://www.facebook.com/plugins/video.php?href=https%3A%2F%2Fwww.facebook.com%2Fuser%2Fvideos%2F123%2F", FrameShape.Landscape)]
        [InlineData("https://fb.watch/abc/", "https://www.facebook.com/plugins/video.php?href=https%3A%2F%2Ffb.watch%2Fabc%2F", FrameShape.Landscape)]
        [InlineData("https://web.facebook.com/user/posts/pfbid0x", "https://www.facebook.com/plugins/post.php?href=https%3A%2F%2Fwww.facebook.com%2Fuser%2Fposts%2Fpfbid0x&width=350", FrameShape.Portrait)]
        public void Inspect_FacebookVideoVsPost(string link, string expected, FrameShape shape)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Equal(MediaType.FACEBOOK, r.DetectedSource);
            Assert.Null(r.Error);
            Assert.Equal(MediaRenderKind.Iframe, r.Render!.Kind);
            Assert.Equal(expected, r.Render.Url);
            Assert.Equal(shape, r.Render.Shape);
        }

        [Theory]
        [InlineData("https://x.com/user/status/20")]
        [InlineData("https://twitter.com/user/status/20")]
        public void Inspect_X(string link)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Equal(MediaType.X, r.DetectedSource);
            Assert.Null(r.Error);
            Assert.Equal("https://platform.twitter.com/embed/Tweet.html?id=20", r.Render!.Url);
            Assert.Equal(FrameShape.Portrait, r.Render.Shape);
            Assert.Equal("X (Twitter)", MediaLinkInspector.DisplayName(MediaType.X));
        }

        [Fact]
        public void DisplayName_UsesAgreedNames()
        {
            Assert.Equal("YouTube", MediaLinkInspector.DisplayName(MediaType.YOUTUBE));
            Assert.Equal("TikTok", MediaLinkInspector.DisplayName(MediaType.TIKTOK));
            Assert.Equal("Instagram", MediaLinkInspector.DisplayName(MediaType.INSTAGRAM));
            Assert.Equal("Facebook", MediaLinkInspector.DisplayName(MediaType.FACEBOOK));
            Assert.Equal("Image", MediaLinkInspector.DisplayName(MediaType.IMAGE));
            Assert.Equal("Audio file", MediaLinkInspector.DisplayName(MediaType.AUDIO));
            Assert.Equal("Video file", MediaLinkInspector.DisplayName(MediaType.VIDEO_FILE));
            Assert.Equal("Other link", MediaLinkInspector.DisplayName(MediaType.LINK));
        }

        [Fact]
        public void Inspect_TrimsAndIgnoresHostCase()
        {
            var r = MediaLinkInspector.Inspect("  HTTPS://WWW.YouTube.com/watch?v=mlrstLMJbDk  ", null);
            Assert.Equal(MediaType.YOUTUBE, r.DetectedSource);
            Assert.Null(r.Error);
            Assert.Equal(YtEmbed, r.Render!.Url);
        }

        [Theory]
        [InlineData("https://notyoutube.com/watch?v=x")]
        [InlineData("https://youtube.com.evil.example/watch?v=x")]
        public void Inspect_LookalikeHostIsNotPlatform(string link)
        {
            var r = MediaLinkInspector.Inspect(link, null);
            Assert.Null(r.DetectedSource);
            Assert.False(r.SourceLocked);
        }

        [Theory]
        [InlineData("https://example.com/a.JPG", MediaType.IMAGE)]
        [InlineData("https://example.com/a.jpeg", MediaType.IMAGE)]
        [InlineData("https://example.com/a.png", MediaType.IMAGE)]
        [InlineData("https://example.com/a.gif", MediaType.IMAGE)]
        [InlineData("https://example.com/a.webp?x=1", MediaType.IMAGE)]
        [InlineData("https://example.com/a.mp3", MediaType.AUDIO)]
        [InlineData("https://example.com/a.m4a", MediaType.AUDIO)]
        [InlineData("https://example.com/a.ogg", MediaType.AUDIO)]
        [InlineData("https://example.com/a.WAV", MediaType.AUDIO)]
        [InlineData("https://example.com/a.mp4", MediaType.VIDEO_FILE)]
        [InlineData("https://example.com/a.webm?t=1", MediaType.VIDEO_FILE)]
        [InlineData("https://example.com/a.mov", MediaType.VIDEO_FILE)]
        public void Inspect_SuggestsFromExtension(string link, MediaType expected)
        {
            Assert.Equal(expected, MediaLinkInspector.Inspect(link, null).SuggestedSource);
        }

        [Fact]
        public void Inspect_NoSuggestionForPlatformOrUnknownExtension()
        {
            Assert.Null(MediaLinkInspector.Inspect("https://www.youtube.com/watch?v=mlrstLMJbDk", null).SuggestedSource);
            Assert.Null(MediaLinkInspector.Inspect("https://example.com/page", null).SuggestedSource);
        }

        [Fact]
        public void Inspect_ChosenSourceRules()
        {
            var img = MediaLinkInspector.Inspect("https://example.com/a.jpg", MediaType.IMAGE);
            Assert.Null(img.Error);
            Assert.Equal(MediaRenderKind.Image, img.Render!.Kind);
            Assert.Equal("https://example.com/a.jpg", img.Render.Url);

            var wrong = MediaLinkInspector.Inspect("https://example.com/a.jpg", MediaType.YOUTUBE);
            Assert.Equal("This link isn't from YouTube.", wrong.Error);

            var yt = MediaLinkInspector.Inspect("https://www.youtube.com/watch?v=mlrstLMJbDk", MediaType.LINK);
            Assert.Contains("must be YouTube", yt.Error);
            Assert.Equal(MediaRenderKind.Iframe, yt.Render!.Kind);

            Assert.Null(MediaLinkInspector.Inspect("https://www.youtube.com/watch?v=mlrstLMJbDk", MediaType.YOUTUBE).Error);

            Assert.NotNull(MediaLinkInspector.Inspect("http://example.com/a.mp3", MediaType.AUDIO).Error);
            Assert.NotNull(MediaLinkInspector.Inspect("http://example.com/a.jpg", MediaType.IMAGE).Error);
            Assert.NotNull(MediaLinkInspector.Inspect("http://example.com/a.mp4", MediaType.VIDEO_FILE).Error);

            var http = MediaLinkInspector.Inspect("http://example.com/page", MediaType.LINK);
            Assert.Null(http.Error);
            Assert.Equal(MediaRenderKind.Link, http.Render!.Kind);

            var audio = MediaLinkInspector.Inspect("https://example.com/a.mp3", MediaType.AUDIO);
            Assert.Equal(MediaRenderKind.Audio, audio.Render!.Kind);
            var video = MediaLinkInspector.Inspect("https://example.com/a.mp4", MediaType.VIDEO_FILE);
            Assert.Equal(MediaRenderKind.Video, video.Render!.Kind);
            Assert.Equal(FrameShape.Landscape, video.Render.Shape);
        }

        [Theory]
        [InlineData("javascript:alert(1)")]
        [InlineData("data:text/html,x")]
        [InlineData("/relative")]
        [InlineData("not available")]
        [InlineData("")]
        [InlineData(null)]
        public void Inspect_RejectsNonHttpSchemes(string? link)
        {
            MediaType?[] sources = [null, MediaType.UNKNOWN, MediaType.IMAGE, MediaType.AUDIO, MediaType.VIDEO,
                MediaType.ARTICLE, MediaType.YOUTUBE, MediaType.TIKTOK, MediaType.INSTAGRAM, MediaType.FACEBOOK,
                MediaType.X, MediaType.VIDEO_FILE, MediaType.LINK];
            foreach (var source in sources)
            {
                var r = MediaLinkInspector.Inspect(link, source);
                Assert.NotNull(r.Error);
                Assert.Null(r.Render);
            }
        }

        [Theory]
        [InlineData(MediaType.VIDEO)]
        [InlineData(MediaType.ARTICLE)]
        [InlineData(MediaType.UNKNOWN)]
        public void Inspect_LegacyValuesRenderAsLink(MediaType legacy)
        {
            var r = MediaLinkInspector.Inspect("https://example.com/page", legacy);
            Assert.Null(r.Error);
            Assert.Equal(MediaRenderKind.Link, r.Render!.Kind);
            Assert.Equal("https://example.com/page", r.Render.Url);
        }

        [Fact]
        public void Inspect_PlatformChosenWithBadShapeGivesErrorAndLink()
        {
            var link = "https://www.youtube.com/@somechannel";
            var r = MediaLinkInspector.Inspect(link, MediaType.YOUTUBE);
            Assert.NotNull(r.Error);
            Assert.Equal(MediaRenderKind.Link, r.Render!.Kind);
            Assert.Equal(link, r.Render.Url);
        }

        [Fact]
        public void SourceLists_AreAsSpecified()
        {
            Assert.Equal([MediaType.YOUTUBE, MediaType.TIKTOK, MediaType.INSTAGRAM, MediaType.FACEBOOK, MediaType.X], MediaLinkInspector.PlatformSources);
            Assert.Equal([MediaType.IMAGE, MediaType.AUDIO, MediaType.VIDEO_FILE, MediaType.LINK], MediaLinkInspector.ChoosableSources);
        }
    }
}
