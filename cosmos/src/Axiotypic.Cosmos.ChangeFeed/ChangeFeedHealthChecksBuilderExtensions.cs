// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Registers health checks for change feed processors.
/// </summary>
public static class ChangeFeedHealthChecksBuilderExtensions
{
    /// <summary>
    /// Adds a health check for the containers of the processor named <paramref name="processorName"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is unhealthy unless the source, lease and quarantine containers exist with the partition key paths
    /// that the processor needs, the source container has the time to live that the options expect, and the
    /// client can read items in the quarantine container. If
    /// <see cref="ChangeFeedHostOptions.QuarantineTimeToLive"/> is set, the quarantine container must also
    /// have a <c>DefaultTimeToLive</c>. A processor with an <see cref="IChangeFeedQuarantineStore"/> of its own
    /// needs no quarantine container.
    /// </para>
    /// <para>
    /// It does not check that the client can write to the lease and quarantine containers. A processor that
    /// is not enabled is healthy.
    /// </para>
    /// <para>
    /// Once the host has started, the check uses the options that the processor started with, as the processor does. A
    /// later change to them has no effect until you restart the host. Before that, the check uses the current options.
    /// </para>
    /// <para>
    /// Each check reads the metadata of up to three containers. Cosmos limits how often an account's metadata
    /// can be read, whatever its throughput, so do not run the check every few seconds.
    /// </para>
    /// </remarks>
    /// <param name="builder">The health checks builder.</param>
    /// <param name="name">The health check's name.</param>
    /// <param name="processorName">The processor name that you gave to
    /// <see cref="ChangeFeedServiceCollectionExtensions.AddCosmosChangeFeedProcessor"/>.</param>
    /// <param name="tags">Tags for the health check, if any.</param>
    /// <returns>The health checks builder.</returns>
    public static IHealthChecksBuilder AddCosmosChangeFeedContainers(
        this IHealthChecksBuilder builder,
        string name,
        string processorName,
        IEnumerable<string>? tags = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(processorName);

        return builder.Add(new HealthCheckRegistration(
            name,
            serviceProvider => new ChangeFeedContainersHealthCheck(
                processorName,
                serviceProvider,
                serviceProvider.GetRequiredService<IOptionsMonitor<ChangeFeedHostOptions>>()),
            HealthStatus.Unhealthy,
            tags));
    }
}
