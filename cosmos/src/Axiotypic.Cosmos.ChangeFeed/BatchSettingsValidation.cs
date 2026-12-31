// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Checks the settings that a <see cref="ChangeFeedBatchProcessor"/> uses, for a host and for one that runs without it.
/// </summary>
internal static class BatchSettingsValidation
{
    // Each attempt takes several kilobytes of a quarantine record, whose size Cosmos limits.
    private const int MaxMaxAttempts = 100;

    /// <summary>
    /// Describes each invalid setting, or returns null if there is none. It then allocates nothing, because it runs
    /// for each batch.
    /// </summary>
    public static List<string>? FindFailures(ChangeFeedHostOptions options)
    {
        List<string>? failures = null;

        if (options.MaxAttempts is < 1 or > MaxMaxAttempts)
        {
            Add($"{nameof(options.MaxAttempts)} must be from 1 to {MaxMaxAttempts}.");
        }

        if (options.RetryDelay < TimeSpan.Zero)
        {
            Add($"{nameof(options.RetryDelay)} cannot be negative.");
        }

        if (options.MaxRetryDelay < options.RetryDelay)
        {
            Add($"{nameof(options.MaxRetryDelay)} cannot be less than {nameof(options.RetryDelay)}.");
        }

        if (options.MaxQuarantinedDocumentBytes < 0)
        {
            Add($"{nameof(options.MaxQuarantinedDocumentBytes)} cannot be negative.");
        }

        if (options.QuarantineTimeToLive is { } quarantineTimeToLive
            && (quarantineTimeToLive <= TimeSpan.Zero || RoundUpToSeconds(quarantineTimeToLive) > int.MaxValue))
        {
            Add($"{nameof(options.QuarantineTimeToLive)} must be positive and at most {int.MaxValue} seconds when set.");
        }

        return failures;

        void Add(string failure) => (failures ??= []).Add(failure);
    }

    /// <summary>
    /// Rounds a positive time up to whole seconds, as Cosmos stores a time to live. It counts in ticks, because
    /// <see cref="TimeSpan.TotalSeconds"/> can round one away.
    /// </summary>
    public static long RoundUpToSeconds(TimeSpan positiveTime)
    {
        return 1 + ((positiveTime.Ticks - 1) / TimeSpan.TicksPerSecond);
    }
}
