// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedProcessorHostTests : IDisposable
{
    private readonly InMemoryCosmosGateway _gateway = new();
    private readonly CosmosClient _client;

    public ChangeFeedProcessorHostTests()
    {
        _ = _gateway
            .AddContainer("orders", "/partition")
            .AddContainer("leases", "/id")
            .AddContainer("quarantine", "/partition");

        // This client has the SDK's own serializer, which cannot read a JsonElement.
        _client = _gateway.CreateClient();
    }

    [Fact]
    public async Task DeliversEachDocumentAsRawJson()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1", "total": 12.50, "note": "café" }""");
        _gateway.Write("orders", """{ "id": "order-2", "partition": "customer-2" }""");

        using var host = TestHost.Create(_client);
        var recorder = await RunUntilAsync(host, r => r.Items.Count == 2);

        var first = recorder.Items.First();
        Assert.Equal(["order-1", "order-2"], recorder.Ids);
        Assert.Equal("12.50", first.Document.GetProperty("total").GetRawText());
        Assert.Equal("café", first.Document.GetProperty("note").GetString());
        Assert.Equal("customer-1", first.Provenance.Partition);
        Assert.Equal("\"etag-1\"", first.Provenance.ETag);
        Assert.Equal("0", first.Provenance.LeaseToken);
    }

    [Fact]
    public async Task ContinuesFromTheCheckpointAfterARestart()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        using (var host = TestHost.Create(_client))
        {
            // The item is recorded before the SDK stores the position after it. The restart needs the position,
            // so wait for it rather than rely on how the SDK shuts down.
            _ = await RunUntilAsync(host, r => r.Items.Count == 1 && Lease()["ContinuationToken"] is not null);
        }

        _gateway.Write("orders", """{ "id": "order-2", "partition": "customer-1" }""");
        using var restarted = TestHost.Create(_client);
        var recorder = await RunUntilAsync(restarted, r => !r.Items.IsEmpty);

        Assert.Equal(["order-2"], recorder.Ids);
    }

    [Fact]
    public async Task DeliversAFailedBatchAgain()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        using (var host = TestHost.Create(_client))
        {
            host.Services.GetRequiredService<ItemRecorder>().Handle =
                (_, _) => throw new TimeoutException("The database is down.");

            // Both attempts of the first delivery fail. The SDK then releases the lease, but stopping does not
            // wait for that. Both hosts have the same instance name, so a late release would take the lease from
            // the restarted host, which would then receive the item twice or fail to start.
            _ = await RunUntilAsync(host, r => r.Items.Count == 2 && LeaseOwner() is null);
        }

        Assert.Empty(_gateway.Read("quarantine"));

        using var restarted = TestHost.Create(_client);
        var recorder = await RunUntilAsync(restarted, r => !r.Items.IsEmpty);

        Assert.Equal(["order-1"], recorder.Ids);
    }

    [Theory]
    [InlineData("cancellation")]
    [InlineData("another exception")]
    [InlineData("nothing")]
    public async Task DoesNotReportABatchThatAShutdownStopsAsAnError(string throws)
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var metrics = new RecordingChangeFeedMetrics();
        using var logs = new RecordingLoggerProvider();

        using var host = TestHost.Create(_client, configureServices: services => services
            .AddSingleton<IChangeFeedMetrics>(metrics)
            .AddSingleton<ILoggerProvider>(logs));

        host.Services.GetRequiredService<ItemRecorder>().Handle = async (_, cancellationToken) =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (throws is not "cancellation")
            {
                if (throws is "another exception")
                {
                    throw new IOException("Operation cancelled by user.");
                }
            }
        };

        var recorder = await RunUntilAsync(host, r => r.Items.Count == 1);

        _ = Assert.Single(recorder.Items);
        Assert.Equal(0, metrics.BatchesFailed);
        Assert.Null(Lease()["ContinuationToken"]);
        Assert.DoesNotContain(logs.Entries, entry => entry.Level >= LogLevel.Warning);
        _ = Assert.Single(logs.Entries, entry => entry.Message.Contains("stopped partway", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DoesNotReportALeaseThatAnotherInstanceTakesAsAnError()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        using var logs = new RecordingLoggerProvider();
        using var host = TestHost.Create(
            _client, configureServices: services => services.AddSingleton<ILoggerProvider>(logs));

        // The SDK finds out when it stores the position after the batch.
        host.Services.GetRequiredService<ItemRecorder>().Handle = (_, _) =>
        {
            var lease = Lease();
            lease["Owner"] = "another-instance";
            _gateway.Write("leases", lease.ToJsonString());
            return Task.CompletedTask;
        };

        _ = await RunUntilAsync(
            host, _ => logs.Entries.Any(entry => entry.Message.Contains("lease 0", StringComparison.Ordinal)));

        Assert.DoesNotContain(logs.Entries, entry => entry.Level >= LogLevel.Warning);
        _ = Assert.Single(logs.Entries, entry => entry.Message.Contains("lost lease 0", StringComparison.Ordinal));
        Assert.Equal("another-instance", LeaseOwner());
    }

    [Fact]
    public async Task ReportsATimeoutThatLooksLikeACancellationAsAnError()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var metrics = new RecordingChangeFeedMetrics();
        using var logs = new RecordingLoggerProvider();

        // HttpClient reports a timeout like this.
        var store = new FakeQuarantineStore { Throws = new TaskCanceledException("The request timed out.") };

        using var host = TestHost.Create(_client, configureServices: services => services
            .AddSingleton<IChangeFeedMetrics>(metrics)
            .AddSingleton<ILoggerProvider>(logs)
            .AddKeyedSingleton<IChangeFeedQuarantineStore>(TestHost.ProcessorName, store));

        host.Services.GetRequiredService<ItemRecorder>().Handle =
            (_, _) => throw ChangeFeedItemException.Permanent("Unknown type.");

        _ = await RunUntilAsync(host, _ => logs.Entries.Any(ReportsAnError));

        Assert.Equal(1, metrics.BatchesFailed);
        Assert.Same(store.Throws, Assert.Single(logs.Entries, ReportsAnError).Exception!.InnerException);
    }

    [Fact]
    public async Task StoresAQuarantineRecordAndContinues()
    {
        _gateway.Write("orders", """{ "id": "poison", "partition": "customer-1", "_t": "order.teleported", "v": 3 }""");
        _gateway.Write("orders", """{ "id": "healthy", "partition": "customer-2" }""");

        using var host = TestHost.Create(_client, options =>
        {
            options.ProcessorVersion = "2026.1";
            options.QuarantineTimeToLive = TimeSpan.FromDays(1);
        });

        host.Services.GetRequiredService<ItemRecorder>().Handle = (item, _) => item.Provenance.Id is "poison"
            ? throw ChangeFeedItemException.Permanent("Unknown type.")
            : Task.CompletedTask;

        var recorder = await RunUntilAsync(host, r => r.Items.Count == 2);

        Assert.Equal(["poison", "healthy"], recorder.Ids);

        var record = Assert.Single(_gateway.Read("quarantine"));
        Assert.StartsWith("orders-search-", (string)record["id"]!, StringComparison.Ordinal);
        Assert.Equal("customer-1", (string)record["partition"]!);
        Assert.Equal("change_feed.quarantined", (string)record["_t"]!);
        Assert.Equal("orders-search", (string)record["processor"]!);
        Assert.Equal("2026.1", (string)record["processor_version"]!);
        Assert.Equal("Unknown type.", (string)record["reason"]!);
        Assert.Equal("order.teleported", (string)record["source"]!["document_type"]!);
        Assert.Equal(3, (int)record["source"]!["document_version"]!);
        Assert.Equal("poison", (string)record["document"]!["id"]!);
        Assert.Equal(86_400, (int)record["ttl"]!);
    }

    [Theory]
    [InlineData(127, true)]
    [InlineData(128, false)]
    public async Task QuarantinesADocumentNestedAsDeeplyAsCosmosAllows(int levels, bool kept)
    {
        _gateway.Write("orders", TestDocuments.Nested("deep", levels).GetRawText());

        using var host = TestHost.Create(_client);
        host.Services.GetRequiredService<ItemRecorder>().Handle =
            (item, _) => throw ChangeFeedItemException.Permanent("Too deep.");

        _ = await RunUntilAsync(host, _ => _gateway.Read("quarantine").Count == 1);

        var record = Assert.Single(_gateway.Read("quarantine"));
        Assert.Equal("deep", (string)record["source"]!["id"]!);
        Assert.Equal(kept, record.ContainsKey("document"));
        Assert.Equal(!kept, record.ContainsKey("document_truncated"));
    }

    [Theory]
    [InlineData("""{ "_count": 1 }""")]
    [InlineData("""{ "Documents": null, "_count": 1 }""")]
    public async Task DoesNotCheckpointAResponseItCannotRead(string json)
    {
        _gateway.Intercept = request => IsFeedRead(request)
            ? WithPosition(InMemoryCosmosGateway.Respond(HttpStatusCode.OK, json), "\"5\"")
            : null;

        var metrics = new RecordingChangeFeedMetrics();
        using var host = TestHost.Create(
            _client, configureServices: services => services.AddSingleton<IChangeFeedMetrics>(metrics));

        var recorder = await RunUntilAsync(host, _ => metrics.BatchesFailed > 0);

        Assert.Empty(recorder.Items);
        Assert.Null(Lease()["ContinuationToken"]);
    }

    [Fact]
    public async Task CountsABatchAsFailedWhenItsProcessorCannotBeCreated()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var metrics = new RecordingChangeFeedMetrics();
        using var host = TestHost.Create(_client, configureServices: services => services
            .AddSingleton<IChangeFeedMetrics>(metrics)
            .AddKeyedScoped<IChangeFeedItemProcessor>(
                TestHost.ProcessorName, (_, _) => throw new InvalidOperationException("A dependency is missing.")));

        _ = await RunUntilAsync(host, _ => metrics.BatchesFailed > 0);

        Assert.Equal(1, metrics.BatchesFailed);
        Assert.Null(Lease()["ContinuationToken"]);
    }

    [Fact]
    public async Task CountsABatchAsFailedOnce()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var metrics = new RecordingChangeFeedMetrics();
        using var host = TestHost.Create(
            _client, configureServices: services => services.AddSingleton<IChangeFeedMetrics>(metrics));

        host.Services.GetRequiredService<ItemRecorder>().Handle = (_, _) => throw new TimeoutException();

        // The SDK gives the lease up once it has dealt with the failure.
        _ = await RunUntilAsync(host, r => r.Items.Count == 2 && LeaseOwner() is null);

        Assert.Equal(1, metrics.BatchesFailed);
    }

    [Fact]
    public async Task CountsABatchAsFailedWhenItsServicesCannotBeDisposed()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var metrics = new RecordingChangeFeedMetrics();
        using var host = TestHost.Create(_client, configureServices: services => services
            .AddSingleton<IChangeFeedMetrics>(metrics)
            .AddKeyedScoped<IChangeFeedItemProcessor, CannotBeDisposed>(TestHost.ProcessorName));

        _ = await RunUntilAsync(host, _ => metrics.BatchesFailed > 0);

        Assert.Equal(1, metrics.BatchesFailed);
        Assert.Null(Lease()["ContinuationToken"]);
    }

    [Fact]
    public async Task NamesTheLeaseAfterTheProcessorAndItsOwnerAfterTheInstance()
    {
        using var host = TestHost.Create(_client, options => options.InstanceName = "north/worker-1");
        string? owner = null;

        _ = await RunUntilAsync(host, _ => (owner = LeaseOwner()) is not null);

        Assert.Equal("north/worker-1", owner);
        Assert.StartsWith("orders-searchcosmos.test_", (string)Lease()["id"]!, StringComparison.Ordinal);

        // Stopping gives the lease up, so that another instance can take it without waiting for it to expire. The SDK
        // does not always wait for the release when it stops.
        await TestHost.WaitUntilAsync(() => Lease()["Owner"] is null);
    }

    [Fact]
    public async Task NamesTheInstanceAfterTheMachineAndProcessByDefault()
    {
        using var host = TestHost.Create(_client);
        string? owner = null;

        _ = await RunUntilAsync(host, _ => (owner = LeaseOwner()) is not null);

        Assert.Equal($"{Environment.MachineName}/{Environment.ProcessId}", owner);
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task IsolatesTheProcessorNameOnlyInDevelopment(string environment, bool isolated)
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");

        using var host = TestHost.Create(
            _client, options => options.IsolateProcessorNamePerMachine = true, environment: environment);

        host.Services.GetRequiredService<ItemRecorder>().Handle =
            (_, _) => throw ChangeFeedItemException.Permanent("Unknown type.");

        _ = await RunUntilAsync(host, _ => _gateway.Read("quarantine").Count == 1);

        var expected = isolated ? $"orders-search-{Environment.MachineName}" : "orders-search";
        Assert.Equal(expected, (string)Assert.Single(_gateway.Read("quarantine"))["processor"]!);
        Assert.StartsWith(expected + "cosmos.test_", (string)Lease()["id"]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartsWithNewChangesByDefault()
    {
        _gateway.Write("orders", """{ "id": "before", "partition": "customer-1", "_ts": 1700000000 }""");

        using var host = TestHost.Create(_client, options => options.StartFromBeginning = false);
        var written = false;

        var recorder = await RunUntilAsync(host, r =>
        {
            // The first read has set the start position by the time of the second.
            if (!written && FeedReads() > 1)
            {
                _gateway.Write("orders", """{ "id": "after", "partition": "customer-1" }""");
                written = true;
            }

            return !r.Items.IsEmpty;
        });

        Assert.Equal(["after"], recorder.Ids);
    }

    [Fact]
    public async Task StartsFromTheBeginning()
    {
        _gateway.Write("orders", """{ "id": "before", "partition": "customer-1", "_ts": 1700000000 }""");

        using var host = TestHost.Create(_client, options => options.StartFromBeginning = true);

        Assert.Equal(["before"], (await RunUntilAsync(host, r => !r.Items.IsEmpty)).Ids);
    }

    [Fact]
    public async Task ReadsAnIdleFeedAtThePollInterval()
    {
        using var host = TestHost.Create(_client, options => options.PollInterval = TimeSpan.FromMilliseconds(20));
        var started = TimeProvider.System.GetTimestamp();

        _ = await RunUntilAsync(host, _ => FeedReads() > 6);

        // The SDK's default is five seconds, which would make this at least 30.
        Assert.InRange(TimeProvider.System.GetElapsedTime(started), TimeSpan.Zero, TimeSpan.FromSeconds(25));
    }

    [Fact]
    public async Task StartsFromTheStartTime()
    {
        _gateway.Write("orders", """{ "id": "before", "partition": "customer-1", "_ts": 1700000000 }""");
        _gateway.Write("orders", """{ "id": "after", "partition": "customer-1", "_ts": 1700000100 }""");

        using var host = TestHost.Create(_client, options =>
        {
            options.StartFromBeginning = false;
            options.StartTime = DateTimeOffset.FromUnixTimeSeconds(1_700_000_050).ToOffset(TimeSpan.FromHours(5));
        });

        var recorder = await RunUntilAsync(host, r => !r.Items.IsEmpty);

        Assert.Equal(["after"], recorder.Ids);
    }

    [Fact]
    public async Task CreatesAnItemProcessorForEachBatch()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        _gateway.Write("orders", """{ "id": "order-2", "partition": "customer-1" }""");

        using var host = TestHost.Create(_client, options => options.MaxItemsPerBatch = 1);
        var recorder = await RunUntilAsync(host, r => r.Items.Count == 2);

        Assert.Equal(2, recorder.Processors.Count);
    }

    [Fact]
    public async Task EstimatesThePendingItems()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        _gateway.Write("orders", """{ "id": "order-2", "partition": "customer-1" }""");
        _gateway.Write("orders", """{ "id": "order-3", "partition": "customer-1" }""");

        var metrics = new RecordingChangeFeedMetrics();
        using var host = TestHost.Create(
            _client,
            options =>
            {
                options.MaxItemsPerBatch = 1;
                options.LagEstimateInterval = TimeSpan.FromMilliseconds(20);
            },
            services => services.AddSingleton<IChangeFeedMetrics>(metrics));

        // The second item does not finish, so it and the third are pending.
        host.Services.GetRequiredService<ItemRecorder>().Handle = (item, cancellationToken) =>
            item.Provenance.Id is "order-2"
                ? Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                : Task.CompletedTask;

        _ = await RunUntilAsync(host, _ => metrics.EstimatedPendingItems == 2);
    }

    [Fact]
    public async Task ContinuesWhenItCannotEstimateThePendingItems()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var metrics = new RecordingChangeFeedMetrics();
        var leaseQueries = 0;

        // The processor queries the leases before it reads the feed. The queries after that are for estimates.
        _gateway.Intercept = request =>
        {
            if (!request.Headers.Contains("x-ms-documentdb-isquery") || FeedReads() == 0)
            {
                return null;
            }

            _ = Interlocked.Increment(ref leaseQueries);
            return InMemoryCosmosGateway.Respond(HttpStatusCode.BadRequest);
        };

        using var host = TestHost.Create(
            _client,
            options => options.LagEstimateInterval = TimeSpan.FromMilliseconds(20),
            services => services.AddSingleton<IChangeFeedMetrics>(metrics));

        var written = false;

        var recorder = await RunUntilAsync(host, r =>
        {
            if (!written && Volatile.Read(ref leaseQueries) > 3)
            {
                _gateway.Write("orders", """{ "id": "order-2", "partition": "customer-1" }""");
                written = true;
            }

            return r.Items.Count == 2;
        });

        Assert.Equal(["order-1", "order-2"], recorder.Ids);
        Assert.Equal(-1, metrics.EstimatedPendingItems);
    }

    [Fact]
    public async Task PrefersTheServicesRegisteredForTheProcessor()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        var store = new FakeQuarantineStore();

        using var host = TestHost.Create(_client, configureServices: services => services
            .AddKeyedSingleton<IChangeFeedQuarantineStore>(TestHost.ProcessorName, store)
            .AddKeyedSingleton<IChangeFeedFailureClassifier, EverythingIsPermanent>(TestHost.ProcessorName)
            .AddSingleton<IChangeFeedFailureClassifier>(ChangeFeedFailureClassifier.Default));

        host.Services.GetRequiredService<ItemRecorder>().Handle = (_, _) => throw new TimeoutException();

        _ = await RunUntilAsync(host, _ => !store.Items.IsEmpty);

        Assert.Equal("order-1", Assert.Single(store.Items).Source.Id);
        Assert.Empty(_gateway.Read("quarantine"));
    }

    [Fact]
    public async Task UsesTheClassifierRegisteredForEveryProcessor()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");

        using var host = TestHost.Create(_client, configureServices: services => services
            .AddSingleton<IChangeFeedFailureClassifier, EverythingIsPermanent>());

        host.Services.GetRequiredService<ItemRecorder>().Handle = (_, _) => throw new TimeoutException();

        var recorder = await RunUntilAsync(host, r => _gateway.Read("quarantine").Count == 1 || r.Items.Count > 1);

        _ = Assert.Single(recorder.Items);
        _ = Assert.Single(_gateway.Read("quarantine"));
    }

    [Fact]
    public async Task UsesTheKeyedClient()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");

        using var host = TestHost.Create(
            client: null,
            options => options.CosmosClientKey = "shop",
            services => services.AddKeyedSingleton("shop", _client));

        Assert.Equal(["order-1"], (await RunUntilAsync(host, r => !r.Items.IsEmpty)).Ids);
    }

    [Fact]
    public async Task DoesNothingWhenDisabled()
    {
        using var host = TestHost.Create(client: null, options => options.Enabled = false);

        await host.StartAsync(TestContext.Current.CancellationToken);
        var service = Assert.IsType<ChangeFeedProcessorHost>(Assert.Single(host.Services.GetServices<IHostedService>()));
        await TestHost.WaitUntilAsync(() => service.ExecuteTask!.IsCompletedSuccessfully);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RefusesToStartWithInvalidOptions()
    {
        using var host = TestHost.Create(_client, options => options.QuarantineContainerName = string.Empty);

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(nameof(ChangeFeedHostOptions.QuarantineContainerName), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesTwoProcessorsWithTheSameName()
    {
        var services = new ServiceCollection()
            .AddCosmosChangeFeedProcessor<RecordingItemProcessor>("orders-search", _ => { })
            .AddCosmosChangeFeedProcessor<RecordingItemProcessor>("orders-mail", _ => { });

        var exception = Assert.Throws<ArgumentException>(
            () => services.AddCosmosChangeFeedProcessor<ScriptedItemProcessor>("orders-search", _ => { }));

        Assert.Equal("processorName", exception.ParamName);
        Assert.Contains("'orders-search'", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, services.Count(service => service.ServiceType == typeof(IHostedService)));
    }

    [Fact]
    public void KeepsTheProcessorNameItWasRegisteredWith()
    {
        using var host = TestHost.Create(_client, options => options.ProcessorName = "something else");

        var options = host.Services.GetRequiredService<IOptionsMonitor<ChangeFeedHostOptions>>()
            .Get(TestHost.ProcessorName);

        Assert.Equal(TestHost.ProcessorName, options.ProcessorName);
    }

    // Each of these runs after the callback of the registration.
    [Theory]
    [InlineData("Configure", true)]
    [InlineData("PostConfigure", true)]
    [InlineData("ConfigureAll", true)]
    [InlineData("PostConfigureAll", true)]
    [InlineData("PostConfigure", false)]
    public void LaterConfigurationCannotChangeTheProcessorName(string kind, bool enabled)
    {
        var services = new ServiceCollection()
            .AddCosmosChangeFeedProcessor<RecordingItemProcessor>("search", Configure)
            .AddCosmosChangeFeedProcessor<RecordingItemProcessor>("mail", Configure);

        _ = kind switch
        {
            "Configure" => services.Configure<ChangeFeedHostOptions>("search", Rename),
            "PostConfigure" => services.PostConfigure<ChangeFeedHostOptions>("search", Rename),
            "ConfigureAll" => services.ConfigureAll<ChangeFeedHostOptions>(Rename),
            _ => services.PostConfigureAll<ChangeFeedHostOptions>(Rename),
        };

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var monitor = provider.GetRequiredService<IOptionsMonitor<ChangeFeedHostOptions>>();
        var snapshot = scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<ChangeFeedHostOptions>>();

        Assert.Equal("search", monitor.Get("search").ProcessorName);
        Assert.Equal("mail", monitor.Get("mail").ProcessorName);
        Assert.Equal("search", snapshot.Get("search").ProcessorName);
        Assert.Equal("shop", monitor.Get("search").DatabaseName);

        static void Rename(ChangeFeedHostOptions options) => options.ProcessorName = "mail";

        void Configure(ChangeFeedHostOptions options)
        {
            options.Enabled = enabled;
            options.DatabaseName = "shop";
            options.SourceContainerName = "orders";
            options.LeaseContainerName = "leases";
            options.QuarantineContainerName = "quarantine";
        }
    }

    // A name that no lease could have, and a null one, are replaced like any other.
    [Theory]
    [InlineData("orders-mail")]
    [InlineData("orders/mail")]
    [InlineData(null)]
    public async Task LeasesKeepTheRegisteredNameWhateverLaterConfigurationSays(string? name)
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");
        using var logs = new RecordingLoggerProvider();

        using var host = TestHost.Create(_client, configureServices: services => services
            .AddLogging(logging => logging.AddProvider(logs))
            .PostConfigure<ChangeFeedHostOptions>(TestHost.ProcessorName, options => options.ProcessorName = name!));

        host.Services.GetRequiredService<ItemRecorder>().Handle =
            (_, _) => throw ChangeFeedItemException.Permanent("Unknown type.");

        _ = await RunUntilAsync(host, _ => _gateway.Read("quarantine").Count == 1);

        Assert.StartsWith("orders-searchcosmos.test_", (string)Lease()["id"]!, StringComparison.Ordinal);
        Assert.Equal("orders-search", (string)Assert.Single(_gateway.Read("quarantine"))["processor"]!);

        // The override used to choose the leases, so say that it no longer does.
        var warning = Assert.Single(logs.Entries, entry => entry.Level is LogLevel.Warning
            && entry.Message.Contains(nameof(ChangeFeedHostOptions.ProcessorName), StringComparison.Ordinal));
        Assert.Contains("'orders-search'", warning.Message, StringComparison.Ordinal);
    }

    // An application can replace the monitor with one that does not validate.
    [Fact]
    public async Task LeasesKeepTheRegisteredNameWithAnotherOptionsMonitor()
    {
        _gateway.Write("orders", """{ "id": "order-1", "partition": "customer-1" }""");

        using var host = TestHost.Create(_client, configureServices: services => services
            .AddSingleton<IOptionsMonitor<ChangeFeedHostOptions>>(new FixedOptions(new ChangeFeedHostOptions
            {
                Enabled = true,
                ProcessorName = "orders-mail",
                DatabaseName = "shop",
                SourceContainerName = "orders",
                LeaseContainerName = "leases",
                QuarantineContainerName = "quarantine",
                StartFromBeginning = true,
                PollInterval = TimeSpan.FromMilliseconds(20),
            })));

        _ = await RunUntilAsync(host, r => !r.Items.IsEmpty);

        Assert.StartsWith("orders-searchcosmos.test_", (string)Lease()["id"]!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TestHost.ProcessorName, true)]
    [InlineData("orders-mail", false)]
    public async Task ARenamedProcessorStillNeedsAStoreOrContainerOfItsOwn(string storeKey, bool starts)
    {
        using var host = TestHost.Create(
            _client,
            options => options.QuarantineContainerName = string.Empty,
            services => services
                .AddKeyedSingleton<IChangeFeedQuarantineStore, FakeQuarantineStore>(storeKey)
                .PostConfigure<ChangeFeedHostOptions>(
                    TestHost.ProcessorName, options => options.ProcessorName = "orders-mail"));

        if (starts)
        {
            _ = await RunUntilAsync(host, _ => LeaseOwner() is not null);
            return;
        }

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));
        Assert.Contains(nameof(ChangeFeedHostOptions.QuarantineContainerName), exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task TheDevelopmentSuffixFollowsTheRegisteredName(string environment, bool isolated)
    {
        using var host = TestHost.Create(
            _client,
            options => options.IsolateProcessorNamePerMachine = true,
            services => services.PostConfigure<ChangeFeedHostOptions>(
                TestHost.ProcessorName, options => options.ProcessorName = "orders-mail"),
            environment);

        _ = await RunUntilAsync(host, _ => LeaseOwner() is not null);

        var expected = isolated ? $"orders-search-{Environment.MachineName}" : "orders-search";
        Assert.StartsWith(expected + "cosmos.test_", (string)Lease()["id"]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARegistrationWithNoLaterNameGivesNoWarning()
    {
        using var logs = new RecordingLoggerProvider();
        using var host = TestHost.Create(
            _client,
            options => options.ProcessorName = "something else",
            services => services.AddLogging(logging => logging.AddProvider(logs)));

        _ = await RunUntilAsync(host, _ => LeaseOwner() is not null);

        Assert.DoesNotContain(
            logs.Entries,
            entry => entry.Message.Contains(nameof(ChangeFeedHostOptions.ProcessorName), StringComparison.Ordinal));
    }

    public void Dispose()
    {
        _client.Dispose();
        _gateway.Dispose();
    }

    private static async Task<ItemRecorder> RunUntilAsync(IHost host, Func<ItemRecorder, bool> condition)
    {
        var recorder = host.Services.GetRequiredService<ItemRecorder>();

        await host.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
        await TestHost.WaitUntilAsync(() => condition(recorder)).ConfigureAwait(false);
        await host.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

        return recorder;
    }

    private static bool ReportsAnError(LogEntry entry)
    {
        return entry.Level is LogLevel.Error && entry.Message.Contains("reported an error", StringComparison.Ordinal);
    }

    private static bool IsFeedRead(HttpRequestMessage request)
    {
        return request.Method == HttpMethod.Get
            && request.RequestUri!.AbsolutePath.EndsWith("/orders/docs", StringComparison.Ordinal);
    }

    private static HttpResponseMessage WithPosition(HttpResponseMessage response, string position)
    {
        _ = response.Headers.TryAddWithoutValidation("etag", position);
        return response;
    }

    private int FeedReads()
    {
        return _gateway.Requests.Count(request => request.EndsWith("/orders/docs", StringComparison.Ordinal));
    }

    private JsonObject Lease()
    {
        return Assert.Single(_gateway.Read("leases"), document => document.ContainsKey("LeaseToken"));
    }

    private string? LeaseOwner()
    {
        return _gateway.Read("leases")
            .Where(document => document.ContainsKey("LeaseToken"))
            .Select(document => (string?)document["Owner"])
            .SingleOrDefault();
    }

    private sealed class FixedOptions(ChangeFeedHostOptions options) : IOptionsMonitor<ChangeFeedHostOptions>
    {
        public ChangeFeedHostOptions CurrentValue => options;

        public ChangeFeedHostOptions Get(string? name)
        {
            return options;
        }

        public IDisposable? OnChange(Action<ChangeFeedHostOptions, string?> listener)
        {
            return null;
        }
    }

    private sealed class CannotBeDisposed : IChangeFeedItemProcessor, IAsyncDisposable
    {
        public ValueTask ProcessAsync(ChangeFeedItem item, CancellationToken cancellationToken)
        {
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.FromException(new InvalidOperationException("The transaction cannot be ended."));
        }
    }

    private sealed class EverythingIsPermanent : IChangeFeedFailureClassifier
    {
        public ChangeFeedItemFailureKind Classify(Exception exception)
        {
            return ChangeFeedItemFailureKind.Permanent;
        }
    }
}
