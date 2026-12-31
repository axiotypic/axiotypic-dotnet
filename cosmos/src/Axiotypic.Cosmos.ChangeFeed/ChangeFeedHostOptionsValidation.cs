// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Validates <see cref="ChangeFeedHostOptions"/> when the host starts, and gives a processor back the name that it was
/// registered with.
/// </summary>
internal sealed class ChangeFeedHostOptionsValidation : IValidateOptions<ChangeFeedHostOptions>
{
    // The SDK starts the id of each lease document with the processor name. An id cannot contain the first two of
    // these, and the SDK does not escape the next three in the document's URL or the last in the query for the
    // leases.
    private const string ForbiddenNameCharacters = @"/\?#%'";

    private static readonly SearchValues<char> s_forbiddenNameCharacters = SearchValues.Create(ForbiddenNameCharacters);

    private static readonly TimeSpan s_minInterval = TimeSpan.FromMilliseconds(1);

    // The longest time that Task.Delay and PeriodicTimer accept.
    private static readonly TimeSpan s_maxInterval = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private readonly IServiceProvider _serviceProvider;

    public ChangeFeedHostOptionsValidation(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public ValidateOptionsResult Validate(string? name, ChangeFeedHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        RestoreProcessorName(name, options);

        if (!options.Enabled)
        {
            // A disabled processor never starts, so an environment without its containers need not name them.
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        var usesQuarantineContainer = !_serviceProvider.HasQuarantineStore(options.ProcessorName);

        foreach (var (label, value) in new[]
        {
            (nameof(options.ProcessorName), options.ProcessorName),
            (nameof(options.ProcessorVersion), options.ProcessorVersion),
            (nameof(options.DatabaseName), options.DatabaseName),
            (nameof(options.SourceContainerName), options.SourceContainerName),
            (nameof(options.LeaseContainerName), options.LeaseContainerName),
        })
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                failures.Add($"{label} is required when the processor is enabled.");
            }
        }

        if (usesQuarantineContainer && string.IsNullOrWhiteSpace(options.QuarantineContainerName))
        {
            failures.Add($"{nameof(options.QuarantineContainerName)} is required when the processor is enabled.");
        }

        if (options.ProcessorName.AsSpan().ContainsAny(s_forbiddenNameCharacters))
        {
            failures.Add($"{nameof(options.ProcessorName)} cannot contain {ForbiddenNameCharacters}.");
        }

        // The processor would receive everything that it writes to the source container, and could write again
        // each time.
        if (!string.IsNullOrWhiteSpace(options.SourceContainerName))
        {
            if (string.Equals(options.LeaseContainerName, options.SourceContainerName, StringComparison.Ordinal))
            {
                failures.Add($"{nameof(options.LeaseContainerName)} cannot be the source container.");
            }

            if (usesQuarantineContainer
                && string.Equals(options.QuarantineContainerName, options.SourceContainerName, StringComparison.Ordinal))
            {
                failures.Add($"{nameof(options.QuarantineContainerName)} cannot be the source container.");
            }
        }

        // Leases are partitioned by id, and quarantine records by partition.
        if (usesQuarantineContainer
            && !string.IsNullOrWhiteSpace(options.LeaseContainerName)
            && string.Equals(options.QuarantineContainerName, options.LeaseContainerName, StringComparison.Ordinal))
        {
            failures.Add($"{nameof(options.QuarantineContainerName)} cannot be the lease container.");
        }

        if (options.InstanceName is not null && string.IsNullOrWhiteSpace(options.InstanceName))
        {
            failures.Add($"{nameof(options.InstanceName)} cannot be empty when set.");
        }

        if (options.SourcePartitionKeyPath is not ['/', not '/', ..])
        {
            failures.Add($"{nameof(options.SourcePartitionKeyPath)} must be a path, such as '/partition'.");
        }

        if (BatchSettingsValidation.FindFailures(options) is { } batchFailures)
        {
            failures.AddRange(batchFailures);
        }

        if (options.MaxItemsPerBatch is < 1)
        {
            failures.Add($"{nameof(options.MaxItemsPerBatch)} must be at least 1 when set.");
        }

        if (options.StartFromBeginning && options.StartTime is not null)
        {
            failures.Add(
                $"{nameof(options.StartFromBeginning)} and {nameof(options.StartTime)} are alternatives; set at most one.");
        }

        if (options.PollInterval is { } pollInterval && !IsInterval(pollInterval))
        {
            failures.Add(DescribeInterval(nameof(options.PollInterval)));
        }

        if (!IsInterval(options.LagEstimateInterval))
        {
            failures.Add(DescribeInterval(nameof(options.LagEstimateInterval)));
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    // Validation is the only step that runs after every Configure and PostConfigure callback. The host uses the
    // registered name whatever this property says. Restoring it here means that whoever reads the options sees it too.
    private void RestoreProcessorName(string? name, ChangeFeedHostOptions options)
    {
        if (name is null
            || string.Equals(options.ProcessorName, name, StringComparison.Ordinal)
            || !_serviceProvider.HasProcessor(name))
        {
            return;
        }

        // The callback of the registration cannot cause this, because the registration has already replaced its value.
        if (options.Enabled && _serviceProvider.GetService<ILogger<ChangeFeedProcessorHost>>() is { } logger)
        {
            ChangeFeedLog.ProcessorNameIgnored(logger, name, options.ProcessorName);
        }

        options.ProcessorName = name;
    }

    private static bool IsInterval(TimeSpan value)
    {
        return value >= s_minInterval && value <= s_maxInterval;
    }

    private static string DescribeInterval(string name)
    {
        return $"{name} must be from 1 millisecond to {s_maxInterval:c}.";
    }
}
