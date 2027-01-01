// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Text;

namespace Axiotypic.CommandLine.Tests;

public sealed class ProgressDisplayTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(15);
    private const string Clear = ProgressLinesTests.Erase;

    [Theory]
    [InlineData("success", 3, "")]
    [InlineData("expected", 70, "No rows.")]
    [InlineData("unexpected", 70, "tool failed: InvalidOperationException: No file.")]
    [InlineData("canceled", 75, "Canceled.")]
    [InlineData("hang", 75, "Canceled before the command had ended.")]
    public async Task The_run_clears_the_display_even_if_the_command_does_not(string outcome, int code, string message)
    {
        using var cancellation = new CancellationTokenSource();
        await using var error = new ErrorWriter();
        // On a slow computer, the command can still be running a second after it is canceled. The run would then write a
        // notice after it clears the display. That second never ends on this clock.
        TimeProvider clock = outcome == "canceled" ? new StopClock() : TimeProvider.System;
        var runner = Tool(async (parsed, token) =>
        {
            // Leave this display to the runner. A command that never stops cannot dispose it.
            var display = ProgressDisplay.Start(parsed, () => [new("Files", 2)], ProgressTerminalTests.Terminal(), writeToLog: false);
            await error.Drawn.Task.WaitAsync(s_limit, TestContext.Current.CancellationToken);
            switch (outcome)
            {
                case "expected":
                    throw new FormatException("No rows.");
                case "unexpected":
                    throw new InvalidOperationException("No file.");
                case "canceled":
                    await cancellation.CancelAsync();
                    await error.Cleared.Task.WaitAsync(s_limit, TestContext.Current.CancellationToken);
                    display.WriteLine("Cleanup finished.");
                    token.ThrowIfCancellationRequested();
                    break;
                case "hang":
                    await cancellation.CancelAsync();
                    await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None);
                    break;
            }

            return 3;
        }, hangs: outcome == "hang", clock);

        Assert.Equal(code, await runner.RunAsync([], TextWriter.Null, error, cancellation.Token).WaitAsync(s_limit, TestContext.Current.CancellationToken));
        Assert.EndsWith(Clear + (string.IsNullOrEmpty(message) ? "" : message + Environment.NewLine), error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_result_clears_the_display_before_writing_and_has_the_same_bytes_either_way()
    {
        Assert.Equal(await ResultAsync(false), await ResultAsync(true));

        static async Task<byte[]> ResultAsync(bool show)
        {
            await using var error = new ErrorWriter();
            using var bytes = new MemoryStream();
            await using var output = new StreamWriter(bytes, new UTF8Encoding(false)) { AutoFlush = true };
            var runner = Tool(async (parsed, token) =>
            {
                var results = new ResultWriter<int> { Content = (value, options) => options.GetContent(value) };
                if (show)
                {
                    _ = ProgressDisplay.Start(parsed, () => [new("Files", 2)], ProgressTerminalTests.Terminal(), writeToLog: false);
                    await error.Drawn.Task.WaitAsync(s_limit, token);
                }

                await results.WriteAsync(17, OutputFormat.Text, parsed.InvocationConfiguration.Output, token);
                if (show)
                {
                    Assert.EndsWith(Clear, error.ToString(), StringComparison.Ordinal);
                }

                return 3;
            });
            Assert.Equal(3, await runner.RunAsync([], output, error, TestContext.Current.CancellationToken));
            Assert.NotEmpty(bytes.ToArray());
            return bytes.ToArray();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_blocked_or_failing_read_cannot_delay_or_change_the_result(bool fail)
    {
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        await using var error = new StringWriter();
        var runner = Tool(async (parsed, token) =>
        {
            await using var display = ProgressDisplay.Start(parsed, () =>
            {
                reading.TrySetResult();
                if (fail)
                {
                    throw new FormatException("No counts.");
                }

                release.Wait(token);
                return [new("Too late", 1)];
            });
            await reading.Task.WaitAsync(s_limit, token);
            return 3;
        });

        try
        {
            var token = TestContext.Current.CancellationToken;
            Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, error, token).WaitAsync(s_limit, token));
        }
        finally
        {
            release.Set();
        }

        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task A_command_can_turn_off_log_updates_and_still_write_a_line()
    {
        await using var error = new StringWriter();
        var runner = Tool(async (parsed, _) =>
        {
            await using var display = ProgressDisplay.Start(parsed, () => [new("Files", 2)], writeToLog: false);
            display.WriteLine("A\u001B[2J");
            Assert.Throws<InvalidOperationException>(() => ProgressDisplay.Start(parsed, () => []));
            return 3;
        });
        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, error, TestContext.Current.CancellationToken));
        Assert.Equal(@"A\u001B[2J" + Environment.NewLine, error.ToString());
    }

    [Fact]
    public async Task The_counts_make_way_for_whatever_the_command_writes_to_its_error()
    {
        await using var error = new ErrorWriter();
        var runner = Tool(async (parsed, token) =>
        {
            var own = parsed.InvocationConfiguration.Error;
            await using (ProgressDisplay.Start(parsed, () => [new("Files", 2)], ProgressTerminalTests.Terminal(), writeToLog: false))
            {
                await error.Drawn.Task.WaitAsync(s_limit, token);
                Write(own);
                await own.WriteLineAsync("later".AsMemory(), token);
                await own.WriteLineAsync("last", token);
            }

            await own.WriteLineAsync("after\u001B[2J", token);
            return 3;

            static void Write(TextWriter own)
            {
                own.WriteLine("text");
                own.WriteLine(17);
                own.WriteLine("{0} of {1}", 3, 4);
                own.Write("no ");
                own.Write('e');
                own.Write(['n', 'd']);
                own.WriteLine();
                own.WriteLine("a span".AsSpan());
            }
        });

        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, error, TestContext.Current.CancellationToken));

        var text = error.ToString();
        foreach (var line in (string[])["text", "17", "3 of 4", "no end", "a span", "later", "last"])
        {
            Assert.Contains($"{Clear}{line}{Environment.NewLine}Files  2  ", text, StringComparison.Ordinal);
        }

        // The display has stopped, and what the command writes is its own.
        Assert.EndsWith($"{Clear}after\u001B[2J{Environment.NewLine}", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_log_gets_what_the_command_writes_as_it_is()
    {
        await using var error = new StringWriter { NewLine = "|" };
        var runner = Tool(async (parsed, _) =>
        {
            await using var display = ProgressDisplay.Start(parsed, () => [new("Files", 2)], writeToLog: false);
            Write(parsed.InvocationConfiguration.Error);
            return 3;
        });

        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, error, TestContext.Current.CancellationToken));

        Assert.Equal("ab|1|2\n", error.ToString());

        void Write(TextWriter own)
        {
            Assert.Equal((error.Encoding, "|"), (own.Encoding, own.NewLine));
            own.Write("a");
            own.WriteLine("b");
            own.WriteLine(1);
            own.NewLine = "\n";
            own.WriteLine(2);
        }
    }

    [Fact]
    public async Task A_loop_in_a_synchronous_action_clears_its_count_before_it_writes_the_result()
    {
        // The result goes to the same writer, so that the text shows which came first.
        await using var writer = new ErrorWriter();
        var root = new RootCommand();
        root.SetAction(parsed =>
        {
            var counter = new ProgressCounter("Files");
            using (ProgressDisplay.Start(parsed, () => [counter.Read()], ProgressTerminalTests.Terminal(), writeToLog: false))
            {
                Assert.True(SpinWait.SpinUntil(() =>
                {
                    counter.Increment();
                    return writer.Drawn.Task.IsCompleted;
                }, s_limit));
            }

            parsed.InvocationConfiguration.Output.WriteLine("result");
            return 3;
        });

        Assert.Equal(3, await new CommandLineRunner(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 }
            .RunAsync([], writer, writer, TestContext.Current.CancellationToken));

        Assert.StartsWith("Files  ", writer.ToString(), StringComparison.Ordinal);
        Assert.EndsWith($"{Clear}result{Environment.NewLine}", writer.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "Files  2  0:0")]
    [InlineData(4L, "Files  2 of 4  0:0")]
    public async Task A_log_shows_a_single_counter_and_leaves_the_output_alone(long? total, string line)
    {
        await using var output = new StringWriter();
        await using var error = new ErrorWriter();
        var runner = Tool(async (parsed, token) =>
        {
            var counter = new ProgressCounter("Files", total);
            counter.Report(2);
            using (ProgressDisplay.StartCounter(parsed, counter))
            {
                await error.Drawn.Task.WaitAsync(s_limit, token);
            }

            return 3;
        });

        Assert.Equal(3, await runner.RunAsync([], output, error, TestContext.Current.CancellationToken));

        Assert.StartsWith(line, Assert.Single(error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)), StringComparison.Ordinal);
        Assert.Empty(output.ToString());
    }

    [Theory]
    [InlineData("sync", "sync")]
    [InlineData("sync", "async")]
    [InlineData("async", "sync")]
    [InlineData("async", "async")]
    public async Task Either_disposal_clears_once_and_another_one_or_a_late_report_does_nothing(string first, string second)
    {
        await using var error = new ErrorWriter();
        var runner = Tool(async (parsed, token) =>
        {
            var counter = new ProgressCounter("Files");
            var display = ProgressDisplay.Start(parsed, () => [counter.Read()], ProgressTerminalTests.Terminal(), writeToLog: false);
            await error.Drawn.Task.WaitAsync(s_limit, token);

            await DisposeAsync(display, first);
            var text = error.ToString();
            Assert.EndsWith(Clear, text, StringComparison.Ordinal);

            await DisposeAsync(display, second);
            counter.Report(7);
            counter.Increment();
            display.WriteLine("late");
            // Longer than the display waits between two drawings.
            await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            Assert.Equal(text, error.ToString());
            Assert.Equal(8, counter.Read().Completed);

            // A display that has stopped must not stop the next one.
            await using var next = ProgressDisplay.StartCounter(parsed, counter, writeToLog: false);
            await DisposeAsync(display, second);
            next.WriteLine("next");
            return 3;
        });

        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, error, TestContext.Current.CancellationToken));
        Assert.EndsWith($"{Clear}next{Environment.NewLine}", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disposal_from_several_threads_clears_the_display_before_any_of_them_goes_on()
    {
        await using var error = new ErrorWriter();
        var runner = Tool(async (parsed, token) =>
        {
            var display = ProgressDisplay.Start(parsed, () => [new("Files", 2)], ProgressTerminalTests.Terminal(), writeToLog: false);
            await error.Drawn.Task.WaitAsync(s_limit, token);
            await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(async () =>
            {
                await DisposeAsync(display, i % 2 == 0 ? "sync" : "async");
                Assert.EndsWith(Clear, error.ToString(), StringComparison.Ordinal);
            }, token)));
            return 3;
        });

        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, error, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_caller_can_leave_the_type_of_the_function_to_inference()
    {
        // This compiles only while Start has no other overload.
        var runner = Tool(async (parsed, _) =>
        {
            await using var display = ProgressDisplay.Start(parsed, new(Read), writeToLog: false);
            return 3;
        });
        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, TextWriter.Null, TestContext.Current.CancellationToken));

        static IReadOnlyList<ProgressStep> Read() => [new("Files", 1)];
    }

    [Fact]
    public async Task A_counter_is_needed()
    {
        var runner = Tool((parsed, _) =>
        {
            Assert.Throws<ArgumentNullException>("counter", () => ProgressDisplay.StartCounter(parsed, null!));
            return Task.FromResult(3);
        });
        Assert.Equal(3, await runner.RunAsync([], TextWriter.Null, TextWriter.Null, TestContext.Current.CancellationToken));
    }

    private static async Task DisposeAsync(ProgressDisplay display, string kind)
    {
        if (kind == "async")
        {
            await display.DisposeAsync();
        }
        else
        {
#pragma warning disable CA1849 // This checks the synchronous disposal too.
            display.Dispose();
#pragma warning restore CA1849
        }
    }

    private static CommandLineRunner Tool(
        Func<ParseResult, CancellationToken, Task<int>> action, bool hangs = false, TimeProvider? clock = null)
    {
        var root = new RootCommand { HelpName = "tool" };
        root.SetAction(action);
        return new CommandLineRunner(root)
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            CancellationTimeout = hangs ? TimeSpan.FromMilliseconds(200) : s_limit,
            IsExpected = exception => exception is FormatException,
            Clock = clock ?? TimeProvider.System,
        };
    }

    private sealed class ErrorWriter : StringWriter
    {
        public TaskCompletionSource Drawn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Cleared { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Write(string? value)
        {
            base.Write(value);
            Drawn.TrySetResult();
            if (value == Clear)
            {
                Cleared.TrySetResult();
            }
        }
    }
}
