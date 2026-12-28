// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;
using System.Text;

namespace Axiotypic.CommandLine.Tests;

/// <summary>Whole command lines in memory. The tool's codes are 64, 70 and 75.</summary>
public sealed class CommandLineRunnerTests : IDisposable
{
    // Far longer than a command needs, so that only one that hangs reaches it.
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    [Fact]
    public async Task A_command_returns_its_own_code_and_writes_to_the_writers_of_the_run()
    {
        var name = new Argument<string>("name");
        var greet = new Command("greet") { name };
        greet.SetAction(parsed =>
        {
            parsed.InvocationConfiguration.Output.WriteLine($"Hello {parsed.GetValue(name)}");
            parsed.InvocationConfiguration.Error.WriteLine("A warning");
            return 3;
        });

        Assert.Equal(3, await RunAsync(Tool(greet), "greet", "Ada"));

        AssertWrote("Hello Ada", "A warning");
    }

    [Fact]
    public async Task A_bad_command_line_shows_each_error_and_runs_nothing()
    {
        var ran = false;
        var count = new Option<int>("--count") { Required = true };
        var add = new Command("add") { count };
        add.SetAction(_ => ran = true);

        Assert.Equal(64, await RunAsync(Tool(add), "add", "--coumt", "1"));

        AssertWrote("", "Unrecognized command or argument '--coumt'.", "Unrecognized command or argument '1'.", "Option '--count' is required.");
        Assert.False(ran);
    }

    [Fact]
    public async Task A_command_line_without_a_command_is_bad()
    {
        Assert.Equal(64, await RunAsync(Tool(new Command("add"))));

        AssertWrote("", "Required command was not provided.");
    }

