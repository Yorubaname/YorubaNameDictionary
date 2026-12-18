using System.Text.RegularExpressions;
using YorubaOrganization.Core.Enums;

namespace Words.Core.Utilities
{
    public enum MediaRenderKind { Iframe, Image, Audio, Video, Link }

    /// <summary>Landscape is 16:9.</summary>
    public enum FrameShape { None, Landscape, Portrait }

    public record MediaRender(MediaRenderKind Kind, string Url, string? Platform, FrameShape Shape);

    /// <param name="DetectedSource">Platform detected from the host, otherwise null.</param>
    /// <param name="SourceLocked">True exactly when DetectedSource is not null.</param>
    /// <param name="SuggestedSource">IMAGE, AUDIO or VIDEO_FILE from the file extension; non-platform links only.</param>
    /// <param name="Error">English message for the dashboard; null when the link is valid.</param>
    /// <param name="Render">Null only when the link is not an absolute http/https URL. Independent of Error.</param>
    public record MediaLinkInspection(
        MediaType? DetectedSource,
        bool SourceLocked,
        MediaType? SuggestedSource,
        string? Error,
        MediaRender? Render);

    /// <summary>
    /// Owns media link detection, link rules and embed addresses. Pure: no I/O.
    /// </summary>
    public static class MediaLinkInspector
    {
        public static readonly MediaType[] PlatformSources =
            [MediaType.YOUTUBE, MediaType.TIKTOK, MediaType.INSTAGRAM, MediaType.FACEBOOK, MediaType.X];

        public static readonly MediaType[] ChoosableSources =
            [MediaType.IMAGE, MediaType.AUDIO, MediaType.VIDEO_FILE, MediaType.LINK];

        private static readonly string[] AllowedPrefixes = ["www.", "m.", "mobile.", "web."];

        private static readonly Dictionary<string, MediaType> PlatformHosts = new()
        {
            ["youtube.com"] = MediaType.YOUTUBE,
            ["youtu.be"] = MediaType.YOUTUBE,
            ["youtube-nocookie.com"] = MediaType.YOUTUBE,
            ["tiktok.com"] = MediaType.TIKTOK,
            ["vm.tiktok.com"] = MediaType.TIKTOK,
            ["vt.tiktok.com"] = MediaType.TIKTOK,
            ["instagram.com"] = MediaType.INSTAGRAM,
            ["facebook.com"] = MediaType.FACEBOOK,
            ["fb.watch"] = MediaType.FACEBOOK,
            ["fb.com"] = MediaType.FACEBOOK,
            ["x.com"] = MediaType.X,
            ["twitter.com"] = MediaType.X,
        };

        private static readonly Dictionary<string, MediaType> Extensions = new(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = MediaType.IMAGE, [".jpeg"] = MediaType.IMAGE, [".png"] = MediaType.IMAGE,
            [".gif"] = MediaType.IMAGE, [".webp"] = MediaType.IMAGE,
            [".mp3"] = MediaType.AUDIO, [".m4a"] = MediaType.AUDIO, [".ogg"] = MediaType.AUDIO, [".wav"] = MediaType.AUDIO,
            [".mp4"] = MediaType.VIDEO_FILE, [".webm"] = MediaType.VIDEO_FILE, [".mov"] = MediaType.VIDEO_FILE,
        };

        private static readonly Regex YouTubeId = new(@"^[A-Za-z0-9_-]{11}\z", RegexOptions.Compiled);
        private static readonly Regex Digits = new(@"^[0-9]+\z", RegexOptions.Compiled);
        private static readonly Regex InstagramCode = new(@"^[A-Za-z0-9_-]+\z", RegexOptions.Compiled);

        public static string DisplayName(MediaType source) => source switch
        {
            MediaType.YOUTUBE => "YouTube",
            MediaType.TIKTOK => "TikTok",
            MediaType.INSTAGRAM => "Instagram",
            MediaType.FACEBOOK => "Facebook",
            MediaType.X => "X (Twitter)",
            MediaType.IMAGE => "Image",
            MediaType.AUDIO => "Audio file",
            MediaType.VIDEO_FILE => "Video file",
            MediaType.LINK => "Other link",
            _ => source.ToString(),
        };

        public static MediaLinkInspection Inspect(string? link, MediaType? chosenSource)
        {
            var trimmed = link?.Trim();
            if (string.IsNullOrEmpty(trimmed)
                || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return new MediaLinkInspection(null, false, null,
                    "Enter a full web link starting with https://", null);
            }

            var host = StripPrefix(uri.Host.ToLowerInvariant());
            return PlatformHosts.TryGetValue(host, out var platform)
                ? InspectPlatform(uri, host, platform, trimmed, chosenSource)
                : InspectOther(uri, trimmed, chosenSource);
        }

        private static string StripPrefix(string host)
        {
            foreach (var prefix in AllowedPrefixes)
                if (host.StartsWith(prefix)) return host[prefix.Length..];
            return host;
        }

        private static MediaLinkInspection InspectPlatform(Uri uri, string host, MediaType platform, string trimmed, MediaType? chosen)
        {
            var name = DisplayName(platform);
            var render = BuildPlatformRender(uri, host, platform, name, out var shapeError);
            string? error = null;
            if (render is null)
            {
                error = shapeError;
                render = new MediaRender(MediaRenderKind.Link, trimmed, null, FrameShape.None);
            }
            else if (IsChosenButDifferent(chosen, platform))
            {
                error = $"This link is from {name}, so the source must be {name}.";
            }
            return new MediaLinkInspection(platform, true, null, error, render);
        }

