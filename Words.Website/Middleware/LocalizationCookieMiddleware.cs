using Microsoft.AspNetCore.Localization;
using Words.Website.Utilities;

namespace Words.Website.Middleware
{
    /// <summary>
    /// Remembers a language chosen with <c>?lang=</c> in the <c>culture</c> cookie, and marks pages as private,
    /// since their language depends on that cookie.
    /// </summary>
    public class LocalizationCookieMiddleware(RequestDelegate next)
    {
        public const string CookieName = "culture";

        public async Task InvokeAsync(HttpContext context)
        {
            var lang = context.Request.Query[LanguageLinks.QueryKey].FirstOrDefault();
            if (LanguageLinks.IsSupported(lang))
            {
                context.Response.Cookies.Append(
                    CookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(lang!)),
                    new CookieOptions
                    {
                        Expires = DateTimeOffset.UtcNow.AddDays(365),
                        Path = "/",
                        SameSite = SameSiteMode.Lax,
                        HttpOnly = true,
                        Secure = context.Request.IsHttps,
                        IsEssential = true,
                    });
            }

            context.Response.OnStarting(() =>
            {
                // Keep stronger directives such as antiforgery's "no-cache, no-store"; only "public" must go.
                var existing = context.Response.Headers.CacheControl.ToString()
                    .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Where(d => !d.Equals("public", StringComparison.OrdinalIgnoreCase) && !d.Equals("private", StringComparison.OrdinalIgnoreCase));
                context.Response.Headers.CacheControl = string.Join(", ", existing.Prepend("private"));
                context.Response.Headers.Append("Vary", "Cookie");
                return Task.CompletedTask;
            });

            await next(context);
        }
    }
}
