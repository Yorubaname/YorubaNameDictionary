using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Api;
using Core.StringObjectConverters;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Words.Core.Repositories;
using Xunit;
namespace Test;

/// <summary>
/// Runs the API against throwaway MongoDB and Redis containers. The app's own appsettings.json still
/// loads; only the connections are overridden, so new required settings don't break the tests.
/// </summary>
public class BootStrappedApiFactory : WebApplicationFactory<IApiMarker>, IAsyncLifetime
{
    private const int MongoPort = 27017;
    private const int RedisPort = 6379;
    private const string MongoDbPassword = "password";
    private const string MongoDbUsername = "admin";

    public HttpClient HttpClient { get; private set; } = default!;

    public JsonSerializerOptions JsonSerializerOptions { get; init; }

    public BootStrappedApiFactory()
    {
        JsonSerializerOptions = JsonSerializerOptionsProvider.GetJsonSerializerOptionsWithCustomConverters();
    }

    private readonly IContainer _mongoContainer =
        new ContainerBuilder("mongo:latest")
            .WithEnvironment(new Dictionary<string, string>
            {
                {"MONGO_INITDB_ROOT_USERNAME", MongoDbUsername},
                {"MONGO_INITDB_ROOT_PASSWORD", MongoDbPassword}
            })
            .WithPortBinding(MongoPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(MongoPort))
            .Build();

    private readonly IContainer _redisContainer =
        new ContainerBuilder("redis:7-alpine")
            .WithPortBinding(RedisPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(RedisPort))
            .Build();

    // When the tests themselves run in a container (scripts/dotnet-test in dev-harness), Docker Desktop doesn't
    // forward the published ports of containers created through the mounted Docker socket, so reach the
    // containers on their bridge IP and their own port instead.
    private static readonly bool ReachContainersByIp =
        string.Equals(Environment.GetEnvironmentVariable("TESTS_REACH_CONTAINERS_BY_IP"), "true", StringComparison.OrdinalIgnoreCase);

    private static string Endpoint(IContainer container, int port) =>
        ReachContainersByIp ? $"{container.IpAddress}:{port}" : $"{container.Hostname}:{container.GetMappedPublicPort(port)}";

    private string MongoConnection(string database) =>
        $"mongodb://{MongoDbUsername}:{MongoDbPassword}@{Endpoint(_mongoContainer, MongoPort)}/{database}?authSource=admin";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        // Tests never reach YouTube, TikTok or other hosts for thumbnails.
        builder.ConfigureTestServices(services => services.AddSingleton<IMediaThumbnailFetcher, StubMediaThumbnailFetcher>());
    }

    private static void SetSetting(string key, string value) => Environment.SetEnvironmentVariable($"YND_{key}", value);

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_mongoContainer.StartAsync(), _redisContainer.StartAsync());

        // Program.cs reads these as soon as it starts, and appsettings.json would override values given through
        // ConfigureAppConfiguration or UseSetting. YND_ environment variables are its last config source.
        SetSetting("MongoDB__Default", MongoConnection("yoruba_names_dictionary_test_DB"));
        SetSetting("MongoDB__YorubaNames", MongoConnection("yoruba_names_dictionary_test_DB"));
        SetSetting("MongoDB__IgboNames", MongoConnection("igbo_names_dictionary_test_DB"));
        SetSetting("MongoDB__YorubaWord", MongoConnection("yoruba_dictionary_test_DB"));
        SetSetting("ConnectionStrings__Redis", Endpoint(_redisContainer, RedisPort));

        HttpClient = CreateClient();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        // Stop the app (and its Hangfire server) while MongoDB is still up, then remove the containers.
        // DisposeAsync removes them; StopAsync would leave them behind when Ryuk is disabled.
        await base.DisposeAsync();
        await Task.WhenAll(_mongoContainer.DisposeAsync().AsTask(), _redisContainer.DisposeAsync().AsTask());
    }
}
