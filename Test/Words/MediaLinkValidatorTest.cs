using Application.Validation;
using Words.Core.Dto.Response;
using Xunit;
using YorubaOrganization.Core.Enums;

namespace Test.Words
{
    public class MediaLinkValidatorTest
    {
        private static readonly MediaLinkValidator Validator = new();
        private const string YouTube = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";
        private const string Jpg = "https://example.com/a.jpg";

        [Theory]
        [InlineData(YouTube, MediaType.YOUTUBE)]
        [InlineData(Jpg, MediaType.IMAGE)]
        [InlineData("https://example.com/page", MediaType.LINK)]
        public void Passes_WhenSourceMatches(string link, MediaType type) =>
            Assert.True(Validator.Validate(new MediaLinkDto(link, null, type)).IsValid);

        [Theory]
        [InlineData(YouTube, MediaType.LINK, "This link is from YouTube, so the source must be YouTube.")]
        [InlineData(Jpg, MediaType.YOUTUBE, "This link isn't from YouTube.")]
        [InlineData(Jpg, MediaType.VIDEO, "Choose a source for this link.")]
        [InlineData(Jpg, MediaType.UNKNOWN, "Choose a source for this link.")]
        [InlineData(Jpg, MediaType.ARTICLE, "Choose a source for this link.")]
        [InlineData("not available", MediaType.AUDIO, "Enter a full web link starting with https://")]
        [InlineData("https://vm.tiktok.com/ZMabc/", MediaType.TIKTOK,
            "Short TikTok links can't be shown. Open the video in TikTok and paste the full TikTok video link, such as https://www.tiktok.com/@name/video/123...")]
        public void Fails_WithOneError(string link, MediaType type, string message)
        {
            var result = Validator.Validate(new MediaLinkDto(link, null, type));

            Assert.False(result.IsValid);
            var error = Assert.Single(result.Errors);
            Assert.Equal(message, error.ErrorMessage);
        }

        [Fact]
        public void Fails_WhenPlatformLinkHasLegacySource()
        {
            var result = Validator.Validate(new MediaLinkDto(YouTube, null, MediaType.VIDEO));

            Assert.False(result.IsValid);
            Assert.Single(result.Errors);
        }
    }
}
