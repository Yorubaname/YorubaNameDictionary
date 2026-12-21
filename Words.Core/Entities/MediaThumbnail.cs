namespace Words.Core.Entities
{
    public enum MediaThumbnailStatus { Found, NotFound }

    /// <summary>
    /// A media link's thumbnail, fetched once and served from our own server so entry pages
    /// make no third-party requests. Keyed by <see cref="Utilities.MediaThumbnailKey"/> of the link.
    /// </summary>
    public class MediaThumbnail
    {
        public string Id { get; set; } = string.Empty;
        public string Link { get; set; } = string.Empty;
        public MediaThumbnailStatus Status { get; set; }
        public string? ContentType { get; set; }
        public byte[]? Data { get; set; }
        public DateTime FetchedAt { get; set; }
    }
}
