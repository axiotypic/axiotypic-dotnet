// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class RetryBackoffTests
{
    [Theory]
    [InlineData(1, 1_000)]
    [InlineData(2, 2_000)]
    [InlineData(5, 16_000)]
    [InlineData(6, 30_000)]
    [InlineData(100, 30_000)]
    [InlineData(int.MaxValue, 30_000)]
    public void TheLimitDoublesUpToTheMaximum(int failedAttempts, double expectedMilliseconds)
    {
        var limit = RetryBackoff.GetLimit(
            failedAttempts,
            ChangeFeedHostOptions.DefaultRetryDelay,
            ChangeFeedHostOptions.DefaultMaxRetryDelay);

        Assert.Equal(expectedMilliseconds, limit.TotalMilliseconds);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, 0)]
    [InlineData(0, 0)]
    public void DoesNotWaitWithoutADelay(int retryMilliseconds, int maxMilliseconds)
    {
        var retryDelay = TimeSpan.FromMilliseconds(retryMilliseconds);
        var maxRetryDelay = TimeSpan.FromMilliseconds(maxMilliseconds);

        Assert.Equal(TimeSpan.Zero, RetryBackoff.NextDelay(1, retryDelay, maxRetryDelay));
        Assert.Equal(TimeSpan.Zero, RetryBackoff.NextDelay(int.MaxValue, retryDelay, maxRetryDelay));
    }

    [Fact]
    public void GivesADelayThatATimerCanWaitHoweverLongTheMaximum()
    {
        var delay = RetryBackoff.NextDelay(100, TimeSpan.MaxValue, TimeSpan.MaxValue);

        Assert.InRange(delay.TotalMilliseconds, 0, int.MaxValue);
        Assert.True(Task.Delay(delay, new CancellationToken(canceled: true)).IsCanceled);
    }

    [Fact]
    public void DelaysAreSpreadUpToTheLimit()
    {
        var delays = Enumerable.Range(0, 1000)
            .Select(_ => RetryBackoff.NextDelay(1, TimeSpan.FromMilliseconds(3), TimeSpan.FromSeconds(1)))
            .Select(delay => (int)delay.TotalMilliseconds);

        // The chance that one of the four is missing is less than 1 in 10^124.
        Assert.Equal([0, 1, 2, 3], delays.Distinct().Order());
    }
}