    [Fact]
    public async Task Help_goes_to_the_output()
    {
        Assert.Equal(0, await RunAsync(Tool(new Command("add", "Adds numbers.")), "--help"));

        Assert.Contains("Adds numbers.", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_error.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_expected_exception_shows_only_its_message(bool isAsync)
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new FormatException("The file has no rows."), isAsync)), "throw", "--trace"));

        AssertWrote("", "The file has no rows.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Any_other_exception_shows_its_type_too(bool isAsync)
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException("No such row."), isAsync)), "throw"));

        AssertWrote("", "test-tool failed: InvalidOperationException: No such row.");
    }

    [Theory]
    [InlineData("The server said \u001B[2J\u0007 and \u202E.", @"The server said \u001B[2J\u0007 and \u202E.")]
    [InlineData("50%\rdone\u2028next\u0085", @"50%\rdone\u2028next\u0085")]
    [InlineData("Two lines:\n\tone\r\n\ttwo", "Two lines:\n\tone\r\n\ttwo")]
    [InlineData("Ends with \r\r\n\r", "Ends with \\r\r\n\\r")]
    [InlineData("←東京 é", "←東京 é")]
    [InlineData("\u061C\u200E\u200F", @"\u061C\u200E\u200F")]
    public async Task A_message_cannot_act_on_the_terminal_and_keeps_its_lines_and_tabs(string message, string expected)
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new FormatException(message))), "throw"));
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException(message))), "throw"));

        Assert.Equal(
            $"{expected}{Environment.NewLine}test-tool failed: InvalidOperationException: {expected}{Environment.NewLine}", _error.ToString());
    }

    [Fact]
    public async Task The_message_of_a_cancellation_and_a_stack_trace_cannot_act_on_the_terminal()
    {
        var command = new Command("copy");
        command.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new CopyCanceledException("Copied \u001B[31m.");
        });

        Assert.Equal(75, await CancelAsync(Tool(command), "copy"));
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException("No \u001B[31m."))), "throw", "--trace"));

        var errors = _error.ToString();
        Assert.StartsWith(@"Copied \u001B[31m.", errors, StringComparison.Ordinal);
        Assert.Contains(@"System.InvalidOperationException: No \u001B[31m.", errors, StringComparison.Ordinal);
        Assert.Contains($"{Environment.NewLine}   at {typeof(CommandLineRunnerTests).FullName}.", errors, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', errors);
    }

    [Fact]
    public async Task An_argument_that_an_error_quotes_cannot_act_on_the_terminal()
    {
        var format = new Option<string>("--format").AcceptOnlyFromAmong("text", "json");
        var list = new Command("list") { format };
        list.SetAction(_ => { });

        Assert.Equal(64, await RunAsync(Tool(list), "list", "--format", "\u001B[2J"));

        // System.CommandLine puts each value that it takes on a line of its own, after a tab.
        Assert.Contains(@"\u001B[2J", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("\n\t'text'", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', _error.ToString());
    }

    [Fact]
    public async Task No_character_of_a_message_becomes_a_control_character_in_the_encoding_of_the_console()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(437)!;
        using var bytes = new MemoryStream();
        await using (var error = new StreamWriter(bytes, encoding) { NewLine = "\n" })
        {
            var runner = Tool(Throwing(new FormatException("a←[31mred♪over\n\té 東")));
            Assert.Equal(70, await runner.RunAsync(["throw"], _output, error, TestContext.Current.CancellationToken));
        }

        Assert.Equal("a\\u2190[31mred\\u266Aover\n\té ?\n", encoding.GetString(bytes.ToArray()));
    }

    [Theory]
    [InlineData(64, @"Unrecognized command or argument '\u00E9\uD83D\uDE00'.", "\u00E9\U0001F600")]
    [InlineData(70, @"Bad \u00E9\uD83D\uDE00\uFFFD.", "throw")]
    public async Task A_console_that_refuses_a_character_changes_neither_the_code_nor_the_rest_of_the_message(int code, string expected, string argument)
    {
        var strict = Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        using var bytes = new MemoryStream();
        await using (var error = new StreamWriter(bytes, strict) { NewLine = "\n" })
        {
            var command = Throwing(new FormatException("Bad \u00E9\U0001F600\uD800."));
            Assert.Equal(code, await Tool(command).RunAsync([argument], _output, error, TestContext.Current.CancellationToken));
        }

        Assert.Contains($"{expected}\n", strict.GetString(bytes.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unpaired_surrogate_in_an_error_does_not_break_a_strict_UTF_8_writer()
    {
        using var bytes = new MemoryStream();
        await using (var error = new StreamWriter(bytes, new UTF8Encoding(false, true)) { AutoFlush = true, NewLine = "\n" })
        {
            var command = Throwing(new FormatException("A\uD800B\U0001F600\uDC00"));
            Assert.Equal(70, await Tool(command).RunAsync(["throw"], _output, error, TestContext.Current.CancellationToken));
        }

        Assert.Equal("A\uFFFDB\U0001F600\uFFFD\n", Encoding.UTF8.GetString(bytes.ToArray()));
    }

    [Fact]
    public async Task The_stack_trace_shows_when_the_tool_asks_for_it()
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException("No such row."))), "throw", "--trace"));

        Assert.StartsWith("test-tool failed: System.InvalidOperationException: No such row.", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains($"   at {typeof(CommandLineRunnerTests).FullName}.", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancellation_has_a_code_of_its_own()
    {
        Assert.Equal(75, await CancelAsync(Tool(Waiting()), "wait"));

        AssertWrote("", "Canceled.");
    }

    [Fact]
    public async Task A_cancellation_that_is_expected_shows_its_message()
    {
        var copy = new Command("copy");
        copy.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new CopyCanceledException("Canceled after 2 of 5 files.");
        });

        Assert.Equal(75, await CancelAsync(Tool(copy), "copy"));

        AssertWrote("", "Canceled after 2 of 5 files.");
    }

    [Fact]
    public async Task A_command_that_ends_in_its_own_way_after_a_cancellation_keeps_its_code()
    {
        var copy = new Command("copy");
        copy.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return 3;
        });

        Assert.Equal(3, await CancelAsync(Tool(copy), "copy"));

        AssertWrote("");
    }

    [Fact]
    public async Task A_command_that_does_not_end_in_time_is_left_behind()
    {
        var end = new TaskCompletionSource<int>();
        var copy = new Command("copy");
        copy.SetAction((_, _) => end.Task);

        // The limit here only has to be far shorter than the default.
        Assert.Equal(75, await CancelAsync(Tool(TimeSpan.FromMilliseconds(100), copy), "copy").WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        AssertWrote("", "Canceled before the command had ended.");
        end.SetResult(3);
    }

    [Fact]
    public async Task A_command_that_ends_just_after_its_time_never_gives_a_code_that_nobody_chose()
    {
        for (var i = 0; i < 2000; i++)
        {
            var isRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var end = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var copy = new Command("copy");
            copy.SetAction((_, _) =>
            {
                isRunning.SetResult();
                return end.Task;
            });
            using var cancellation = new CancellationTokenSource();
            var run = Tool(TimeSpan.Zero, copy).RunAsync(["copy"], TextWriter.Null, TextWriter.Null, cancellation.Token);
            await isRunning.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);

#pragma warning disable CA1849 // CancelAsync would give the run time to end before the next line.
            cancellation.Cancel();
#pragma warning restore CA1849
            end.SetResult(3);

            var exitCode = await run;
            Assert.True(exitCode is 3 or 75, $"Run {i} gave {exitCode}.");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_command_does_not_start_after_a_cancellation_of_the_option_before_it(bool endsInTime)
    {
        var ran = false;
        var isRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var option = new FirstAction((_, _) =>
        {
            isRunning.SetResult();
            return end.Task;
        });
        var copy = new Command("copy") { new Option<bool>("--log") { Action = option } };
        copy.SetAction(_ => ran = true);
        using var cancellation = new CancellationTokenSource();
        var run = Tool(endsInTime ? s_timeout : TimeSpan.FromMilliseconds(100), copy).RunAsync(["copy", "--log"], _output, _error, cancellation.Token);
        await isRunning.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        if (endsInTime)
        {
            end.SetResult(0);
        }

        Assert.Equal(75, await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        AssertWrote("", endsInTime ? "Canceled." : "Canceled before the command had ended.");
        end.TrySetResult(0);
        // Long enough for a command that would still start.
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        Assert.False(ran);
    }

    [Fact]
    public async Task A_failure_after_a_cancellation_is_a_failure()
    {
        var copy = new Command("copy");
        copy.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new FormatException("Could not delete the half of a file.");
        });

        Assert.Equal(70, await CancelAsync(Tool(copy), "copy"));

        AssertWrote("", "Could not delete the half of a file.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_cancellation_that_the_user_did_not_ask_for_is_a_failure(bool isAsync)
    {
        // What HttpClient throws when a request takes too long.
        var timeout = new TaskCanceledException("The request took too long.");

        Assert.Equal(70, await RunAsync(Tool(Throwing(timeout, isAsync)), "throw"));

        AssertWrote("", "test-tool failed: TaskCanceledException: The request took too long.");
    }

    [Fact]
    public async Task A_synchronous_command_can_end_early_when_the_caller_cancels()
    {
        using var cancellation = new CancellationTokenSource();
        var copy = new Command("copy");
        copy.SetAction(_ =>
        {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        });

        Assert.Equal(75, await Tool(copy).RunAsync(["copy"], _output, _error, cancellation.Token));

        AssertWrote("", "Canceled.");
    }

    [Fact]
    public async Task An_option_that_runs_before_the_command_leaves_the_code_to_the_command()
    {
        using var cancellation = new CancellationTokenSource();
        var copy = new Command("copy") { new Option<bool>("--log") { Action = new FirstAction(WriteAsync) } };
        copy.SetAction(_ =>
        {
            cancellation.Cancel();
            return 3;
        });

        Assert.Equal(3, await Tool(copy).RunAsync(["copy", "--log"], _output, _error, cancellation.Token));

        AssertWrote("Started the log.");

        static async Task<int> WriteAsync(ParseResult parsed, CancellationToken cancellationToken)
        {
            await parsed.InvocationConfiguration.Output.WriteLineAsync("Started the log.", cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_response_file_is_read_only_if_the_tool_allows_it(bool isAllowed)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-commandline-test-");
        try
        {
            var file = Path.Combine(directory.FullName, "arguments.txt");
            await File.WriteAllTextAsync(file, "one\ntwo\n", TestContext.Current.CancellationToken);
            var words = new Argument<string[]>("words");
            var say = new Command("say") { words };
            say.SetAction(parsed => parsed.InvocationConfiguration.Output.WriteLine(string.Join(' ', parsed.GetValue(words)!)));

            Assert.Equal(0, await RunAsync(Tool(isAllowed, s_timeout, say), "say", $"@{file}"));

            AssertWrote(isAllowed ? "one two" : $"@{file}");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_error_that_cannot_be_shown_leaves_the_code()
    {
        await using var closed = new ClosedWriter();

        Assert.Equal(64, await Tool(new Command("add")).RunAsync(["ad"], _output, closed, TestContext.Current.CancellationToken));
        Assert.Equal(70, await Tool(Throwing(new InvalidOperationException())).RunAsync(["throw"], _output, closed, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_disposed_error_writer_leaves_the_exit_code()
    {
        var closed = new StringWriter();
        await closed.DisposeAsync();

        Assert.Equal(64, await Tool(new Command("add")).RunAsync(["ad"], _output, closed, TestContext.Current.CancellationToken));
        Assert.Equal(70, await Tool(Throwing(new InvalidOperationException())).RunAsync(["throw"], _output, closed, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task One_runner_can_run_many_command_lines_at_the_same_time()
    {
        var code = new Argument<int>("code");
        var end = new Command("end") { code };
        end.SetAction(async (parsed, cancellationToken) =>
        {
            await Task.Yield();
            await parsed.InvocationConfiguration.Output.WriteAsync($"{parsed.GetValue(code)}", cancellationToken).ConfigureAwait(false);
            return parsed.GetValue(code);
        });
        var runner = Tool(end, Waiting());
        using var cancellation = new CancellationTokenSource();
        var waiting = runner.RunAsync(["wait"], _output, _error, cancellation.Token);

        await Parallel.ForAsync(0, 100, TestContext.Current.CancellationToken, async (i, cancellationToken) =>
        {
            await using var output = new StringWriter();
            Assert.Equal(i, await runner.RunAsync(["end", $"{i}"], output, TextWriter.Null, cancellationToken));
            Assert.Equal($"{i}", output.ToString());
        });

        await cancellation.CancelAsync();
        Assert.Equal(75, await waiting);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(int.MaxValue + 1L)]
    public void A_time_that_no_timer_takes_is_refused(long milliseconds) =>
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new CommandLineRunner(new RootCommand())
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            CancellationTimeout = TimeSpan.FromMilliseconds(milliseconds),
        });

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
    }

    private static CommandLineRunner Tool(params Command[] commands) => Tool(allowsResponseFiles: false, s_timeout, commands);

    private static CommandLineRunner Tool(TimeSpan timeout, params Command[] commands) => Tool(allowsResponseFiles: false, timeout, commands);

    private static CommandLineRunner Tool(bool allowsResponseFiles, TimeSpan timeout, params Command[] commands)
    {
        var trace = new Option<bool>("--trace") { Recursive = true };
        var root = new RootCommand("A tool for these tests.") { trace };
        root.HelpName = "test-tool";
        foreach (var command in commands)
        {
            root.Add(command);
        }

        return new(root)
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            IsExpected = exception => exception is FormatException or CopyCanceledException,
            ShowsStackTrace = parsed => parsed.GetValue(trace),
            CancellationTimeout = timeout,
            AllowsResponseFiles = allowsResponseFiles,
        };
    }

    private static Command Throwing(Exception exception, bool isAsync = false)
    {
        var command = new Command("throw");
        if (isAsync)
        {
            command.SetAction(async (_, _) =>
            {
                await Task.Yield();
                throw exception;
            });
        }
        else
        {
            command.SetAction(int (_) => throw exception);
        }

        return command;
    }

    private static Command Waiting()
    {
        var command = new Command("wait");
        command.SetAction((_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));
        return command;
    }

    private Task<int> RunAsync(CommandLineRunner runner, params string[] args) =>
        runner.RunAsync(args, _output, _error, TestContext.Current.CancellationToken);

    /// <summary>Runs a command line, and cancels it when the command is waiting.</summary>
    private async Task<int> CancelAsync(CommandLineRunner runner, params string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        var run = runner.RunAsync(args, _output, _error, cancellation.Token);
        Assert.False(run.IsCompleted);
        await cancellation.CancelAsync();
        return await run;
    }

    private void AssertWrote(string output, params string[] errors)
    {
        Assert.Equal(output, _output.ToString().TrimEnd());
        Assert.Equal(errors, _error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>An option's action that runs before the command.</summary>
    private sealed class FirstAction(Func<ParseResult, CancellationToken, Task<int>> run) : AsynchronousCommandLineAction
    {
        public override bool Terminating => false;

        public override Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default) => run(parseResult, cancellationToken);
    }

    private sealed class CopyCanceledException(string message) : OperationCanceledException(message);

    /// <summary>What is left to write to when whoever read it has gone.</summary>
    private sealed class ClosedWriter : StringWriter
    {
        public override Task WriteLineAsync(string? value) => Task.FromException(new IOException("The pipe is closed."));
    }
}
