// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Validates <see cref="ChangeFeedHostOptions"/> when the host starts.
/// </summary>
internal sealed class ChangeFeedHostOptionsValidation : IValidateOptions<ChangeFeedHostOptions>
{
    public ValidateOptionsResult Validate(string? name, ChangeFeedHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
        {
            // A disabled processor never starts, so an environment without its containers need not name them.
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        foreach (var (label, value) in new[]
        {
            (nameof(options.ProcessorName), options.ProcessorName),
            (nameof(options.ProcessorVersion), options.ProcessorVersion),
            (nameof(options.DatabaseName), options.DatabaseName),
            (nameof(options.SourceContainerName), options.SourceContainerName),
            (nameof(options.LeaseContainerName), options.LeaseContainerName),
            (nameof(options.QuarantineContainerName), options.QuarantineContainerName),
        })
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                failures.Add($"{label} is required when the processor is enabled.");
            }
        }

        if (options.InstanceName is not null && string.IsNullOrWhiteSpace(options.InstanceName))
        {
            failures.Add($"{nameof(options.InstanceName)} cannot be empty when set.");
        }

        if (!options.SourcePartitionKeyPath.StartsWith('/', StringComparison.Ordinal))
        {
            failures.Add($"{nameof(options.SourcePartitionKeyPath)} must start with '/'.");
        }

        if (options.MaxAttempts < 1)
        {
            failures.Add($"{nameof(options.MaxAttempts)} must be at least 1.");
        }

        if (options.RetryDelay < TimeSpan.Zero)
        {
            failures.Add($"{nameof(options.RetryDelay)} cannot be negative.");
        }

        if (options.MaxRetryDelay < options.RetryDelay)
        {
            failures.Add($"{nameof(options.MaxRetryDelay)} cannot be less than {nameof(options.RetryDelay)}.");
        }

        if (options.MaxQuarantinedDocumentBytes < 0)
        {
            failures.Add($"{nameof(options.MaxQuarantinedDocumentBytes)} cannot be negative.");
        }

        if (options.QuarantineTimeToLive is { } quarantineTimeToLive
            && (quarantineTimeToLive <= TimeSpan.Zero || Math.Ceiling(quarantineTimeToLive.TotalSeconds) > int.MaxValue))
        {
            failures.Add(
                $"{nameof(options.QuarantineTimeToLive)} must be positive and at most {int.MaxValue} seconds when set.");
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

        if (options.LagEstimateInterval <= TimeSpan.Zero)
        {
            failures.Add($"{nameof(options.LagEstimateInterval)} must be positive.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
