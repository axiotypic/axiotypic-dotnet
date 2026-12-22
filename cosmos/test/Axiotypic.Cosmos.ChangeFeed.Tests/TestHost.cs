// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

/// <summary>
/// Creates hosts that process the <c>orders</c> container.
/// </summary>
internal static class TestHost
{
    public const string ProcessorName = "orders-search";

    public static IHost Create(
        CosmosClient? client,
        Action<ChangeFeedHostOptions>? configure = null,
        Action<IServiceCollection>? configureServices = null,
        string environment = "Production")
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment,
        });

        _ = builder.Services.AddSingleton<ItemRecorder>();

        if (client is not null)
        {
            _ = builder.Services.AddSingleton(client);
        }

        configureServices?.Invoke(builder.Services);

        _ = builder.Services.AddCosmosChangeFeedProcessor<RecordingItemProcessor>(ProcessorName, options =>
        {
            options.Enabled = true;
            options.DatabaseName = "shop";
            options.SourceContainerName = "orders";
            options.LeaseContainerName = "leases";
            options.QuarantineContainerName = "quarantine";
            options.StartFromBeginning = true;
            options.PollInterval = TimeSpan.FromMilliseconds(20);
            options.MaxAttempts = 2;
            options.RetryDelay = TimeSpan.Zero;

            configure?.Invoke(options);
        });

        return builder.Build();
    }

    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        // Long enough for a cold start of the Cosmos SDK on a busy build machine.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));

        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token).ConfigureAwait(false);
        }
    }
}
