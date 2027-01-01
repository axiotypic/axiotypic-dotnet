// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Runs that pass each line on and keep none.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessLinesTests
{
    // Far longer than the 30 seconds that a test waits, so that a run that waits for it fails.
    private static readonly TimeSpan s_never = TimeSpan.FromMinutes(10);

    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task Each_line_says_which_stream_it_is_from_and_keeps_its_order()
    {
        var lines = new List<ProcessOutputLine>();

        var result = await RunAsync(TestProgram.Command("out:one", "error:two", "out:", "error:three", "out:four", "exit:5"), lines.Add);

        Assert.Equal(["one", "", "four"], lines.Where(line => !line.StandardError).Select(line => line.Content));
        Assert.Equal(["two", "three"], lines.Where(line => line.StandardError).Select(line => line.Content));
        Assert.Equal(5, result.ExitCode);
        Assert.False(result.IsOutputIncomplete);
        result.EnsureCompleteOutput();
        // It has nowhere to keep output, and so none to report.
        Assert.IsType<ProcessResult>(result);
        Assert.Equal($"{TestProgram.FullPath} failed with exit code 5.", Assert.Throws<ProcessFailedException>(result.EnsureSuccess).Message);
    }

    // 20 MB in all. The garbage collector can take back every line but the last ones.
    [Fact]
    public async Task No_line_is_kept_from_a_large_output()
    {
        const int Count = 100_000;
        const int Step = 1_000;
        int[] next = [0, 0];
        var isInOrder = true;
        var seen = new List<WeakReference>();
        var kept = -1;

        var result = await RunAsync(TestProgram.Command($"lines:{Count}"), line =>
        {
            ref var expected = ref next[line.StandardError ? 1 : 0];
            isInOrder &= int.Parse(line.Content.AsSpan(0, line.Content.IndexOf(' ', StringComparison.Ordinal)), CultureInfo.InvariantCulture) == expected;
            expected++;
            if (next[0] + next[1] == 2 * Count)
            {
                // The run is still going on, so this counts what the run itself holds.
                GC.Collect();
                kept = seen.Count(reference => reference.IsAlive);
            }
            else if (expected % Step is 1)
            {
                seen.Add(new WeakReference(line.Content));
            }
        });

        Assert.Equal(3, result.ExitCode);
        Assert.True(isInOrder);
        Assert.Equal([Count, Count], next);
        Assert.Equal(2 * Count / Step, seen.Count);
        // A line can still be in a register or on the stack.
        Assert.InRange(kept, 0, 2);
    }

    [Fact]
    public async Task No_two_calls_overlap_when_the_caller_awaits()
    {
        string[] steps = [.. Enumerable.Range(0, 20).SelectMany(number => (string[])[$"out:{number}", $"error:{number}"])];
        var (calls, overlaps, inside) = (0, 0, 0);

        await s_runner.RunForEachLineAsync(
            TestProgram.Command(steps),
            async (_, token) =>
            {
                overlaps += Interlocked.Increment(ref inside) - 1;
                await Task.Delay(2, token);
                calls++;
                Interlocked.Decrement(ref inside);
            },
            TestContext.Current.CancellationToken).InTime();

        Assert.Equal(40, calls);
        Assert.Equal(0, overlaps);
    }

    [Fact]
    public async Task A_slow_caller_makes_the_program_wait()
    {
        using var directory = new TestDirectory();
        bool HasGoneOn() => Directory.GetFiles(directory.FullName).Length > 0;
        var (calls, hadGoneOn) = (0, true);

        // No system holds 4 MB for a program that nobody reads.
        await InTimeOrExplainedAsync(() => $"{calls} calls. The program had written all of it: {HasGoneOn()}.", s_runner.RunForEachLineAsync(
            TestProgram.Command("out:first", "no-line-end:4000000", $"id-in:{directory.FullName}"),
            async (_, token) =>
            {
                if (calls++ is 0)
                {
                    // The wait is for something that must not happen. On a slow machine this can only pass too easily.
                    await Task.Delay(500, token);
                    hadGoneOn = HasGoneOn();
                }
            },
            TestContext.Current.CancellationToken));

        Assert.False(hadGoneOn);
        Assert.Equal(2, calls);
        Assert.True(HasGoneOn());
    }

    // The program writes just as much as the run reads at a time, in fewer characters than bytes.
    [Fact]
    public async Task A_line_is_passed_on_while_the_program_goes_on()
    {
        using var cancellation = new CancellationTokenSource();
        var line = new string('é', 2_047) + "x";
        var lines = new List<string>();
        var command = new ProcessCommand(TestProgram.FullPath, [$"bytes:{Convert.ToHexString(Encoding.UTF8.GetBytes(line + "\n"))}", "wait"]);

        await StoppedAsync(isTimeout: false, () => s_runner.RunForEachLineAsync(
            command,
            async (passed, _) =>
            {
                lines.Add(passed.Content);
                await cancellation.CancelAsync();
            },
            cancellation.Token));

        Assert.Equal([line], lines);
    }

    [Fact]
    public async Task A_secret_is_removed_before_a_line_is_passed_on()
    {
        var passed = new List<string>();
        var command = new ProcessCommand(TestProgram.FullPath, ["out:token=s3cret", "error:bad token s3cret"])
        {
            Redact = text => text.Replace("s3cret", "***", StringComparison.Ordinal),
        };

        await RunAsync(command, line => passed.Add(line.Content));

        Assert.Equal(["bad token ***", "token=***"], passed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_encoding_applies_and_a_byte_order_mark_can_change_it()
    {
        var lines = new List<string>();

        await RunAsync(new ProcessCommand(TestProgram.FullPath, ["bytes:E90A"]) { Encoding = Encoding.Latin1 }, line => lines.Add(line.Content));
        await RunAsync(new ProcessCommand(TestProgram.FullPath, ["bytes:EFBBBFC3A90A"]) { Encoding = Encoding.Latin1 }, line => lines.Add(line.Content));

        Assert.Equal(["é", "é"], lines);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_exception_after_an_await_stops_the_program_and_what_it_started(bool isRedacting)
    {
        var expected = new InvalidDataException("From the caller.");
        var ids = new List<int>();
        var calls = 0;
        void Read(string text)
        {
            calls++;
            if (text is "bad")
            {
                throw expected;
            }

            ids.Add(TestProgram.Id(text));
        }

        var command = new ProcessCommand(TestProgram.FullPath, ["id", "start-and-wait", "id", "out:bad", "wait"])
        {
            Redact = isRedacting ? text => { Read(text); return text; } : null,
        };
        var actual = await Assert.ThrowsAsync<InvalidDataException>(() => s_runner.RunForEachLineAsync(
            command,
            async (line, _) =>
            {
                await Task.Yield();
                if (!isRedacting)
                {
                    Read(line.Content);
                }
            },
            TestContext.Current.CancellationToken).InTime());

        Assert.Same(expected, actual);
        Assert.Equal(3, calls);
        Assert.Equal(2, ids.Count);
        await TestProgram.AssertEndedAsync(ids);
    }

    [Fact]
    public async Task Nothing_is_passed_on_after_the_caller_throws()
    {
        var calls = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => s_runner.RunForEachLineAsync(
            TestProgram.Command("out:one", "error:two", "wait"),
            async (_, _) =>
            {
                calls++;
                // Long enough for a line from the other stream to wait for its turn.
                await Task.Delay(200, CancellationToken.None);
                throw new InvalidDataException("From the caller.");
            },
            TestContext.Current.CancellationToken).InTime());

        Assert.Equal(1, calls);
    }

    // For example, a request of the caller's own took too long. Nobody canceled the run.
    [Fact]
    public async Task A_cancellation_of_the_callers_own_is_passed_on()
    {
        var expected = new OperationCanceledException("From the caller.");

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync(TestProgram.Command("out:bad", "wait"), _ => throw expected));

        Assert.Same(expected, actual);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_the_program_writes_while_it_cleans_up_is_passed_on(bool isTimeout)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no way to ask a program to end.");
        using var cancellation = new CancellationTokenSource();
        var lines = new List<string>();
        var command = new ProcessCommand(TestProgram.FullPath, ["clean-up:100"])
        {
            GracePeriod = s_never,
            Timeout = isTimeout ? TimeSpan.FromSeconds(3) : Timeout.InfiniteTimeSpan,
        };

        var result = await StoppedAsync(isTimeout, () => s_runner.RunForEachLineAsync(
            command,
            async (line, token) =>
            {
                // The token is not canceled yet, or this would throw.
                await Task.Delay(1, token);
                lines.Add(line.Content);
                if (!isTimeout)
                {
                    await cancellation.CancelAsync();
                }
            },
            cancellation.Token));

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], lines);
        Assert.Equal(0, result.ExitCode);
        Assert.False(result.IsOutputIncomplete);
        Assert.False(result.IsStopIncomplete);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_caller_that_waits_is_told_to_give_up_after_the_grace_period(bool isTimeout)
    {
        using var cancellation = new CancellationTokenSource();
        var id = "";
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "out:second", "wait"])
        {
            GracePeriod = TimeSpan.FromMilliseconds(200),
            StopTimeout = s_never,
            Timeout = isTimeout ? TimeSpan.FromSeconds(3) : Timeout.InfiniteTimeSpan,
        };

        var result = await StoppedAsync(isTimeout, () => s_runner.RunForEachLineAsync(
            command,
            async (line, token) =>
            {
                id += line.Content;
                if (!isTimeout)
                {
                    await cancellation.CancelAsync();
                }

                await Task.Delay(Timeout.Infinite, token);
            },
            cancellation.Token));

        Assert.True(result.IsOutputIncomplete);
        Assert.False(result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Id(id));
    }

    // The function need not look at its token for this.
    [Fact]
    public async Task The_caller_gets_no_line_after_the_grace_period()
    {
        using var cancellation = new CancellationTokenSource();
        using var directory = new TestDirectory();
        // The second line has to be there before the program is killed, or the caller misses nothing.
        bool HasWrittenBoth() => Directory.GetFiles(directory.FullName).Length > 0;
        var calls = 0;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "out:second", $"id-in:{directory.FullName}", "wait"]) { GracePeriod = TimeSpan.Zero, StopTimeout = s_never };

        var result = await StoppedAsync(isTimeout: false, () => s_runner.RunForEachLineAsync(
            command,
            async (_, token) =>
            {
                calls++;
                Assert.True(SpinWait.SpinUntil(HasWrittenBoth, TimeSpan.FromSeconds(20)));
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            },
            cancellation.Token));

        Assert.Equal(1, calls);
        Assert.True(result.IsOutputIncomplete);
    }

    [Fact]
    public async Task A_caller_that_uses_the_token_of_the_run_cancels_it_at_once()
    {
        using var cancellation = new CancellationTokenSource();
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"]) { StopTimeout = s_never };

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunForEachLineAsync(
            command,
            async (_, _) =>
            {
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, cancellation.Token);
            },
            cancellation.Token).InTime());

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.True(exception.Result.IsOutputIncomplete);
    }

    // For example, a request of the caller's own took too long while the program cleaned up.
    [Fact]
    public async Task A_cancellation_of_the_callers_own_is_passed_on_during_the_grace_period()
    {
        using var cancellation = new CancellationTokenSource();
        using var own = new CancellationTokenSource();
        await own.CancelAsync();
        var expected = new OperationCanceledException("From the caller.", own.Token);
        var wasTold = true;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"]) { GracePeriod = TimeSpan.FromMinutes(1) };

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => s_runner.RunForEachLineAsync(
            command,
            async (_, token) =>
            {
                await cancellation.CancelAsync();
                wasTold = token.IsCancellationRequested;
                throw expected;
            },
            cancellation.Token).InTime());

        Assert.False(wasTold);
        Assert.Same(expected, actual);
    }

    // A caller often combines the token with a time limit of its own, and the exception then has the combined token.
    [Fact]
    public async Task A_caller_can_give_up_with_a_token_that_it_made_from_the_one_it_got()
    {
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"])
        {
            GracePeriod = TimeSpan.FromMilliseconds(100),
            StopTimeout = s_never,
            Timeout = TimeSpan.FromSeconds(2),
        };

        await Assert.ThrowsAsync<ProcessTimeoutException>(() => s_runner.RunForEachLineAsync(
            command,
            async (_, token) =>
            {
                using var both = CancellationTokenSource.CreateLinkedTokenSource(token);
                await Task.Delay(Timeout.Infinite, both.Token);
            },
            TestContext.Current.CancellationToken).InTime());
    }

    // The documentation says so. The run cannot tell which of the two tokens was canceled.
    [Fact]
    public async Task A_token_that_includes_the_one_of_the_run_gives_the_exception_of_the_caller()
    {
        using var cancellation = new CancellationTokenSource();
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"]) { GracePeriod = TimeSpan.FromMinutes(1) };

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s_runner.RunForEachLineAsync(
            command,
            async (_, token) =>
            {
                using var both = CancellationTokenSource.CreateLinkedTokenSource(token, cancellation.Token);
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, both.Token);
            },
            cancellation.Token).InTime());

        Assert.IsNotType<ProcessCanceledException>(exception);
    }

    // The caller may have closed what it writes the lines to.
    [Fact]
    public async Task Nothing_is_passed_on_if_the_run_ends_while_a_secret_is_removed()
    {
        using var cancellation = new CancellationTokenSource();
        using var release = new ManualResetEventSlim();
        var calls = 0;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"])
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = TimeSpan.FromMilliseconds(250),
            Redact = text =>
            {
                cancellation.Cancel();
                release.Wait(TimeSpan.FromMinutes(1));
                return text;
            },
        };
        var capture = new LineStream(
            command,
            (_, _) =>
            {
                calls++;
                return ValueTask.CompletedTask;
            },
            cancellation.Token);

        await Assert.ThrowsAsync<ProcessCanceledException>(() => ProcessRunner.RunAsync(command, capture, cancellation.Token).InTime());
        release.Set();

        // The turn is free once the line has been dealt with.
        await capture.WaitForTurnAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal(0, calls);
    }

    // The function can have a token that it made from the one it got. Redact gets none, so its cancellation is its own.
    [Fact]
    public async Task A_cancellation_while_a_secret_is_removed_is_passed_on_after_the_run_was_canceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var own = new CancellationTokenSource();
        await own.CancelAsync();
        var expected = new OperationCanceledException("From the caller.", own.Token);
        var calls = 0;
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "wait"])
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = s_never,
            Redact = text =>
            {
                cancellation.Cancel();
                // The run tells the function to give up before it stops the program.
                TestProgram.AssertEndedAsync([TestProgram.Id(text)]).Wait(TimeSpan.FromSeconds(20));
                throw expected;
            },
        };

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => s_runner.RunForEachLineAsync(
            command,
            (_, _) =>
            {
                calls++;
                return ValueTask.CompletedTask;
            },
            cancellation.Token).InTime());

        Assert.Same(expected, actual);
        Assert.Equal(0, calls);
    }

    // RunAsync returns here, with IsOutputIncomplete set.
    [Fact]
    public async Task A_success_is_not_returned_if_the_caller_missed_a_line()
    {
        using var cancellation = new CancellationTokenSource();
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "out:second"]) { GracePeriod = TimeSpan.Zero, StopTimeout = s_never };

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunForEachLineAsync(
            command,
            async (line, token) =>
            {
                TestProgram.WaitUntilEnded(line.Content);
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, token);
            },
            cancellation.Token).InTime());

        Assert.Equal(0, exception.Result.ExitCode);
        Assert.True(exception.Result.IsOutputIncomplete);
        Assert.Throws<ProcessOutputIncompleteException>(exception.Result.EnsureCompleteOutput);
        Assert.False(exception.Result.IsStopIncomplete);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_caller_that_never_returns_does_not_hold_up_a_cancellation(bool blocksThread)
    {
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource();
        var id = "";
        void Read(ProcessOutputLine line)
        {
            id += line.Content;
            cancellation.Cancel();
            if (blocksThread)
            {
                release.Task.Wait(TimeSpan.FromMinutes(1));
            }
        }

        var command = new ProcessCommand(TestProgram.FullPath, ["id", "out:second", "wait"]) { GracePeriod = TimeSpan.Zero, StopTimeout = TimeSpan.FromSeconds(1) };

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunForEachLineAsync(
            command,
            (line, _) =>
            {
                Read(line);
                return new ValueTask(release.Task);
            },
            cancellation.Token).InTime());
        release.SetResult();

        Assert.True(exception.Result.IsOutputIncomplete);
        Assert.False(exception.Result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Id(id));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        // A second call would have made this more than one number.
        Assert.StartsWith("id ", id, StringComparison.Ordinal);
        Assert.DoesNotContain("second", id, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stream_that_cannot_be_read_tells_the_caller_to_give_up()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        using var directory = new TestDirectory();
        // The two streams are read at the same time, so without this the function might never be called.
        var isBusy = Path.Combine(directory.FullName, "busy");
        var wasTold = false;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", $"wait-for:{isBusy}", "error-bytes:80", "wait"]) { Encoding = strict, GracePeriod = s_never, StopTimeout = s_never };

        await Assert.ThrowsAsync<DecoderFallbackException>(() => s_runner.RunForEachLineAsync(
            command,
            async (_, token) =>
            {
                await File.Create(isBusy).DisposeAsync();
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                wasTold = true;
            },
            TestContext.Current.CancellationToken).InTime());

        Assert.True(wasTold);
    }

    // What a caller registers with the token is not the run's to wait for. A host can also treat an exception that nothing
    // has looked at as a failure of its own.
    [Fact]
    public async Task A_callback_of_the_token_that_throws_does_not_change_the_result_or_reach_the_host()
    {
        var expected = new InvalidOperationException("From the callback.");
        var hasReachedHost = false;
        void Look(object? sender, UnobservedTaskExceptionEventArgs arguments) => hasReachedHost |= arguments.Exception.Flatten().InnerExceptions.Contains(expected);
        TaskScheduler.UnobservedTaskException += Look;
        try
        {
            await CancelAsync(expected);
            // .NET reports the exception when it takes back the task. Something can still hold the task at first.
            for (var attempt = 0; attempt < 5 && !hasReachedHost; attempt++)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Look;
        }

        Assert.False(hasReachedHost);

        static async Task CancelAsync(Exception exception)
        {
            using var cancellation = new CancellationTokenSource();
            var called = new TaskCompletionSource();
            var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"]) { GracePeriod = TimeSpan.Zero, StopTimeout = s_never };

            await StoppedAsync(isTimeout: false, () => s_runner.RunForEachLineAsync(
                command,
                async (_, token) =>
                {
                    token.Register(() =>
                    {
                        called.SetResult();
                        throw exception;
                    });
                    await cancellation.CancelAsync();
                    await Task.Delay(Timeout.Infinite, token);
                },
                cancellation.Token));

            await called.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        }
    }

    // The function can start work with the token and leave it to the caller to wait for, so that lines overlap.
    [Fact]
    public async Task The_token_is_not_canceled_when_the_run_succeeds()
    {
        List<CancellationToken> tokens = [];

        await s_runner.RunForEachLineAsync(
            TestProgram.Command("out:first", "error:second"),
            (_, token) =>
            {
                tokens.Add(token);
                return ValueTask.CompletedTask;
            },
            TestContext.Current.CancellationToken).InTime();

        Assert.Equal(2, tokens.Count);
        Assert.DoesNotContain(tokens, token => token.IsCancellationRequested);
    }

    // The caller may close what the function uses as soon as the run is over. The program ends at once here, so the time for
    // the function to end is over before the grace period is, or at the same time.
    [Theory]
    [InlineData(2)]
    [InlineData(600)]
    public async Task A_run_waits_for_a_caller_that_was_told_late_to_give_up(int gracePeriodInSeconds)
    {
        using var cancellation = new CancellationTokenSource();
        var hasEnded = false;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"])
        {
            GracePeriod = TimeSpan.FromSeconds(gracePeriodInSeconds),
            StopTimeout = TimeSpan.FromSeconds(2),
        };

        var result = await StoppedAsync(isTimeout: false, () => s_runner.RunForEachLineAsync(
            command,
            async (_, token) =>
            {
                await cancellation.CancelAsync();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                finally
                {
                    await Task.Delay(300, CancellationToken.None);
                    hasEnded = true;
                }
            },
            cancellation.Token));

        Assert.True(hasEnded);
        Assert.True(result.IsOutputIncomplete);
    }

    [Fact]
    public async Task A_line_of_the_longest_length_is_passed_on()
    {
        var lengths = new List<int>();

        await InTimeOrExplainedAsync(() => $"{lengths.Count} calls.", s_runner.RunForEachLineAsync(
            TestProgram.Command($"no-line-end:{LineStream.MaxLineLength}", "out:", "out:short"),
            (line, _) =>
            {
                lengths.Add(line.Content.Length);
                return ValueTask.CompletedTask;
            },
            TestContext.Current.CancellationToken));

        Assert.Equal([LineStream.MaxLineLength, 5], lengths);
    }

    [Theory]
    // The output ends before the line does.
    [InlineData(1, "exit:0")]
    // The line ends, and another follows.
    [InlineData(1, "out:", "out:short")]
    // The line has no end, and the program goes on.
    [InlineData(1, "wait")]
    public async Task A_longer_line_stops_the_program_and_is_not_passed_on(int excess, params string[] rest)
    {
        var lengths = new List<int>();

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(
            TestProgram.Command(["out:first", $"no-line-end:{LineStream.MaxLineLength + excess}", .. rest]), line => lengths.Add(line.Content.Length)));

        Assert.Equal([5], lengths);
        Assert.Equal($"'{TestProgram.FullPath}' wrote a line of more than 16777216 characters to its standard output.", exception.Message);
    }

    [Theory]
    [InlineData(3_000, true)]
    [InlineData(3_001, false)]
    public async Task The_limit_counts_characters_and_not_bytes(int length, bool isPassedOn)
    {
        var lengths = new List<int>();
        // Each character takes three bytes.
        var command = TestProgram.Command($"bytes:{Convert.ToHexString(Encoding.UTF8.GetBytes(new string('漢', length)))}");
        var capture = new LineStream(
            command,
            (line, _) =>
            {
                lengths.Add(line.Content.Length);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None,
            maxLineLength: 3_000);

        var failure = await Record.ExceptionAsync(() => ProcessRunner.RunAsync(command, capture, TestContext.Current.CancellationToken).InTime());

        Assert.Equal(isPassedOn ? [length] : [], lengths);
        Assert.Equal(isPassedOn ? null : typeof(InvalidDataException), failure?.GetType());
    }

    // This encoding switches between two sets of characters, which takes three bytes each time.
    [Fact]
    public async Task The_limit_counts_characters_in_an_encoding_that_needs_many_bytes()
    {
        var text = string.Concat(Enumerable.Repeat("あA", 20_000));
        var lines = new List<string>();
        var command = new ProcessCommand(TestProgram.FullPath, ["input"])
        {
            Encoding = CodePagesEncodingProvider.Instance.GetEncoding(50220)!,
            Input = text + "\n",
        };
        var capture = new LineStream(
            command,
            (line, _) =>
            {
                lines.Add(line.Content);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None,
            maxLineLength: text.Length);

        await ProcessRunner.RunAsync(command, capture, TestContext.Current.CancellationToken).InTime();

        Assert.True(command.Encoding.GetByteCount(text) > 4 * text.Length);
        Assert.Equal([text], lines);
    }

    [Fact]
    public async Task The_limit_is_for_each_line_and_not_for_all_of_them()
    {
        const int Count = 1_000;
        var calls = 0;
        var capture = new LineStream(
            TestProgram.Command($"lines:{Count}"),
            (_, _) =>
            {
                calls++;
                return ValueTask.CompletedTask;
            },
            CancellationToken.None,
            maxLineLength: 100);

        await ProcessRunner.RunAsync(TestProgram.Command($"lines:{Count}"), capture, TestContext.Current.CancellationToken).InTime();

        Assert.Equal(2 * Count, calls);
    }

    [Fact]
    public async Task A_command_or_a_function_that_cannot_be_used_is_refused_before_the_program_starts()
    {
        // An attempt to start it would throw another exception.
        var listening = new ProcessCommand("axiotypic-no-such-program") { OnLine = _ => { } };
        static ValueTask Ignore(ProcessOutputLine line, CancellationToken token) => ValueTask.CompletedTask;
        var token = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunForEachLineAsync(listening, Ignore, token));
        await Assert.ThrowsAsync<ArgumentNullException>("command", () => s_runner.RunForEachLineAsync(null!, Ignore, token));
        await Assert.ThrowsAsync<ArgumentNullException>("onLine", () => s_runner.RunForEachLineAsync(new ProcessCommand("git"), null!, token));
    }

    // Code that was written for an earlier version goes on to compile and run.
    [Fact]
    public async Task A_runner_without_the_method_says_so()
    {
        IProcessRunner runner = new OlderRunner();

        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => runner.RunForEachLineAsync(
            new ProcessCommand("git"), (_, _) => ValueTask.CompletedTask, TestContext.Current.CancellationToken));

        Assert.Equal("OlderRunner does not implement RunForEachLineAsync.", exception.Message);
    }

    private static Task<ProcessResult> RunAsync(ProcessCommand command, Action<ProcessOutputLine> onLine) => s_runner.RunForEachLineAsync(
        command,
        (line, _) =>
        {
            onLine(line);
            return ValueTask.CompletedTask;
        },
        TestContext.Current.CancellationToken).InTime();

    /// <summary>
    /// Fails if a run does not end in time, as <see cref="TestProgram.InTime"/> does. It then waits for longer, to say whether
    /// the run was stuck or only slow. These runs take thousands of reads, and a busy computer can hold up each of them.
    /// </summary>
    private static async Task InTimeOrExplainedAsync(Func<string> describe, Task<ProcessResult> run)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            await run.InTime();
        }
        catch (TimeoutException)
        {
            var before = describe();
            await ((Task)run).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            Assert.Fail(
                $"The run took too long. At the limit: {before} After {watch.Elapsed.TotalSeconds:F0} seconds: {describe()} The run had ended: {run.IsCompleted}. "
                + $"The thread pool has {ThreadPool.ThreadCount} threads and {ThreadPool.PendingWorkItemCount} waiting items.");
        }
    }

    private static async Task<ProcessResult> StoppedAsync(bool isTimeout, Func<Task<ProcessResult>> run) =>
        isTimeout
            ? (await Assert.ThrowsAsync<ProcessTimeoutException>(() => run().InTime())).Result
            : (await Assert.ThrowsAsync<ProcessCanceledException>(() => run().InTime())).Result;

    private sealed class OlderRunner : IProcessRunner
    {
        public string? Find(string program) => null;

        public Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ProcessResult> RunInTerminalAsync(ProcessCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
