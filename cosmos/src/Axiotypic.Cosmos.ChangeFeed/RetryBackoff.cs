// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Chooses how long to wait before an item is attempted again.
/// </summary>
internal static class RetryBackoff
{
    /// <summary>
    /// Gets a random delay from zero to <see cref="GetLimit"/>, so that instances that fail together do not retry
    /// together.
    /// </summary>
    public static TimeSpan NextDelay(int failedAttempts, TimeSpan retryDelay, TimeSpan maxRetryDelay)
    {
        var limit = (int)GetLimit(failedAttempts, retryDelay, maxRetryDelay).TotalMilliseconds;

        // CA5394 rules out the cheaper Random, although nothing here needs the delay to be unpredictable.
        return TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(limit + 1));
    }

    /// <summary>
    /// Gets the longest delay after <paramref name="failedAttempts"/>. It is <paramref name="retryDelay"/> after the
    /// first, and doubles after each later one up to <paramref name="maxRetryDelay"/>.
    /// </summary>
    internal static TimeSpan GetLimit(int failedAttempts, TimeSpan retryDelay, TimeSpan maxRetryDelay)
    {
        if (retryDelay <= TimeSpan.Zero || maxRetryDelay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        // The power can be infinite, but the smaller of the two is not. It is also limited to what the random number
        // generator accepts, which is 24 days.
        var limit = Math.Min(
            retryDelay.TotalMilliseconds * Math.Pow(2, failedAttempts - 1),
            maxRetryDelay.TotalMilliseconds);

        return TimeSpan.FromMilliseconds(Math.Min(limit, int.MaxValue - 1));
    }
}
