// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Validates <see cref="ChangeFeedHostOptions"/> when the host starts.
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

        if (!options.Enabled)
        {
            // A disabled processor never starts, so an environment without its containers need not name them.
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        // The key of a registered processor's services. Configuration that runs after the registration can change the
        // property, but not the key.
        var processorName = name is not null && _serviceProvider.HasProcessor(name) ? name : options.ProcessorName;
        var usesQuarantineContainer = !_serviceProvider.HasQuarantineStore(processorName);

        if (!string.Equals(options.ProcessorName, processorName, StringComparison.Ordinal))
        {
            // Two processors with one name would share leases and divide the work between them.
            failures.Add(DescribeRename(processorName, options.ProcessorName));
        }

        foreach (var (label, value) in new[]
        {
            (nameof(options.ProcessorName), processorName),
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

        if (processorName.AsSpan().ContainsAny(s_forbiddenNameCharacters))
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

        if (options.HasConflictingClientKeys)
        {
            // Which one was set last depends on the order that configuration sets properties in. The wrong client could
            // read another account. The message leaves out the keys, in case one is a credential set by mistake.
            failures.Add(
                $"{nameof(options.CosmosClientServiceKey)} and its obsolete name CosmosClientKey are set to different keys. Set only {nameof(options.CosmosClientServiceKey)}.");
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

    /// <summary>
    /// Says how to correct options whose name is not the one that the processor was registered with.
    /// </summary>
    internal static string DescribeRename(string registeredName, string? otherName)
    {
        const string Name = nameof(ChangeFeedHostOptions.ProcessorName);
        var failure = $"{Name} is '{otherName}', but the processor is registered as '{registeredName}', which identifies its leases.";

        // No processor can have run with a name that is not usable, so it has no position to keep.
        return IsUsableName(otherName)
            ? $"{failure} To keep a position saved under '{otherName}', register the processor as '{otherName}', change the keys of its services and the name of its options to match, and then remove the configuration that sets {Name}. If you only remove that configuration, the processor uses the leases of '{registeredName}' and can skip changes."
            : $"{failure} Remove the configuration that sets {Name}.";
    }

    private static bool IsUsableName(string? name)
    {
        return !string.IsNullOrWhiteSpace(name) && !name.AsSpan().ContainsAny(s_forbiddenNameCharacters);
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
