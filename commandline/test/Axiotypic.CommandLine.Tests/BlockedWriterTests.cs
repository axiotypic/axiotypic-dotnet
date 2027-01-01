// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.CommandLine.Tests;

/// <summary>What a run does after a cancellation while its error writer blocks.</summary>
public sealed class BlockedWriterTests : IDisposable
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan s_short = TimeSpan.FromMilliseconds(50);
    private readonly BlockingWriter _error = new();

    // The text is the start of the line that blocks. After it the run writes nothing, even once the writer goes on.
    [Theory]
    [InlineData("Canceling.", false)]
    [InlineData("Canceling.", true)]
    [InlineData("Canceled", false)]
    [InlineData("Canceled", true)]
    public async Task A_writer_that_blocks_a_message_holds_up_a_cancellation_for_five_seconds_at_most(string blocked, bool endsInTime)
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new StopClock();
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hang = new RootCommand();
        hang.SetAction((_, _) => end.Task);
        _error.Blocks = blocked;
        try
        {
            using var cancellation = new CancellationTokenSource();
            var run = Tool(hang, clock: clock).RunAsync([], TextWriter.Null, _error, cancellation.Token);
            await cancellation.CancelAsync();
            await clock.ReachNoticeAsync();
            if (blocked == "Canceling.")
            {
                await _error.Blocked.Task.WaitAsync(s_limit, token);
            }

            if (endsInTime)
            {
                end.SetCanceled(token);
            }
            else
            {
                clock.ReachLimit();
            }

            var lastMessage = await clock.LastMessage.Task.WaitAsync(s_limit, token);
            await _error.Blocked.Task.WaitAsync(s_limit, token);
            Assert.False(run.IsCompleted);
            Assert.True(lastMessage.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan));

            Assert.Equal(75, await run.WaitAsync(s_limit, token));
        }
        finally
        {
            // The caller may dispose its writer now, although a write is still in progress.
            await _error.DisposeAsync();
            _error.Release.Set();
        }

        await _error.Ended.Task.WaitAsync(s_limit, token);
        // Long enough for a message that would still be written.
        await Task.Delay(TimeSpan.FromMilliseconds(100), token);
        Assert.StartsWith(blocked, _error.Lines[^1], StringComparison.Ordinal);
        Assert.False(_error.WasUsedAfterDisposal);
    }

    [Fact]
    public async Task A_writer_that_is_only_slow_gets_every_message_in_order()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new StopClock();
        var hang = new RootCommand();
        hang.SetAction((_, _) => Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None));
        _error.Blocks = "Canceling.";
        try
        {
            using var cancellation = new CancellationTokenSource();
            var run = Tool(hang, clock: clock).RunAsync([], TextWriter.Null, _error, cancellation.Token);
            await cancellation.CancelAsync();
            await clock.ReachNoticeAsync();
            await _error.Blocked.Task.WaitAsync(s_limit, token);
            clock.ReachLimit();
            await clock.LastMessage.Task.WaitAsync(s_limit, token);
            _error.Release.Set();

            Assert.Equal(75, await run.WaitAsync(s_limit, token));
        }
        finally
        {
            _error.Release.Set();
        }

        Assert.Equal(["Canceling. Waiting up to 15 seconds for the command to stop.", "Canceled before the command had ended."], _error.Lines);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_message_that_is_not_ready_when_the_run_ends_is_never_written(bool isNotice)
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new StopClock();
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hang = new RootCommand();
        hang.SetAction((_, _) => end.Task);
        _error.BlocksEncoding = true;
        try
        {
            using var cancellation = new CancellationTokenSource();
            var run = Tool(hang, clock: clock).RunAsync([], TextWriter.Null, _error, cancellation.Token);
            await cancellation.CancelAsync();
            if (isNotice)
            {
                await clock.ReachNoticeAsync();
                await _error.Blocked.Task.WaitAsync(s_limit, token);
                clock.ReachLimit();
            }
            else
            {
                await clock.Notice.Task.WaitAsync(s_limit, token);
                end.SetCanceled(token);
                await _error.Blocked.Task.WaitAsync(s_limit, token);
            }

            var lastMessage = await clock.LastMessage.Task.WaitAsync(s_limit, token);
            Assert.True(lastMessage.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan));
            Assert.Equal(75, await run.WaitAsync(s_limit, token));
        }
        finally
        {
            await _error.DisposeAsync();
            _error.Release.Set();
        }

        await _error.Ended.Task.WaitAsync(s_limit, token);
        // Long enough for a message that would still be written.
        await Task.Delay(TimeSpan.FromMilliseconds(100), token);
        Assert.Empty(_error.Lines);
        Assert.False(_error.WasUsedAfterDisposal);
    }

    [Fact]
    public async Task A_notice_that_is_out_of_date_once_it_is_ready_is_left_out()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new StopClock();
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hang = new RootCommand();
        hang.SetAction((_, _) => end.Task);
        _error.BlocksEncoding = true;
        using var cancellation = new CancellationTokenSource();
        var run = Tool(hang, clock: clock).RunAsync([], TextWriter.Null, _error, cancellation.Token);
        await cancellation.CancelAsync();
        await clock.ReachNoticeAsync();
        await _error.Blocked.Task.WaitAsync(s_limit, token);
        end.SetCanceled(token);
        await clock.LastMessage.Task.WaitAsync(s_limit, token);
        _error.Release.Set();

        Assert.Equal(75, await run.WaitAsync(s_limit, token));
        Assert.Equal(["Canceled."], _error.Lines);
    }

    [Fact]
    public async Task A_message_of_the_display_is_not_written_if_the_run_ends_while_the_rows_are_cleared_for_it()
    {
        var token = TestContext.Current.CancellationToken;
        var command = new RootCommand();
        command.SetAction(async (parsed, canceled) =>
        {
            var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reads = 0;
            var display = ProgressDisplay.Start(parsed, () =>
            {
                if (++reads == 2)
                {
                    // The rows are on the terminal. Draw nothing more, so that only the message below has to clear them.
                    drawn.SetResult();
                    _error.Release.Wait(s_limit, CancellationToken.None);
                }

                return [new("Files", 2)];
            }, ProgressTerminalTests.Terminal(), writeToLog: false);
            await drawn.Task.WaitAsync(s_limit, CancellationToken.None);
            _error.Blocks = ProgressLinesTests.Erase;
            _ = Task.Run(() => display.WriteLine("Status"), CancellationToken.None);
            await Task.Delay(Timeout.InfiniteTimeSpan, canceled);
        });
        _error.Blocks = "Nothing starts like this.";
        try
        {
            using var cancellation = new CancellationTokenSource();
            var run = Tool(command).RunAsync([], TextWriter.Null, _error, cancellation.Token);
            await _error.Blocked.Task.WaitAsync(s_limit, token);
            await cancellation.CancelAsync();
            Assert.Equal(75, await run.WaitAsync(s_limit, token));
        }
        finally
        {
            await _error.DisposeAsync();
            _error.Release.Set();
        }

        await _error.Ended.Task.WaitAsync(s_limit, token);
        // Long enough for the message, if it were still written.
        await Task.Delay(TimeSpan.FromMilliseconds(100), token);
        Assert.Equal(2, _error.Lines.Count);
        Assert.StartsWith("Files  2  ", _error.Lines[0], StringComparison.Ordinal);
        Assert.Equal(ProgressLinesTests.Erase, _error.Lines[1]);
        Assert.False(_error.WasUsedAfterDisposal);
    }

    [Fact]
    public async Task The_last_message_never_follows_a_blocked_write_of_the_command_to_the_same_writer()
    {
        var token = TestContext.Current.CancellationToken;
        var write = new RootCommand();
        write.SetAction((parsed, _) => parsed.InvocationConfiguration.Output.WriteLineAsync("result", CancellationToken.None));
        _error.Blocks = "result";
        try
        {
            using var cancellation = new CancellationTokenSource();
            var run = Tool(write, s_short).RunAsync([], _error, _error, cancellation.Token);
            await _error.Blocked.Task.WaitAsync(s_limit, token);
            await cancellation.CancelAsync();

            Assert.Equal(75, await run.WaitAsync(s_limit, token));
        }
        finally
        {
            _error.Release.Set();
        }

        await _error.Ended.Task.WaitAsync(s_limit, token);
        // Long enough for a message that would still be written.
        await Task.Delay(TimeSpan.FromMilliseconds(100), token);
        Assert.Equal(["result"], _error.Lines);
    }

    // Each command gets the code that it would have with a writer that does not block.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false, "hang", 75)]
    [InlineData(true, "hang", 75)]
    [InlineData(true, "dispose", 75)]
    [InlineData(false, "write", 75)]
    [InlineData(true, "write", 75)]
    [InlineData(false, "canceled", 75)]
    [InlineData(true, "failed", 70)]
    [InlineData(true, "finished", 3)]
    public async Task A_blocked_update_cannot_hold_up_a_cancellation_or_be_followed_by_another_write(bool isTerminal, string outcome, int code)
    {
        var token = TestContext.Current.CancellationToken;
        using var cancellation = new CancellationTokenSource();
        _error.Blocks = "Files";
        var command = new RootCommand();
        command.SetAction(async (parsed, canceled) =>
        {
            var display = ProgressDisplay.Start(
                parsed, () => [new("Files", 2), new("Rows", 5)], isTerminal ? ProgressTerminalTests.Terminal() : null, writeToLog: true);
            await Task.Delay(Timeout.InfiniteTimeSpan, canceled).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            switch (outcome)
            {
                case "hang":
                    await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None);
                    break;
                case "dispose":
                    await display.DisposeAsync();
                    break;
                case "write":
                    await parsed.InvocationConfiguration.Error.WriteLineAsync("The command's own.", CancellationToken.None);
                    break;
                case "canceled":
                    canceled.ThrowIfCancellationRequested();
                    break;
                case "failed":
                    throw new FormatException("No rows.");
            }

            return 3;
        });

        try
        {
            var run = Tool(command, outcome is "hang" or "dispose" or "write" ? s_short : null).RunAsync([], TextWriter.Null, _error, cancellation.Token);
            await _error.Blocked.Task.WaitAsync(s_limit, token);
            await cancellation.CancelAsync();

            Assert.Equal(code, await run.WaitAsync(s_limit, token));
        }
        finally
        {
            // A command that was left behind can still write, so its writer must stay.
            if (outcome != "write")
            {
                await _error.DisposeAsync();
            }

            _error.Release.Set();
        }

        await _error.Ended.Task.WaitAsync(s_limit, token);
        // Long enough for another update, or for a message that would still be written.
        await Task.Delay(TimeSpan.FromMilliseconds(300), token);
        var line = Assert.Single(_error.Lines, line => line != "The command's own.");
        Assert.StartsWith("Files  2  ", line, StringComparison.Ordinal);
        Assert.False(_error.WasUsedAfterDisposal);
    }

    public void Dispose()
    {
        _error.Release.Set();
        _error.Dispose();
    }

    private static CommandLineRunner Tool(RootCommand root, TimeSpan? timeout = null, TimeProvider? clock = null) => new(root)
    {
        ParseErrorExitCode = 64,
        FailureExitCode = 70,
        CancellationExitCode = 75,
        CancellationTimeout = timeout ?? s_limit,
        Clock = clock ?? new ShortClock(),
        IsExpected = exception => exception is FormatException,
    };

    /// <summary>Gives the last message far less time. A writer that stays blocked would only use all of it.</summary>
    private sealed class ShortClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime == StopClock.LastMessageLimit ? s_short : dueTime, period);
    }
}
