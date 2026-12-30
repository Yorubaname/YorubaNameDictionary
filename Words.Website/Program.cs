using Application.Services.MultiLanguage;
using Core.StringObjectConverters;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using ProxyKit;
using System.Globalization;
using Words.Website.Config;
using Words.Website.Middleware;
using Words.Website.Services;
using Words.Website.Utilities;

namespace Words.Website
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var services = builder.Services;

            // Add services to the container
            services.AddSingleton(JsonSerializerOptionsProvider.GetJsonSerializerOptionsWithCustomConverters());
            services.AddLocalization();

            services.AddProxy();

            services.Configure<RequestLocalizationOptions>(options =>
            {
                var supportedCultures = new[] { new CultureInfo("en"), new CultureInfo("yo") };

                options.DefaultRequestCulture = new RequestCulture("en");
                options.SupportedCultures = supportedCultures;
                options.SupportedUICultures = supportedCultures;

                // Only an explicit choice picks the language: ?lang= first, then the cookie it sets.
                // The browser's Accept-Language is deliberately not used, so every first visit gets the default.
                options.RequestCultureProviders =
                [
                    // First, because re-executing a failed request for the error page drops its query string.
                    new CustomRequestCultureProvider(context => Task.FromResult(LanguageLinks.FailedRequestLanguage(context) is { } lang
                        ? new ProviderCultureResult(lang)
                        : null)),
                    new QueryStringRequestCultureProvider { QueryStringKey = LanguageLinks.QueryKey },
                    new CookieRequestCultureProvider { CookieName = LocalizationCookieMiddleware.CookieName },
                ];
            });

            services.AddRazorPages().AddViewLocalization();

            services.AddHttpClient();

            services.Configure<ApiSettings>(builder.Configuration.GetSection("ApiSettings"));
            services.AddTransient<ApiService>();
            services.AddTransient<ILanguageService, LanguageService>();
            services.AddHttpContextAccessor();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            app.UseStatusCodePagesWithReExecute("/Error/{0}");

            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error/500");
                app.UseHsts();
            }

            app.UseForwardedHeaders(new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
            });
            app.UseHttpsRedirection();
            app.UseStaticFiles();

            app.MapRazorPages();

            // Proxy API requests
            app.Map("/api/v1", appBuilder =>
            {
                appBuilder.RunProxy(context =>
                {
                    var externalApiBaseUrl = builder.Configuration["ApiSettings:BaseUrl"];
                    var languageService = context.RequestServices.GetRequiredService<ILanguageService>();
                    context.Request.Headers["X-Tenant"] = context.Request.Headers["X-Tenant"].FirstOrDefault() ?? languageService.CurrentTenant;
                    return context
                        .ForwardTo(externalApiBaseUrl)
                        .AddXForwardedHeaders()
                        .Send();
                });
            });

            app.UseRouting();
            app.UseRequestLocalization();
            app.UseMiddleware<LocalizationCookieMiddleware>();

            app.UseAuthorization();

            app.Run();
        }
    }
}