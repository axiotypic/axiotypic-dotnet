// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Runs that keep each line and wait for <see cref="ProcessCommand.OnLineAsync"/> to deal with it.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessAwaitedLinesTests
{
    // Far longer than the 30 seconds that a test waits, so that a run that waits for it fails.
    private static readonly TimeSpan s_never = TimeSpan.FromMinutes(10);

    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task No_two_calls_overlap_and_the_result_has_every_line_in_the_same_order()
    {
        string[] steps = [.. Enumerable.Range(0, 20).SelectMany(number => (string[])[$"out:{number}", $"error:{number}"]), "exit:5"];
        var passed = new List<(string, bool)>();
        var (overlaps, inside) = (0, 0);

        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, steps)
        {
            OnLineAsync = async (line, token) =>
            {
                overlaps += Interlocked.Increment(ref inside) - 1;
                await Task.Delay(2, token);
                passed.Add((line.Content, line.StandardError));
                Interlocked.Decrement(ref inside);
            },
        });

        var numbers = Enumerable.Range(0, 20).Select(number => $"{number}");
        Assert.Equal(0, overlaps);
        Assert.Equal(numbers, passed.Where(line => !line.Item2).Select(line => line.Item1));
        Assert.Equal(numbers, passed.Where(line => line.Item2).Select(line => line.Item1));
        Assert.Equal(passed, result.Lines.Select(line => (line.Content, line.StandardError)));
        Assert.Equal(5, result.ExitCode);
        Assert.True(result.IsOutputComplete);
    }

    [Fact]
    public async Task A_slow_caller_makes_the_program_wait()
    {
        using var directory = new TestDirectory();
        bool HasGoneOn() => Directory.GetFiles(directory.FullName).Length > 0;
        var (calls, hadGoneOn) = (0, true);

        // No system holds 4 MB for a program that nobody reads.
        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:first", "no-line-end:4000000", $"id-in:{directory.FullName}"])
        {
            OnLineAsync = async (_, token) =>
            {
                if (calls++ is 0)
                {
                    // The wait is for something that must not happen. On a slow machine this can only pass too easily.
                    await Task.Delay(500, token);
                    hadGoneOn = HasGoneOn();
                }
            },
        });

        Assert.False(hadGoneOn);
        Assert.Equal(2, calls);
        Assert.Equal([5, 4_000_000], result.Lines.Select(line => line.Content.Length));
        Assert.True(HasGoneOn());
    }

    [Fact]
    public async Task A_secret_is_removed_before_a_line_is_kept_or_passed_on()
    {
        var passed = new List<string>();

        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:token=s3cret", "error:bad token s3cret"])
        {
            Redact = text => text.Replace("s3cret", "***", StringComparison.Ordinal),
            OnLineAsync = async (line, _) =>
            {
                await Task.Yield();
                passed.Add(line.Content);
            },
        });

        Assert.Equal(["bad token ***", "token=***"], passed.Order(StringComparer.Ordinal));
        Assert.Equal("token=***", result.StandardOutput);
        Assert.Equal("bad token ***", result.StandardError);
    }

    // Each run waits until the function is busy for the other one too, so the runs must not take turns.
    [Fact]
    public async Task Runs_of_one_command_can_call_the_function_at_the_same_time()
    {
        var bothAreBusy = new TaskCompletionSource();
        var calls = new ConcurrentQueue<string>();
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "error:second", "out:third"])
        {
            OnLineAsync = async (line, token) =>
            {
                calls.Enqueue(line.Content);
                if (calls.Count(call => call.StartsWith("id ", StringComparison.Ordinal)) is 2)
                {
                    bothAreBusy.TrySetResult();
                }

                if (line.Content.StartsWith("id ", StringComparison.Ordinal))
                {
                    await bothAreBusy.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
                }
            },
        };

        var results = await Task.WhenAll(RunAsync(command), RunAsync(command));

        Assert.NotEqual(TestProgram.Ids(results[0]), TestProgram.Ids(results[1]));
        Assert.All(results, result => Assert.Equal(["second"], result.Lines.Where(line => line.StandardError).Select(line => line.Content)));
        Assert.All(results, result => Assert.EndsWith("\nthird", result.StandardOutput, StringComparison.Ordinal));
        Assert.Equal(6, calls.Count);
    }

    [Theory]
    [InlineData(2, "start-and-wait", "id-in", "out:bad", "wait")]
    [InlineData(2, "start-and-wait", "id-in", "error:bad", "wait")]
    // The program has succeeded, but the caller has not.
    [InlineData(1, "out:bad", "exit:0")]
    public async Task An_exception_after_an_await_stops_the_program_and_what_it_started(int programs, params string[] steps)
    {
        using var directory = new TestDirectory();
        var expected = new InvalidDataException("From the caller.");

        var actual = await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(new ProcessCommand(
            TestProgram.FullPath, steps.Prepend("id-in").Select(step => step is "id-in" ? $"id-in:{directory.FullName}" : step))
        {
            OnLineAsync = async (_, token) =>
            {
                await Task.Delay(1, token);
                throw expected;
            },
        }));

        Assert.Same(expected, actual);
        int[] ids = [.. Directory.GetFiles(directory.FullName).Select(file => int.Parse(Path.GetFileName(file), CultureInfo.InvariantCulture))];
        Assert.Equal(programs, ids.Length);
        await TestProgram.AssertEndedAsync(ids);
    }

    [Fact]
    public async Task Nothing_is_passed_on_after_the_caller_throws()
    {
        var calls = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:one", "error:two", "wait"])
        {
            OnLineAsync = async (_, _) =>
            {
                calls++;
                // Long enough for a line from the other stream to wait for its turn.
                await Task.Delay(200, CancellationToken.None);
                throw new InvalidDataException("From the caller.");
            },
        }));

        Assert.Equal(1, calls);
    }

    // For example, a request of the caller's own took too long. Nobody canceled the run.
    [Fact]
    public async Task A_cancellation_of_the_callers_own_is_passed_on()
    {
        var expected = new OperationCanceledException("From the caller.");

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:bad", "wait"])
        {
            OnLineAsync = async (_, _) =>
            {
                await Task.Yield();
                throw expected;
            },
        }));

        Assert.Same(expected, actual);
    }

    [Fact]
    public async Task What_the_program_writes_while_it_cleans_up_is_passed_on()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no way to ask a program to end.");
        using var cancellation = new CancellationTokenSource();
        var passed = new List<string>();
        var command = new ProcessCommand(TestProgram.FullPath, ["clean-up:100"])
        {
            GracePeriod = s_never,
            OnLineAsync = async (line, token) =>
            {
                // The token is not canceled yet, or this would throw.
                await Task.Delay(1, token);
                passed.Add(line.Content);
                await cancellation.CancelAsync();
            },
        };

        var result = await CanceledAsync(command, cancellation.Token);

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], passed);
        Assert.True(result.IsOutputComplete);
        Assert.False(result.IsStopIncomplete);
    }

    // The function need not throw for this. Its token is canceled, and it returns.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Lines_that_the_caller_misses_after_the_grace_period_are_still_kept(bool throws)
    {
        using var cancellation = new CancellationTokenSource();
        using var directory = new TestDirectory();
        var calls = 0;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "out:s3cret", "error:third", $"id-in:{directory.FullName}", "wait"])
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = s_never,
            Redact = text => text.Replace("s3cret", "***", StringComparison.Ordinal),
            OnLineAsync = async (_, token) =>
            {
                calls++;
                // Every line has to be there before the program is killed.
                await WaitUntilAsync(() => Directory.GetFiles(directory.FullName).Length > 0);
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(throws ? ConfigureAwaitOptions.None : ConfigureAwaitOptions.SuppressThrowing);
            },
        };

        var result = Assert.IsType<ProcessTextResult>(await CanceledAsync(command, cancellation.Token));

        Assert.Equal(1, calls);
        Assert.Equal("first\n***", result.StandardOutput);
        Assert.Equal("third", result.StandardError);
        Assert.True(result.IsOutputIncomplete);
        Assert.False(result.IsStopIncomplete);
    }

    [Fact]
    public async Task A_caller_that_waits_is_told_to_give_up_after_a_timeout()
    {
        var exception = await ProcessTimeoutTests.RunUntilTimeoutAsync((ready, timeout) => RunAsync(new ProcessCommand(TestProgram.FullPath, ["id", ready, "wait"])
        {
            GracePeriod = TimeSpan.FromMilliseconds(200),
            StopTimeout = s_never,
            Timeout = timeout,
            OnLineAsync = async (_, token) =>
            {
                // A caller often combines the token with a time limit of its own.
                using var both = CancellationTokenSource.CreateLinkedTokenSource(token);
                await Task.Delay(Timeout.Infinite, both.Token);
            },
        }));

        Assert.True(exception.Result.IsOutputIncomplete);
        Assert.False(exception.Result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(Assert.Single(TestProgram.Ids(exception.Result)));
    }

    // The program has ended, and the run has read all that it wrote. RunAsync returns a success, as it does without the
    // function, but the result must say that the function missed something.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task A_caller_that_uses_the_token_of_the_run_can_miss_lines_of_a_program_that_has_ended(int exitCode)
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "out:second", $"exit:{exitCode}"])
        {
            StopTimeout = s_never,
            OnLineAsync = async (line, _) =>
            {
                calls++;
                await WaitUntilAsync(() => !TestProgram.IsRunning(TestProgram.Id(line.Content)));
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, cancellation.Token);
            },
        };

        var result = exitCode is 0
            ? await s_runner.RunAsync(command, cancellation.Token).InTime()
            : Assert.IsType<ProcessTextResult>(await CanceledAsync(command, cancellation.Token));

        Assert.Equal(1, calls);
        Assert.Equal(exitCode, result.ExitCode);
        Assert.EndsWith("\nsecond", result.StandardOutput, StringComparison.Ordinal);
        Assert.Throws<ProcessOutputIncompleteException>(result.EnsureCompleteOutput);
    }

    // Redact gets no token, so its cancellation is its own, even after the function has given up.
    [Fact]
    public async Task A_cancellation_while_a_secret_is_removed_is_passed_on_after_the_caller_gave_up()
    {
        using var cancellation = new CancellationTokenSource();
        using var directory = new TestDirectory();
        var expected = new OperationCanceledException("From the caller.");
        var calls = 0;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "out:second", $"id-in:{directory.FullName}", "wait"])
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = s_never,
            Redact = text => text is "second" ? throw expected : text,
            OnLineAsync = async (_, token) =>
            {
                calls++;
                // The second line has to be there before the program is killed.
                await WaitUntilAsync(() => Directory.GetFiles(directory.FullName).Length > 0);
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, token);
            },
        };

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => s_runner.RunAsync(command, cancellation.Token).InTime());

        Assert.Same(expected, actual);
        Assert.Equal(1, calls);
    }

    // The function can hear of the cancellation before the run does. The output is then read to its end, and the program has
    // ended, before the run knows that it was canceled.
    [Fact]
    public async Task A_caller_that_gives_up_before_the_run_is_told_still_ends_it_with_a_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var canceling = Task.CompletedTask;
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "exit:5"])
        {
            OnLineAsync = async (line, _) =>
            {
                await WaitUntilAsync(() => !TestProgram.IsRunning(TestProgram.Id(line.Content)));
                var isCanceling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                // .NET usually calls the last one that registered first. If the run is told first, this can only pass too easily.
                cancellation.Token.Register(() =>
                {
                    isCanceling.SetResult();
                    Thread.Sleep(500);
                });
                canceling = cancellation.CancelAsync();
                await isCanceling.Task;
                throw new OperationCanceledException(cancellation.Token);
            },
        };

        var result = await CanceledAsync(command, cancellation.Token);
        await canceling;

        Assert.Equal(5, result.ExitCode);
        Assert.True(result.IsOutputIncomplete);
    }

    // What the caller registered with the token of the run can wait for the program to end. The run must not wait for it.
    [Fact]
    public async Task A_caller_that_gives_up_before_the_run_is_told_stops_the_program()
    {
        using var cancellation = new CancellationTokenSource();
        var canceling = Task.CompletedTask;
        var hasEndedFirst = false;
        var command = new ProcessCommand(TestProgram.FullPath, ["id", "wait"])
        {
            OnLineAsync = async (line, _) =>
            {
                var isCanceling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                // .NET usually calls the last one that registered first. If the run is told first, this can only pass too easily.
                cancellation.Token.Register(() =>
                {
                    isCanceling.SetResult();
                    hasEndedFirst = SpinWait.SpinUntil(() => !TestProgram.IsRunning(TestProgram.Id(line.Content)), TimeSpan.FromSeconds(15));
                });
                canceling = cancellation.CancelAsync();
                await isCanceling.Task;
                throw new OperationCanceledException(cancellation.Token);
            },
        };

        var result = await CanceledAsync(command, cancellation.Token);
        await canceling;

        Assert.True(hasEndedFirst);
        Assert.True(result.IsOutputIncomplete);
    }

    // No later line shows that the function missed something, so only what it does with its last line can.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_caller_that_returns_has_dealt_with_the_last_line_and_one_that_throws_has_not(bool throws)
    {
        using var cancellation = new CancellationTokenSource();
        var command = new ProcessCommand(TestProgram.FullPath, ["id"])
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = s_never,
            OnLineAsync = async (line, token) =>
            {
                await WaitUntilAsync(() => !TestProgram.IsRunning(TestProgram.Id(line.Content)));
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(throws ? ConfigureAwaitOptions.None : ConfigureAwaitOptions.SuppressThrowing);
            },
        };

        var result = await s_runner.RunAsync(command, cancellation.Token).InTime();

        Assert.Equal(0, result.ExitCode);
        Assert.Single(result.Lines);
        Assert.Equal(throws, result.IsOutputIncomplete);
    }

    // A delegate of several functions returns only what the last one returns.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_function_of_a_combined_delegate_is_waited_for_in_order(bool keepsLines)
    {
        var steps = new ConcurrentQueue<string>();
        Func<ProcessOutputLine, CancellationToken, ValueTask> save = async (line, token) =>
        {
            await Task.Delay(50, token);
            steps.Enqueue($"saved {line.Content}");
        };
        Func<ProcessOutputLine, CancellationToken, ValueTask> display = (line, _) =>
        {
            steps.Enqueue($"displayed {line.Content}");
            return ValueTask.CompletedTask;
        };

        await RunAsync(keepsLines, ["out:one", "out:two"], save + display, TestContext.Current.CancellationToken);

        Assert.Equal(["saved one", "displayed one", "saved two", "displayed two"], steps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_exception_from_the_first_function_of_a_combined_delegate_ends_the_run(bool keepsLines)
    {
        var expected = new InvalidDataException("From the caller.");
        var calls = 0;
        Func<ProcessOutputLine, CancellationToken, ValueTask> save = async (_, token) =>
        {
            await Task.Delay(1, token);
            throw expected;
        };
        Func<ProcessOutputLine, CancellationToken, ValueTask> display = (_, _) =>
        {
            calls++;
            return ValueTask.CompletedTask;
        };

        var actual = await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(keepsLines, ["out:one", "wait"], save + display, TestContext.Current.CancellationToken));

        Assert.Same(expected, actual);
        Assert.Equal(0, calls);
    }

    // The caller may have closed what the second function uses.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_next_function_of_a_combined_delegate_is_not_called_after_the_run(bool keepsLines)
    {
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource();
        var calls = 0;
        Func<ProcessOutputLine, CancellationToken, ValueTask> save = async (_, _) =>
        {
            await cancellation.CancelAsync();
            await release.Task;
        };
        Func<ProcessOutputLine, CancellationToken, ValueTask> display = (_, _) =>
        {
            calls++;
            return ValueTask.CompletedTask;
        };

        await Assert.ThrowsAsync<ProcessCanceledException>(() => RunAsync(keepsLines, ["out:one", "wait"], save + display, cancellation.Token));
        release.SetResult();

        // The wait is for a call that must not come.
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_caller_that_never_returns_does_not_hold_up_a_cancellation(bool blocksThread)
    {
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource();
        var calls = new ConcurrentQueue<string>();
        void Read(ProcessOutputLine line)
        {
            calls.Enqueue(line.Content);
            cancellation.Cancel();
            if (blocksThread)
            {
                release.Task.Wait(TimeSpan.FromMinutes(1));
            }
        }

        var command = new ProcessCommand(TestProgram.FullPath, ["id", "out:second", "wait"])
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = TimeSpan.FromSeconds(1),
            OnLineAsync = (line, _) =>
            {
                Read(line);
                return new ValueTask(release.Task);
            },
        };

        var result = Assert.IsType<ProcessTextResult>(await CanceledAsync(command, cancellation.Token));
        release.SetResult();

        Assert.True(result.IsOutputIncomplete);
        Assert.False(result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(result));
        // The wait is for a second call, which must not come.
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(result.StandardOutput, Assert.Single(calls));
    }

    // The caller may close what the function uses as soon as the run is over. The program ends at once here, so the function
    // hears only then that it must give up.
    [Fact]
    public async Task A_run_waits_for_a_caller_that_was_told_late_to_give_up()
    {
        using var cancellation = new CancellationTokenSource();
        var hasEnded = false;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", "wait"])
        {
            GracePeriod = s_never,
            StopTimeout = TimeSpan.FromSeconds(2),
            OnLineAsync = async (_, token) =>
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
        };

        var result = await CanceledAsync(command, cancellation.Token);

        Assert.True(hasEnded);
        Assert.True(result.IsOutputIncomplete);
    }

    [Fact]
    public async Task A_stream_that_cannot_be_read_tells_the_caller_to_give_up()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        using var directory = new TestDirectory();
        // The two streams are read at the same time, so without this the function might never be called.
        var isBusy = Path.Combine(directory.FullName, "busy");
        var wasTold = false;
        var command = new ProcessCommand(TestProgram.FullPath, ["out:first", $"wait-for:{isBusy}", "error-bytes:80", "wait"])
        {
            Encoding = strict,
            GracePeriod = s_never,
            StopTimeout = s_never,
            OnLineAsync = async (_, token) =>
            {
                await File.Create(isBusy).DisposeAsync();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                finally
                {
                    wasTold = true;
                }
            },
        };

        await Assert.ThrowsAsync<DecoderFallbackException>(() => RunAsync(command));

        Assert.True(wasTold);
    }

    // The function can start work with the token and leave it to the caller to wait for.
    [Fact]
    public async Task The_token_is_not_canceled_when_the_run_succeeds()
    {
        List<CancellationToken> tokens = [];

        await RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:first", "error:second"])
        {
            OnLineAsync = (_, token) =>
            {
                tokens.Add(token);
                return ValueTask.CompletedTask;
            },
        });

        Assert.Equal(2, tokens.Count);
        Assert.DoesNotContain(tokens, token => token.IsCancellationRequested);
    }

    [Fact]
    public async Task A_command_that_cannot_be_used_is_refused_before_the_program_starts()
    {
        // An attempt to start it would throw another exception.
        const string Missing = "axiotypic-no-such-program";
        static ValueTask Ignore(ProcessOutputLine line, CancellationToken token) => ValueTask.CompletedTask;
        var both = new ProcessCommand(Missing) { OnLine = _ => { }, OnLineAsync = Ignore };
        var awaited = new ProcessCommand(Missing) { OnLineAsync = Ignore };
        var token = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunAsync(both, token));
        await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunForEachLineAsync(awaited, Ignore, token));
        await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunForBytesAsync(awaited, token));
        await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunInTerminalAsync(awaited, token));
    }

    private static Task<ProcessTextResult> RunAsync(ProcessCommand command) => s_runner.RunAsync(command, TestContext.Current.CancellationToken).InTime();

    /// <summary>Passes each line to the function in one of the two ways that there are.</summary>
    private static async Task<ProcessResult> RunAsync(
        bool keepsLines, string[] steps, Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, CancellationToken cancellationToken)
    {
        var command = new ProcessCommand(TestProgram.FullPath, steps)
        {
            GracePeriod = TimeSpan.Zero,
            StopTimeout = TimeSpan.FromSeconds(1),
            OnLineAsync = keepsLines ? onLine : null,
        };

        return keepsLines
            ? await s_runner.RunAsync(command, cancellationToken).InTime()
            : await s_runner.RunForEachLineAsync(command, onLine, cancellationToken).InTime();
    }

    private static async Task<ProcessResult> CanceledAsync(ProcessCommand command, CancellationToken cancellationToken) =>
        (await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(command, cancellationToken).InTime())).Result;

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The condition did not come true in time.");
            await Task.Delay(10, CancellationToken.None);
        }
    }
}
