using Microsoft.AspNetCore.Http.Extensions;

namespace Words.Website.Utilities
{
    /// <summary>
    /// The site's interface languages, and links that switch between them without losing the visitor's place.
    /// </summary>
    public static class LanguageLinks
    {
        public const string QueryKey = "lang";

        public static IReadOnlyList<string> Supported { get; } = ["en", "yo"];

        public static bool IsSupported(string? lang) => lang is not null && Supported.Contains(lang);

        /// <summary>
        /// The current page's URL with <c>lang</c> set to <paramref name="lang"/>. Other query parameters keep
        /// their order and values; any existing <c>lang</c> is replaced.
        /// </summary>
        public static string UrlFor(HttpRequest request, string lang)
        {
            var query = new QueryBuilder(request.Query
                .Where(p => !string.Equals(p.Key, QueryKey, StringComparison.OrdinalIgnoreCase))
                .SelectMany(p => p.Value.Select(v => new KeyValuePair<string, string>(p.Key, v ?? string.Empty))))
            {
                { QueryKey, lang }
            };
            return $"{request.PathBase}{request.Path}{query.ToQueryString()}";
        }
    }
}
