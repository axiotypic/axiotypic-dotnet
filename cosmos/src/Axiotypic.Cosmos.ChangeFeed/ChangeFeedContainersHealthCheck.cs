// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Net;
using Microsoft.Azure.Cosmos;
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
        var options = _optionsMonitor.Get(_optionsName);

        if (!options.Enabled)
        {
            return HealthCheckResult.Healthy("The processor is disabled by configuration.");
        }

        var database = options.GetCosmosClient(_serviceProvider).GetDatabase(options.DatabaseName);
        var failures = new List<string>();

        var source = await ReadContainerAsync(database, options.SourceContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        _ = await ReadContainerAsync(database, options.LeaseContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        var quarantine = await ReadContainerAsync(database, options.QuarantineContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        await VerifyQuarantineReadAsync(database, options.QuarantineContainerName, failures, cancellationToken)
            .ConfigureAwait(false);

        if (source is not null)
        {
            if (!string.Equals(source.PartitionKeyPath, options.SourcePartitionKeyPath, StringComparison.Ordinal))
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Container '{options.SourceContainerName}' has partition key path '{source.PartitionKeyPath}', but the processor reads partitions from '{options.SourcePartitionKeyPath}'."));
            }

            if (options.ExpectedSourceDefaultTimeToLive is { } expectedTtl
                && source.DefaultTimeToLive != expectedTtl)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Container '{options.SourceContainerName}' has DefaultTimeToLive '{source.DefaultTimeToLive?.ToString(CultureInfo.InvariantCulture) ?? "(none)"}', expected '{expectedTtl}'."));
            }
        }

        // Cosmos ignores an item's ttl in a container without a default, so the records would never expire.
        if (quarantine is not null && options.QuarantineTimeToLive is not null && quarantine.DefaultTimeToLive is null)
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Container '{options.QuarantineContainerName}' has no DefaultTimeToLive, so the records that processor '{options.ProcessorName}' quarantines would never expire; set it (-1 turns on per-item expiry only)."));
        }

        return failures.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy(string.Join(" ", failures));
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
            $"Container '{containerName}' does not permit the quarantine item point-read required to verify deterministic-id conflicts ({statusCode}); grant items/read on this container."));
    }
}