        private static bool IsChosenButDifferent(MediaType? chosen, MediaType platform) =>
            chosen is not null && chosen != platform && (PlatformSources.Contains(chosen.Value) || ChoosableSources.Contains(chosen.Value));

        private static MediaLinkInspection InspectOther(Uri uri, string trimmed, MediaType? chosen)
        {
            MediaType? suggestion = Extensions.TryGetValue(Path.GetExtension(uri.AbsolutePath), out var suggested) ? suggested : null;

            string? error = null;
            if (chosen is { } c && PlatformSources.Contains(c))
            {
                error = $"This link isn't from {DisplayName(c)}.";
            }
            else if (chosen is MediaType.IMAGE or MediaType.AUDIO or MediaType.VIDEO_FILE && uri.Scheme != Uri.UriSchemeHttps)
            {
                error = $"{DisplayName(chosen.Value)} links must start with https://";
            }

            var render = chosen switch
            {
                MediaType.IMAGE => new MediaRender(MediaRenderKind.Image, trimmed, null, FrameShape.None),
                MediaType.AUDIO => new MediaRender(MediaRenderKind.Audio, trimmed, null, FrameShape.None),
                MediaType.VIDEO_FILE => new MediaRender(MediaRenderKind.Video, trimmed, null, FrameShape.Landscape),
                _ => new MediaRender(MediaRenderKind.Link, trimmed, null, FrameShape.None),
            };
            return new MediaLinkInspection(null, false, suggestion, error, render);
        }

        private static MediaRender? BuildPlatformRender(Uri uri, string host, MediaType platform, string name, out string error)
        {
            error = string.Empty;
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            MediaRender Frame(string url, FrameShape shape) => new(MediaRenderKind.Iframe, url, name, shape);

            switch (platform)
            {
                case MediaType.YOUTUBE:
                {
                    string? id = null;
                    if (host == "youtu.be")
                        id = segments.FirstOrDefault();
                    else if (segments.Length == 1 && segments[0] == "watch")
                        id = QueryValue(uri.Query, "v");
                    else if (segments.Length >= 2 && segments[0] is "shorts" or "embed" or "live")
                        id = segments[1];

                    if (id is not null && YouTubeId.IsMatch(id))
                        return Frame($"https://www.youtube-nocookie.com/embed/{id}", FrameShape.Landscape);
                    error = "Use a link to a single YouTube video, such as https://www.youtube.com/watch?v=... or https://youtu.be/...";
                    return null;
                }
                case MediaType.TIKTOK:
                {
                    var idx = Array.IndexOf(segments, "video");
                    if (host is "vm.tiktok.com" or "vt.tiktok.com")
                    {
                        error = "Short TikTok links can't be shown. Open the video in TikTok and paste the full TikTok video link, such as https://www.tiktok.com/@name/video/123...";
                        return null;
                    }
                    if (idx >= 0 && idx + 1 < segments.Length && Digits.IsMatch(segments[idx + 1]))
                        return Frame($"https://www.tiktok.com/player/v1/{segments[idx + 1]}", FrameShape.Portrait);
                    error = "Use the full TikTok video link, such as https://www.tiktok.com/@name/video/123...";
                    return null;
                }
                case MediaType.INSTAGRAM:
                {
                    var idx = segments.ToList().FindIndex(s => s is "p" or "reel" or "tv");
                    if (idx >= 0 && idx + 1 < segments.Length && InstagramCode.IsMatch(segments[idx + 1]))
                        return Frame($"https://www.instagram.com/p/{segments[idx + 1]}/embed", FrameShape.Portrait);
                    error = "Use a link to a single Instagram post or reel, such as https://www.instagram.com/p/... or https://www.instagram.com/reel/...";
                    return null;
                }
                case MediaType.FACEBOOK:
                {
                    if (segments.Length == 0)
                    {
                        error = "Use a link to a single Facebook post or video, not the Facebook home page.";
                        return null;
                    }
                    var isVideo = host == "fb.watch"
                        || segments.Contains("videos") || segments.Contains("reel") || segments[0] == "watch";
                    var href = host == "fb.watch"
                        ? $"https://fb.watch{uri.PathAndQuery}"
                        : $"https://www.facebook.com{uri.PathAndQuery}";
                    var plugin = isVideo ? "video" : "post";
                    // The post plugin defaults to 500px wide, wider than the frames we show; ask for 350.
                    var width = isVideo ? "" : "&width=350";
                    return Frame($"https://www.facebook.com/plugins/{plugin}.php?href={Uri.EscapeDataString(href)}{width}",
                        isVideo ? FrameShape.Landscape : FrameShape.Portrait);
                }
                case MediaType.X:
                {
                    var idx = Array.IndexOf(segments, "status");
                    if (idx >= 0 && idx + 1 < segments.Length && Digits.IsMatch(segments[idx + 1]))
                        return Frame($"https://platform.twitter.com/embed/Tweet.html?id={segments[idx + 1]}", FrameShape.Portrait);
                    error = "Use a link to a single post on X, such as https://x.com/name/status/123...";
                    return null;
                }
            }
            error = "This link can't be shown.";
            return null;
        }

        private static string? QueryValue(string query, string key)
        {
            foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                if (kv[0] == key && kv.Length == 2) return Uri.UnescapeDataString(kv[1]);
            }
            return null;
        }
    }
}
