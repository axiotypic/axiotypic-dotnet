// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Tests;

/// <summary>The test releases each timer in turn. No timer advances with real time.</summary>
internal sealed class StopClock : TimeProvider
{
    /// <summary>How long the guide says that the last message has.</summary>
    public static readonly TimeSpan LastMessageLimit = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(15);
    private ITimer? _deadline;

    public TimeSpan? Limit { get; private set; }

    public TaskCompletionSource<ITimer> Notice { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The time that the last message has. There is no timer if the message is written at once.</summary>
    public TaskCompletionSource<ITimer> LastMessage { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, period);
        if (dueTime == TimeSpan.FromSeconds(1))
        {
            Notice.SetResult(timer);
        }
        else if (dueTime == LastMessageLimit)
        {
            LastMessage.SetResult(timer);
        }
        else
        {
            Limit = dueTime;
            _deadline = timer;
        }

        return timer;
    }

    public async Task ReachNoticeAsync()
    {
        var timer = await Notice.Task.WaitAsync(s_limit, TestContext.Current.CancellationToken);
        Assert.True(timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan));
    }

    public void ReachLimit() => Assert.True(_deadline!.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan));
}
