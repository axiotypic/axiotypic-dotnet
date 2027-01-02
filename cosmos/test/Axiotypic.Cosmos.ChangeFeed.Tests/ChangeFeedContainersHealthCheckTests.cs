// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedContainersHealthCheckTests : IDisposable
{
    private readonly InMemoryCosmosGateway _gateway = new();

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.OK)]
    public async Task IsHealthyWhenItCanReadQuarantineRecords(HttpStatusCode probeStatus)
    {
        AddContainers();
        AnswerProbe(probeStatus);

        await AssertHealthyAsync();
    }

    [Fact]
    public async Task IsUnhealthyWhenItCannotReadQuarantineRecords()
    {
        AddContainers();
        AnswerProbe(HttpStatusCode.Forbidden);

        await AssertUnhealthyAsync("'quarantine'", "could not be read (Forbidden)", "items/read");
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("leases")]
    [InlineData("quarantine")]
    public async Task IsUnhealthyWithoutAContainer(string missing)
    {
        AddContainers(except: missing);

        await AssertUnhealthyAsync($"Container '{missing}' is unreachable", "NotFound");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(86_400)]
    public async Task IsHealthyWhenQuarantineRecordsCanExpire(int defaultTimeToLive)
    {
        AddContainers(quarantineTimeToLive: defaultTimeToLive);

        await AssertHealthyAsync(options => options.QuarantineTimeToLive = TimeSpan.FromDays(30));
    }

    [Fact]
    public async Task IsUnhealthyWhenQuarantineRecordsWouldNeverExpire()
    {
        AddContainers(quarantineTimeToLive: null);

        await AssertUnhealthyAsync(
            options => options.QuarantineTimeToLive = TimeSpan.FromDays(30),
            "'quarantine'",
            "DefaultTimeToLive");
    }

    // An application can replace the monitor with one that has another name.
    [Fact]
    public async Task GivesTheRegisteredNameOfTheProcessor()
    {
        AddContainers(quarantineTimeToLive: null);

        var entry = await CheckAsync(configure: null, new ChangeFeedHostOptions
        {
            Enabled = true,
            ProcessorName = "orders-mail",
            DatabaseName = "shop",
            SourceContainerName = "orders",
            LeaseContainerName = "leases",
            QuarantineContainerName = "quarantine",
            QuarantineTimeToLive = TimeSpan.FromDays(30),
        });

        Assert.Contains($"processor '{TestHost.ProcessorName}'", entry.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IsUnhealthyWhenTheSourcePartitionKeyPathDiffers()
    {
        AddContainers();

        await AssertUnhealthyAsync(
            options => options.SourcePartitionKeyPath = "/customer",
            "'orders'",
            "'/partition'",
            "'/customer'");
    }

    [Theory]
    [InlineData("leases", "/leaseId", "'/id'")]
    [InlineData("quarantine", "/id", "'/partition'")]
    public async Task IsUnhealthyWhenAPartitionKeyPathIsUnsupported(string container, string path, string expected)
    {
        AddContainers(except: container);
        _ = _gateway.AddContainer(container, path);

        await AssertUnhealthyAsync($"Container '{container}' has partition key path '{path}'", expected);
    }

    [Theory]
    [InlineData("orders", "/partition")]
    [InlineData("leases", "/id")]
    [InlineData("quarantine", "/partition")]
    public async Task IsUnhealthyWhenAPartitionKeyIsHierarchical(string container, string firstPath)
    {
        AddContainers(except: container);
        _ = _gateway.AddContainer(container, [firstPath, "/region"]);

        await AssertUnhealthyAsync($"Container '{container}' has partition key path '{firstPath}, /region'");
    }

    [Fact]
    public async Task IsHealthyWithoutAQuarantineContainerWhenTheProcessorHasAStoreOfItsOwn()
    {
        AddContainers(except: "quarantine");

        using var client = _gateway.CreateClient();
        using var host = TestHost.Create(
            client,
            options => options.QuarantineContainerName = string.Empty,
            services =>
            {
                _ = services.AddKeyedSingleton<IChangeFeedQuarantineStore, FakeQuarantineStore>(TestHost.ProcessorName);
                _ = services.AddHealthChecks().AddCosmosChangeFeedContainers("containers", TestHost.ProcessorName);
            });

        var report = await host.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, report.Status);
    }

    [Fact]
    public async Task IsHealthyWithTheOtherLeasePathThatTheSdkAccepts()
    {
        AddContainers(except: "leases");
        _ = _gateway.AddContainer("leases", "/partitionKey");

        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(86_400)]
    public async Task IsUnhealthyWhenTheSourceTimeToLiveDiffers(int? defaultTimeToLive)
    {
        AddContainers(sourceTimeToLive: defaultTimeToLive);

        await AssertUnhealthyAsync(
            options => options.ExpectedSourceDefaultTimeToLive = -1,
            "'orders'",
            "expected '-1'");
    }

    [Fact]
    public async Task IsHealthyWithoutAClientWhenTheProcessorIsDisabled()
    {
        await AssertHealthyAsync(options =>
        {
            options.Enabled = false;
            options.CosmosClientServiceKey = "not registered";
        });
    }

    [Fact]
    public async Task IsUnhealthyWithoutAProcessorOfThatName()
    {
        AddContainers();

        using var client = _gateway.CreateClient();
        using var host = TestHost.Create(client, configureServices: services =>
            services.AddHealthChecks().AddCosmosChangeFeedContainers("orders-feed", "orders-mail"));

        var report = await host.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken);

        var entry = report.Entries["orders-feed"];
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Contains("'orders-mail'", entry.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChecksTheContainersOfARunningProcessorAfterTheOptionsDisableIt()
    {
        AddContainers();
        var enabled = true;

        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(client, options => options.Enabled = enabled);
        var recorder = host.Services.GetRequiredService<ItemRecorder>();

        _gateway.Write("orders", """{ "id": "before", "partition": "p" }""");
        await host.StartAsync(TestContext.Current.CancellationToken);
        await TestHost.WaitUntilAsync(() => recorder.Items.Count == 1);

        enabled = false;
        RefreshOptions(host);
        var entry = await CheckAsync(host);

        // The worker is still running.
        _gateway.Write("orders", """{ "id": "after", "partition": "p" }""");
        await TestHost.WaitUntilAsync(() => recorder.Items.Count == 2);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Null(entry.Description);
        Assert.Equal(["before", "after"], recorder.Ids);
    }

    // There are no containers, so the check would fail if it used the new options.
    [Fact]
    public async Task IsHealthyWhenTheOptionsEnableAProcessorThatStartedDisabled()
    {
        var enabled = false;

        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(client, options => options.Enabled = enabled);
        await host.StartAsync(TestContext.Current.CancellationToken);

        enabled = true;
        RefreshOptions(host);
        var entry = await CheckAsync(host);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Contains("disabled", entry.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(nameof(ChangeFeedHostOptions.CosmosClientServiceKey))]
    [InlineData(nameof(ChangeFeedHostOptions.DatabaseName))]
    [InlineData(nameof(ChangeFeedHostOptions.SourceContainerName))]
    [InlineData(nameof(ChangeFeedHostOptions.LeaseContainerName))]
    [InlineData(nameof(ChangeFeedHostOptions.QuarantineContainerName))]
    public async Task ChecksTheClientAndContainersThatTheProcessorStartedWith(string changed)
    {
        AddContainers();
        var refreshed = false;

        // This account has no containers.
        using var otherGateway = new InMemoryCosmosGateway();
        using var otherClient = otherGateway.CreateClient();
        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(
            client,
            options =>
            {
                if (!refreshed)
                {
                    return;
                }

                switch (changed)
                {
                    case nameof(ChangeFeedHostOptions.CosmosClientServiceKey):
                        options.CosmosClientServiceKey = "other";
                        break;
                    case nameof(ChangeFeedHostOptions.DatabaseName):
                        options.DatabaseName = "other";
                        break;
                    case nameof(ChangeFeedHostOptions.SourceContainerName):
                        options.SourceContainerName = "other";
                        break;
                    case nameof(ChangeFeedHostOptions.LeaseContainerName):
                        options.LeaseContainerName = "other";
                        break;
                    default:
                        options.QuarantineContainerName = "other";
                        break;
                }
            },
            services => services.AddKeyedSingleton("other", otherClient));
        await host.StartAsync(TestContext.Current.CancellationToken);

        refreshed = true;
        RefreshOptions(host);
        var entry = await CheckAsync(host);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.DoesNotContain(otherGateway.Requests, request => request.Contains("/dbs/", StringComparison.Ordinal));
        Assert.DoesNotContain(_gateway.Requests, request => request.Contains("/other", StringComparison.Ordinal));
    }

    // The running processor still uses the container that is missing.
    [Fact]
    public async Task IsUnhealthyWhenOnlyTheNewOptionsNameAContainerThatExists()
    {
        AddContainers();
        var quarantine = "missing";

        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(client, options => options.QuarantineContainerName = quarantine);
        await host.StartAsync(TestContext.Current.CancellationToken);

        quarantine = "quarantine";
        RefreshOptions(host);
        var entry = await CheckAsync(host);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Contains("Container 'missing' is unreachable", entry.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsesTheCurrentOptionsUntilTheHostStarts()
    {
        AddContainers();
        var source = "missing";

        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(client, options => options.SourceContainerName = source);
        var before = await CheckAsync(host);

        source = "orders";
        RefreshOptions(host);
        var after = await CheckAsync(host);

        Assert.Equal(HealthStatus.Unhealthy, before.Status);
        Assert.Equal(HealthStatus.Healthy, after.Status);
    }

    [Fact]
    public async Task ARunningProcessorWithAStoreOfItsOwnNeedsNoQuarantineContainer()
    {
        AddContainers(except: "quarantine");

        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(
            client,
            options => options.QuarantineContainerName = string.Empty,
            services => services.AddKeyedSingleton<IChangeFeedQuarantineStore, FakeQuarantineStore>(
                TestHost.ProcessorName));
        await host.StartAsync(TestContext.Current.CancellationToken);

        var entry = await CheckAsync(host);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, entry.Status);
    }

    // The lifetime of the startup options is the host's, not that of the registrations.
    [Fact]
    public async Task AnotherProviderOfTheSameServicesDoesNotShareTheStartupOptions()
    {
        AddContainers();
        var source = "orders";

        using var client = _gateway.CreateClient();
        IServiceCollection? registrations = null;
        using var host = CreateWithHealthCheck(
            client,
            options => options.SourceContainerName = source,
            services => registrations = services);
        using var other = registrations!.BuildServiceProvider();
        await host.StartAsync(TestContext.Current.CancellationToken);

        source = "missing";
        var report = await other.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Unhealthy, report.Status);
    }

    [Fact]
    public void RegistersTheNameAndTags()
    {
        var services = new ServiceCollection();
        _ = services.AddHealthChecks().AddCosmosChangeFeedContainers("orders-feed", "orders-search", ["ready"]);

        using var provider = services.BuildServiceProvider();
        var registration = Assert.Single(
            provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>()
                .Value.Registrations);

        Assert.Equal("orders-feed", registration.Name);
        Assert.Equal(["ready"], registration.Tags);
        Assert.Equal(HealthStatus.Unhealthy, registration.FailureStatus);
    }

    public void Dispose()
    {
        _gateway.Dispose();
    }

    private void AddContainers(string? except = null, int? sourceTimeToLive = null, int? quarantineTimeToLive = null)
    {
        foreach (var (name, path, timeToLive) in new[]
        {
            ("orders", "/partition", sourceTimeToLive),
            ("leases", "/id", null),
            ("quarantine", "/partition", quarantineTimeToLive),
        })
        {
            if (name != except)
            {
                _ = _gateway.AddContainer(name, path, timeToLive);
            }
        }
    }

    private void AnswerProbe(HttpStatusCode status)
    {
        _gateway.Intercept = request =>
            request.RequestUri!.AbsolutePath.EndsWith(
                $"/quarantine/docs/{ChangeFeedContainersHealthCheck.QuarantineReadProbe}", StringComparison.Ordinal)
                ? InMemoryCosmosGateway.Respond(status)
                : null;
    }

    private async Task AssertHealthyAsync(Action<ChangeFeedHostOptions>? configure = null)
    {
        var entry = await CheckAsync(configure).ConfigureAwait(false);

        Assert.Equal(HealthStatus.Healthy, entry.Status);
    }

    private Task AssertUnhealthyAsync(params string[] expected)
    {
        return AssertUnhealthyAsync(static _ => { }, expected);
    }

    private async Task AssertUnhealthyAsync(Action<ChangeFeedHostOptions> configure, params string[] expected)
    {
        var entry = await CheckAsync(configure).ConfigureAwait(false);

        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.All(expected, text => Assert.Contains(text, entry.Description, StringComparison.Ordinal));
    }

    private async Task<HealthReportEntry> CheckAsync(
        Action<ChangeFeedHostOptions>? configure,
        ChangeFeedHostOptions? unvalidated = null)
    {
        using var client = _gateway.CreateClient();
        using var host = CreateWithHealthCheck(client, configure, services =>
        {
            if (unvalidated is not null)
            {
                _ = services.AddSingleton<IOptionsMonitor<ChangeFeedHostOptions>>(new FixedOptions(unvalidated));
            }
        });

        // The host is not started, so only the health check sends requests.
        return await CheckAsync(host).ConfigureAwait(false);
    }

    private static async Task<HealthReportEntry> CheckAsync(IHost host)
    {
        var report = await host.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken)
            .ConfigureAwait(false);

        return report.Entries["orders-feed"];
    }

    private static IHost CreateWithHealthCheck(
        CosmosClient client,
        Action<ChangeFeedHostOptions>? configure,
        Action<IServiceCollection>? configureServices = null)
    {
        return TestHost.Create(client, configure, services =>
        {
            _ = services.AddHealthChecks().AddCosmosChangeFeedContainers("orders-feed", TestHost.ProcessorName);
            configureServices?.Invoke(services);
        });
    }

    // Does what a configuration reload does: the next read of the options runs the callbacks again.
    private static void RefreshOptions(IHost host)
    {
        Assert.True(host.Services.GetRequiredService<IOptionsMonitorCache<ChangeFeedHostOptions>>()
            .TryRemove(TestHost.ProcessorName));
    }
}
