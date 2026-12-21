using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Words.Core.Repositories;
using Words.Core.Utilities;

namespace Infrastructure.Media
{
    public class MediaThumbnailsConfig
    {
        /// <summary>
        /// Lets the fetcher reach private and loopback addresses. Off in production: editors paste the links,
        /// so without this guard a link could make the API call internal services. Tests turn it on.
        /// </summary>
        public bool AllowPrivateNetworks { get; set; }
    }

    /// <summary>Downloads thumbnails for media links. Uses the named client <see cref="HttpClientName"/>.</summary>
    public class MediaThumbnailFetcher(IHttpClientFactory httpClientFactory, ILogger<MediaThumbnailFetcher> logger) : IMediaThumbnailFetcher
    {
        public const string HttpClientName = "MediaThumbnails";
        public const int MaxStoredBytes = 200 * 1024;
        private const int MaxJsonBytes = 64 * 1024;

        public async Task<FetchedThumbnail?> FetchAsync(MediaThumbnailPlan plan, CancellationToken cancellationToken = default)
        {
            if (plan.Url is null) return null;
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                var imageUrl = plan.Kind switch
                {
                    ThumbnailSourceKind.DirectImage => plan.Url,
                    ThumbnailSourceKind.OEmbed => await ReadOEmbedThumbnailUrl(client, plan.Url, cancellationToken),
                    _ => null,
                };
                if (imageUrl is null || !IsHttp(imageUrl)) return null;

                using var response = await client.GetAsync(imageUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!response.IsSuccessStatusCode) return null;
                var bytes = await ReadAtMost(response.Content, MaxStoredBytes, cancellationToken);
                var contentType = bytes is null ? null : ImageSniffer.ContentType(bytes);
                return contentType is null ? null : new FetchedThumbnail(contentType, bytes!);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
            {
                logger.LogInformation("MediaThumbnail.FetchFailed url={Url} error={Error}", plan.Url, ex.Message);
                return null;
            }
        }

        private static async Task<string?> ReadOEmbedThumbnailUrl(HttpClient client, string url, CancellationToken ct)
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            var bytes = await ReadAtMost(response.Content, MaxJsonBytes, ct);
            if (bytes is null) return null;
            using var json = JsonDocument.Parse(bytes);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("thumbnail_url", out var thumb)
                && thumb.ValueKind == JsonValueKind.String
                ? thumb.GetString()
                : null;
        }

        private static bool IsHttp(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

        /// <summary>The body, or null when it is longer than <paramref name="limit"/> bytes.</summary>
        private static async Task<byte[]?> ReadAtMost(HttpContent content, int limit, CancellationToken ct)
        {
            if (content.Headers.ContentLength is long declared && declared > limit) return null;
            await using var stream = await content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > limit) return null;
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }

        /// <summary>The handler for the named client: short timeouts, few redirects, and no private addresses.</summary>
        public static SocketsHttpHandler CreateHandler(bool allowPrivateNetworks) => new()
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            UseCookies = false,
            // Checked on every connection, including after redirects, against the address actually dialled.
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                var address = addresses.FirstOrDefault(a => allowPrivateNetworks || !IsPrivate(a))
                    ?? throw new HttpRequestException($"Refusing to fetch from a private address ({context.DnsEndPoint.Host}).");
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        public static void ConfigureClient(HttpClient client)
        {
            client.Timeout = TimeSpan.FromSeconds(8);
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MediaThumbnailFetcher", "1.0"));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json", 0.9));
        }

        public static bool IsPrivate(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return true;
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                var b6 = address.GetAddressBytes();
                return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || (b6[0] & 0xFE) == 0xFC; // fc00::/7
            }
            var b = address.GetAddressBytes();
            return b[0] switch
            {
                0 or 10 or 127 => true,
                100 => b[1] >= 64 && b[1] <= 127,          // 100.64.0.0/10 carrier-grade NAT
                169 => b[1] == 254,                         // link-local, incl. cloud metadata
                172 => b[1] >= 16 && b[1] <= 31,
                192 => b[1] == 168 || (b[1] == 0 && b[2] == 0),
                198 => b[1] == 18 || b[1] == 19,            // benchmarking
                >= 224 => true,                             // multicast and reserved
                _ => false,
            };
        }
    }

    /// <summary>Identifies an image from its first bytes; the Content-Type header isn't trusted.</summary>
    public static class ImageSniffer
    {
        public static string? ContentType(ReadOnlySpan<byte> data)
        {
            if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
            if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
            if (data.Length >= 6 && (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8))) return "image/gif";
            if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
            return null;
        }
    }
}
