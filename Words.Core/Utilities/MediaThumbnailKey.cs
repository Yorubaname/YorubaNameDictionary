using System.Security.Cryptography;
using System.Text;

namespace Words.Core.Utilities
{
    /// <summary>The id a media link's thumbnail is stored and served under: hex SHA-256 of the trimmed link.</summary>
    public static class MediaThumbnailKey
    {
        public static string For(string link) =>
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(link.Trim())));

        public static bool IsValid(string? id) =>
            id is { Length: 64 } && id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    }
}
