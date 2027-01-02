// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Checks that a processor's source, lease and quarantine containers exist and are set up as it needs.
/// </summary>
/// <remarks>
/// The quarantine container matters most. A processor that cannot use it runs normally until the first
/// item that it has to quarantine, and then stops at that item.
/// </remarks>
internal sealed class ChangeFeedContainersHealthCheck : IHealthCheck
{
    /// <summary>
    /// The id and partition of an item that should not exist. <see cref="QuarantinedChangeFeedItem.CreateId"/>
    /// cannot return it, because its ids end in a hyphen and a hash.
    /// </summary>
    internal const string QuarantineReadProbe = "__change_feed_quarantine_readiness_probe__";

    private readonly string _optionsName;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsMonitor<ChangeFeedHostOptions> _optionsMonitor;

    public ChangeFeedContainersHealthCheck(
        string optionsName,
        IServiceProvider serviceProvider,
        IOptionsMonitor<ChangeFeedHostOptions> optionsMonitor)
    {
        _optionsName = optionsName;
        _serviceProvider = serviceProvider;
        _optionsMonitor = optionsMonitor;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // The options of an unknown name have their defaults, so it would look like a disabled processor.
        if (!_serviceProvider.HasProcessor(_optionsName))
        {
            return HealthCheckResult.Unhealthy($"There is no change feed processor named '{_optionsName}'.");
        }

        // The host keeps the options that it started with, so check those. Until it starts, the current ones are the
        // best guess at what it will use.
        var options = _serviceProvider.GetRequiredKeyedService<ChangeFeedStartupOptions>(_optionsName).Value
            ?? _optionsMonitor.Get(_optionsName);

        if (!options.Enabled)
        {
            return HealthCheckResult.Healthy("The processor is disabled by configuration.");
        }

        var database = options.GetCosmosClient(_serviceProvider).GetDatabase(options.DatabaseName);
        var failures = new List<string>();

        await CheckSourceAsync(database, options, failures, cancellationToken).ConfigureAwait(false);
        await CheckLeasesAsync(database, options, failures, cancellationToken).ConfigureAwait(false);

        if (!_serviceProvider.HasQuarantineStore(_optionsName))
        {
            await CheckQuarantineAsync(database, options, failures, cancellationToken).ConfigureAwait(false);
        }

        return failures.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy(string.Join(" ", failures));
    }

    private static async Task CheckSourceAsync(
        Database database,
        ChangeFeedHostOptions options,
        List<string> failures,
        CancellationToken cancellationToken)
    {
        var source = await ReadContainerAsync(database, options.SourceContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        if (source is null)
        {
            return;
        }

        if (source.PartitionKeyPaths is not [var path]
            || !string.Equals(path, options.SourcePartitionKeyPath, StringComparison.Ordinal))
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{options.SourceContainerName}' has partition key path '{Describe(source.PartitionKeyPaths)}', but the processor reads partitions from '{options.SourcePartitionKeyPath}'."));
        }

        if (options.ExpectedSourceDefaultTimeToLive is { } expected && source.DefaultTimeToLive != expected)
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{options.SourceContainerName}' has DefaultTimeToLive '{source.DefaultTimeToLive?.ToString(CultureInfo.InvariantCulture) ?? "(none)"}', expected '{expected}'."));
        }
    }

    private static async Task CheckLeasesAsync(
        Database database,
        ChangeFeedHostOptions options,
        List<string> failures,
        CancellationToken cancellationToken)
    {
        var leases = await ReadContainerAsync(database, options.LeaseContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        // The SDK refuses to start with any other path. It accepts '/partitionKey' for accounts that cannot
        // partition by id, such as those with the Gremlin API.
        if (leases is not null && leases.PartitionKeyPaths is not ["/id" or "/partitionKey"])
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{options.LeaseContainerName}' has partition key path '{Describe(leases.PartitionKeyPaths)}', but leases need '/id'."));
        }
    }

    private async Task CheckQuarantineAsync(
        Database database,
        ChangeFeedHostOptions options,
        List<string> failures,
        CancellationToken cancellationToken)
    {
        var quarantine = await ReadContainerAsync(
            database, options.QuarantineContainerName, failures, cancellationToken).ConfigureAwait(false);

        await VerifyQuarantineReadAsync(database, options.QuarantineContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        if (quarantine is null)
        {
            return;
        }

        // With any other path, Cosmos refuses every record, because the partition key value that it is sent with
        // is not the one at that path. Trying to read an item, as above, does not find this.
        if (quarantine.PartitionKeyPaths is not ["/partition"])
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{options.QuarantineContainerName}' has partition key path '{Describe(quarantine.PartitionKeyPaths)}', but quarantine records need '/partition'."));
        }

        // Cosmos ignores an item's ttl in a container without a default, so the records would never expire.
        if (options.QuarantineTimeToLive is not null && quarantine.DefaultTimeToLive is null)
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{options.QuarantineContainerName}' has no DefaultTimeToLive, so the records that processor '{_optionsName}' quarantines would never expire; set it (-1 turns on per-item expiry only)."));
        }
    }

    // Not PartitionKeyPath, which throws for a container with a hierarchical partition key.
    private static string Describe(IReadOnlyList<string>? partitionKeyPaths)
    {
        return string.Join(", ", partitionKeyPaths ?? []);
    }

    private static async Task<ContainerProperties?> ReadContainerAsync(
        Database database,
        string containerName,
        List<string> failures,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await database
                .GetContainer(containerName)
                .ReadContainerAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            return response.Resource;
        }
        catch (CosmosException exception)
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{containerName}' is unreachable, does not exist, or does not let the client's identity read its metadata ({exception.StatusCode})."));

            return null;
        }
    }

    private static async Task VerifyQuarantineReadAsync(
        Database database,
        string containerName,
        List<string> failures,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await database
                .GetContainer(containerName)
                .ReadItemStreamAsync(
                    QuarantineReadProbe,
                    new PartitionKey(QuarantineReadProbe),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            // Not found shows that the client may read items, which is all that this checks.
            if (response.StatusCode != HttpStatusCode.NotFound && !response.IsSuccessStatusCode)
            {
                AddQuarantineReadFailure(containerName, response.StatusCode, failures);
            }
        }
        catch (CosmosException exception)
        {
            AddQuarantineReadFailure(containerName, exception.StatusCode, failures);
        }
    }

    private static void AddQuarantineReadFailure(
        string containerName,
        HttpStatusCode statusCode,
        List<string> failures)
    {
        failures.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"An item in container '{containerName}' could not be read ({statusCode}). The client's identity needs items/read on it, so that the processor can recognize a quarantine record that it has already stored."));
    }
}
