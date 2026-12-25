using Application.Validation;
using Core.StringObjectConverters;
using FluentValidation;
using Infrastructure.Twitter;
using Microsoft.AspNetCore.Authentication;
using Microsoft.OpenApi.Models;
using System.Text.Json.Serialization;
using Hangfire;
using Infrastructure.Hangfire;
using Infrastructure.Media;
using Words.Core.Repositories;
using Infrastructure.Redis;
using Ardalis.GuardClauses;
using YorubaOrganization.Core.Enums;
using YorubaOrganization.Core.Events;
using YorubaOrganization.Core.Cache;
using Application.EventHandlers;
using Infrastructure.MongoDB;
using Api.Middleware;
using Api.Filters;
using YorubaOrganization.Core.Tenants;
using Api.Tenants;
using Microsoft.AspNetCore.HttpOverrides;
using Application.Services.MultiLanguage;
using YorubaOrganization.Application.Services;
using Api.Utilities;
using Api.Configuration;
using Api.Jobs;
using Application.Services.Names;
using Application.Services.Words;
using Core.Entities;
using Words.Core.Entities;
using SuggestedNamesService = Application.Services.Names.SuggestionsService;
using SuggestedWordsService = Application.Services.Words.SuggestionsService;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;
configuration.AddEnvironmentVariables("YND_");

string DevCORSAllowAll = "AllowAllForDev";
var services = builder.Services;

// Add services to the container.

services.AddCors(options =>
{
    options.AddPolicy(name: DevCORSAllowAll,
                      policy =>
                      {
                          policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
                      });
});

services.AddAuthentication("BasicAuthentication")
    .AddScheme<AuthenticationSchemeOptions, BasicAuthenticationHandler>("BasicAuthentication", null);

// Configure policies
services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole(Role.ADMIN.ToString()));
    options.AddPolicy("AdminAndLexicographers", policy => policy.RequireRole(
        Role.ADMIN.ToString(),
        Role.PRO_LEXICOGRAPHER.ToString(),
        Role.BASIC_LEXICOGRAPHER.ToString()
        ));
    options.AddPolicy("AdminAndProLexicographers", policy => policy.RequireRole(
        Role.ADMIN.ToString(),
        Role.PRO_LEXICOGRAPHER.ToString()
        ));
});

services.AddScoped<InvalidModelStateLoggingFilter>();
services
    .AddControllers(options =>
    {
        options.Filters.AddService<InvalidModelStateLoggingFilter>(int.MinValue);
        options.Filters.Add<HideAuditFieldsFromAnonymousFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new CommaSeparatedStringConverter());
        options.JsonSerializerOptions.Converters.Add(new HyphenSeparatedStringConverter());
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
services.AddEndpointsApiExplorer();
services.AddSwaggerGen(c =>
{
    c.SchemaFilter<CustomSchemaFilter>();

    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Yoruba Names Dictionary API", Version = "v1" });

    // TODO Hafiz: Implement the class required for the code below.
    //c.DocumentFilter<HostBasedTitleDocumentFilter>();

    // Define the Basic Authentication scheme
    c.AddSecurityDefinition("basic", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "basic",
        Description = "Basic Authentication"
    });

    // Apply the Basic Authentication scheme globally
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "basic"
                        }
                    },
                    Array.Empty<string>()
                }
            });
});

services.AddTransient<ILanguageService, LanguageService>();
services.AddScoped<ITenantProvider, HttpTenantProvider>();
services.AddHttpContextAccessor();

services.InitializeDatabase(configuration);

services.AddScoped<GeoLocationsService>();
services.AddScoped<IEventPubService, EventPubService>();
services.AddScoped<UserService>();

services
    .AddScoped<EntryFeedbackService<NameEntry>>()
    .AddScoped<NameEntryFeedbackService>()
    .AddScoped<NameEntryService>()
    .AddScoped<NameSearchService>()
    .AddScoped<SuggestedNamesService>()
    .AddScoped<SuggestedWordsService>();

