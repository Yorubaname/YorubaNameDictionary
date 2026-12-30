using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.WebUtilities;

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
        /// their order and values; any existing <c>lang</c> is replaced. On the error page, this is the URL that failed.
        /// </summary>
        public static string UrlFor(HttpRequest request, string lang)
        {
            var features = request.HttpContext.Features;
            var failed = features.Get<IStatusCodeReExecuteFeature>();
            var path = failed?.OriginalPath ?? features.Get<IExceptionHandlerPathFeature>()?.Path ?? request.Path.Value;
            var parameters = failed is null ? request.Query : new QueryCollection(QueryHelpers.ParseQuery(failed.OriginalQueryString));

            var query = new QueryBuilder(parameters
                .Where(p => !string.Equals(p.Key, QueryKey, StringComparison.OrdinalIgnoreCase))
                .SelectMany(p => p.Value.Select(v => new KeyValuePair<string, string>(p.Key, v ?? string.Empty))))
            {
                { QueryKey, lang }
            };
            return $"{request.PathBase}{new PathString(path)}{query.ToQueryString()}";
        }

        /// <summary>
        /// The supported <c>lang</c> of the request the error page is replacing, or null when there is none.
        /// </summary>
        public static string? FailedRequestLanguage(HttpContext context)
        {
            var failed = context.Features.Get<IStatusCodeReExecuteFeature>();
            var lang = failed is null ? null : QueryHelpers.ParseQuery(failed.OriginalQueryString).GetValueOrDefault(QueryKey).FirstOrDefault();
            return IsSupported(lang) ? lang : null;
        }
    }
}
