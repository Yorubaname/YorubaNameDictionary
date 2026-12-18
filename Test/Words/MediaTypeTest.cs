using YorubaOrganization.Core.Enums;
using Xunit;

namespace Test.Words
{
    public class MediaTypeTest
    {
        [Theory]
        [InlineData(MediaType.UNKNOWN, 0)]
        [InlineData(MediaType.IMAGE, 1)]
        [InlineData(MediaType.AUDIO, 2)]
        [InlineData(MediaType.VIDEO, 3)]
        [InlineData(MediaType.ARTICLE, 4)]
        [InlineData(MediaType.YOUTUBE, 5)]
        [InlineData(MediaType.TIKTOK, 6)]
        [InlineData(MediaType.INSTAGRAM, 7)]
        [InlineData(MediaType.FACEBOOK, 8)]
        [InlineData(MediaType.X, 9)]
        [InlineData(MediaType.VIDEO_FILE, 10)]
        [InlineData(MediaType.LINK, 11)]
        public void StoredIntegersAreStable(MediaType value, int expected)
        {
            Assert.Equal(expected, (int)value);
        }
    }
}