// Words
services.Configure<WordsConfig>(configuration.GetSection("Words"));
services.Configure<WordsApiConfig>(configuration.GetSection("WordsApi"));
services.Configure<NameEtymologyDefinitionsSyncConfig>(configuration.GetSection("NameEtymologyDefinitionsSync"));
services.Configure<WordEtymologyDefinitionsSyncConfig>(configuration.GetSection("WordEtymologyDefinitionsSync"));
services.Configure<InactiveUsersConfig>(configuration.GetSection("InactiveUsers"));
services.AddHttpClient("WordsApiClient", (serviceProvider, client) =>
{
    var wordsApiConfig = serviceProvider.GetRequiredService<IOptions<WordsApiConfig>>().Value;
    var baseUrl = wordsApiConfig.BaseUrl?.TrimEnd('/') ?? string.Empty;

    if (baseUrl.EndsWith("/api", StringComparison.CurrentCultureIgnoreCase))
    {
        baseUrl = baseUrl[..^4];
    }

    client.BaseAddress = new Uri(baseUrl);
});
services.Configure<MediaThumbnailsConfig>(configuration.GetSection("MediaThumbnails"));
services.AddHttpClient(MediaThumbnailFetcher.HttpClientName, MediaThumbnailFetcher.ConfigureClient)
    .ConfigurePrimaryHttpMessageHandler(sp => MediaThumbnailFetcher.CreateHandler(
        sp.GetRequiredService<IOptions<MediaThumbnailsConfig>>().Value.AllowPrivateNetworks));
services
    .AddScoped<IMediaThumbnailFetcher, MediaThumbnailFetcher>()
    .AddScoped<MediaThumbnailService>();
services
    .AddScoped<EntryFeedbackService<WordEntry>>()
    .AddScoped<WordFeedbackService>()
    .AddScoped<WordEntryService>()
    .AddScoped<WordSearchService>()
    .AddScoped<NewWordsService>()
    .AddScoped<WordOfTheDayService>()
    .AddScoped<WordEtymologyDefinitionsSyncService>()
    .AddScoped<WordEtymologyDefinitionsSyncJob>()
    .AddScoped<NameEtymologyDefinitionsSyncService>()
    .AddScoped<NameEtymologyDefinitionsSyncJob>()
    .AddScoped<DisableInactiveUsersJob>();

services
    .AddScoped<IRecentIndexesCache, RedisRecentIndexesCache>()
    .AddScoped<IRecentSearchesCache, RedisRecentSearchesCache>();

//Validation
// TODO YDict: Check that the removed validator injections do not cause negative impact.
services.AddValidatorsFromAssemblyContaining<CreateUserValidator>();

services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(PostPublishedNameCommandHandler).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(ExactEntrySearchedEventHandler).Assembly);
});

// Twitter integration configuration
services.AddSingleton<ITwitterService, TwitterService>();
services.AddTwitterClient(configuration);

services.SetupHangfire(Guard.Against.NullOrEmpty(configuration.GetRequiredSection("MongoDB:Default").Value));
services.SetupRedis(configuration);


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    app.UseCors(DevCORSAllowAll);
}

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
});
app.UseHttpsRedirection();
app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.UseHangfireDashboard("/backJobMonitor");
}

if (!app.Environment.IsEnvironment("Test"))
{
    // Daily, plus once now so a restart applies a changed setting straight away.
    app.Services.GetRequiredService<IRecurringJobManager>()
        .AddOrUpdate<DisableInactiveUsersJob>(DisableInactiveUsersJob.RecurringJobId, job => job.ExecuteAsync(), Cron.Daily());
    app.Services.GetRequiredService<IBackgroundJobClient>()
        .Enqueue<DisableInactiveUsersJob>(job => job.ExecuteAsync());
}

app.Run();
