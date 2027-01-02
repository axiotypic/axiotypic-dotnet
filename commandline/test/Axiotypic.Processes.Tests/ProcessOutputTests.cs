// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>What a program is given, and what is read from it.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessOutputTests
{
    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task Each_argument_reaches_the_program_unchanged()
    {
        string[] arguments =
        [
            "", " ", "two words", "\"", "\"quoted\"", @"C:\dir\", @"C:\two words\", @"\\""", "'", "$HOME", "$(id)", "%PATH%", "^&|<>;", "*", "~",
            "--option=value", "@file", "line\nbreak", "tab\t", "é 漢字 🙂",
        ];

        var result = await RunAsync(TestProgram.Command(["arguments", .. arguments]));

        Assert.Equal(arguments, result.Lines.Select(line => Encoding.UTF8.GetString(Convert.FromHexString(line.Content))));
    }

    [Fact]
    public async Task The_working_directory_is_for_one_run()
    {
        using var directory = new TestDirectory();
        var steps = TestProgram.Command("directory");

        var there = await RunAsync(new ProcessCommand(steps.Program, steps.Arguments) { WorkingDirectory = directory.FullName });
        var here = await RunAsync(steps);

        // The temporary directory can be a link, as on macOS.
        Assert.Equal(Path.GetFileName(directory.FullName), Path.GetFileName(there.StandardOutput));
        Assert.Equal(Environment.CurrentDirectory, here.StandardOutput);
    }

    [Fact]
    public async Task A_working_directory_that_is_missing_is_named()
    {
        var missing = Path.Combine(Path.GetTempPath(), "axiotypic-no-such-directory");

        var exception = await Assert.ThrowsAsync<ProcessStartException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["directory"]) { WorkingDirectory = missing }));

        Assert.IsNotType<ProgramNotFoundException>(exception);
        Assert.Contains(missing, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Environment_variables_are_added_replaced_and_removed_for_one_run()
    {
        const string Added = "AXIOTYPIC_PROCESSES_ADDED";
        const string Replaced = "AXIOTYPIC_PROCESSES_REPLACED";
        const string Removed = "AXIOTYPIC_PROCESSES_REMOVED";
        const string Kept = "AXIOTYPIC_PROCESSES_KEPT";
        string[] names = [Added, Replaced, Removed, Kept];
        var original = names.ToDictionary(name => name, Environment.GetEnvironmentVariable, StringComparer.Ordinal);
        try
        {
            foreach (var name in names)
            {
                Environment.SetEnvironmentVariable(name, name == Added ? null : "before");
            }

            var steps = TestProgram.Command([.. names.Select(name => $"variable:{name}")]);
            var changed = await RunAsync(new ProcessCommand(steps.Program, steps.Arguments)
            {
                Environment = new Dictionary<string, string?> { [Added] = "after é", [Replaced] = "after", [Removed] = null },
            });
            var unchanged = await RunAsync(steps);

            Assert.Equal(["after é", "after", "(none)", "before"], changed.Lines.Select(line => line.Content));
            Assert.Equal(["(none)", "before", "before", "before"], unchanged.Lines.Select(line => line.Content));
        }
        finally
        {
            foreach (var (name, value) in original)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    [Theory]
    [InlineData("yes\n")]
    [InlineData("é 漢字 🙂")]
    public async Task The_input_reaches_the_program_without_a_byte_order_mark(string input)
    {
        var result = await s_runner.RunForBytesAsync(new ProcessCommand(TestProgram.FullPath, ["input"]) { Input = input }, TestContext.Current.CancellationToken).InTime();

        Assert.Equal(Encoding.UTF8.GetBytes(input), result.StandardOutput.ToArray());
    }

    [Fact]
    public async Task A_program_that_asks_a_question_ends_when_there_is_no_input()
    {
        var result = await RunAsync(TestProgram.Command("input", "out:end"));

        Assert.Equal("end", result.StandardOutput);
    }

    [Fact]
    public async Task Input_that_the_program_does_not_read_is_dropped()
    {
        // More than the operating system holds for a program that does not read.
        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:done"]) { Input = new string('x', 4_000_000) });

        Assert.Equal("done", result.StandardOutput);
    }

    [Fact]
    public async Task Input_that_is_held_open_by_what_the_program_left_behind_does_not_hold_up_the_run()
    {
        using var directory = new TestDirectory();

        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["start-apart-and-exit:0", $"id-in:{directory.FullName}", "wait"]) { Input = new string('x', 4_000_000) });

        Assert.Equal(0, result.ExitCode);
        Assert.True(SpinWait.SpinUntil(() => Directory.GetFiles(directory.FullName).Length is 1, TimeSpan.FromSeconds(20)));
        using var left = Process.GetProcessById(int.Parse(Path.GetFileName(Assert.Single(Directory.GetFiles(directory.FullName))), System.Globalization.CultureInfo.InvariantCulture));
        left.Kill();
        // Windows deletes no file that a program still has open.
        await TestProgram.AssertEndedAsync(left.Id);
    }

    [Fact]
    public async Task Input_that_the_encoding_cannot_write_is_an_error_before_the_program_starts()
    {
        var ascii = Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

        await Assert.ThrowsAsync<EncoderFallbackException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["input"]) { Encoding = ascii, Input = "é" }));
    }

    [Fact]
    public async Task A_cancellation_while_encoding_the_input_prevents_startup()
    {
        using var cancellation = new CancellationTokenSource();
        using var directory = new TestDirectory();
        var command = new ProcessCommand(TestProgram.FullPath, ["input"])
        {
            Input = "text",
            Encoding = new CancelingEncoding(cancellation),
            // An attempt to start the program would throw a ProcessStartException.
            WorkingDirectory = Path.Combine(directory.FullName, "missing"),
        };

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() => s_runner.RunAsync(command, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task Lines_say_which_stream_they_are_from_and_keep_its_order()
    {
        var result = await RunAsync(TestProgram.Command("out:one", "error:two", "out:", "error:three", "out:four"));

        Assert.Equal("one\n\nfour", result.StandardOutput);
        Assert.Equal("two\nthree", result.StandardError);
        Assert.Equal(["one", "", "four"], result.Lines.Where(line => !line.StandardError).Select(line => line.Content));
        Assert.Equal(5, result.Lines.Count);
    }

    [Fact]
    public async Task Bytes_are_not_changed()
    {
        // No byte order mark is taken off, no line ending is changed and nothing has to be valid text.
        var result = await s_runner.RunForBytesAsync(TestProgram.Command("bytes:EFBBBF00FF0D0A0A", "error-bytes:80"), TestContext.Current.CancellationToken).InTime();

        Assert.Equal(Convert.FromHexString("EFBBBF00FF0D0A0A"), result.StandardOutput.ToArray());
        Assert.Equal([0x80], result.StandardError.ToArray());
    }

    // The length is a power of two, so the array is full when the output ends.
    [Fact]
    public async Task Bytes_do_not_take_twice_the_memory_that_they_need()
    {
        const int Length = 1 << 16;

        var result = await s_runner.RunForBytesAsync(
            new ProcessCommand(TestProgram.FullPath, ["input"]) { Input = new string('x', Length) }, TestContext.Current.CancellationToken).InTime();

        Assert.Equal(Length, result.StandardOutput.Length);
        Assert.InRange(ArrayLength(result.StandardOutput), Length, (2 * Length) - 1);
    }

    private static int ArrayLength(ReadOnlyMemory<byte> memory)
    {
        unsafe
        {
            // This only reads its length.
            Assert.True(MemoryMarshal.TryGetArray(memory, out var array));
            return array.Array!.Length;
        }
    }

    [Fact]
    public async Task The_encoding_applies_to_the_input_and_the_output()
    {
        var chosen = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["bytes:E90A", "input"]) { Encoding = Encoding.Latin1, Input = "ü" });
        var usual = await RunAsync(TestProgram.Command("bytes:C3A90A"));

        Assert.Equal("é\nü", chosen.StandardOutput);
        Assert.Equal("é", usual.StandardOutput);
    }

    [Fact]
    public async Task A_line_reaches_the_caller_before_the_program_ends()
    {
        using var cancellation = new CancellationTokenSource();
        var lines = new List<ProcessOutputLine>();

        // The program would wait for a minute, so the run ends in time only because the line came first.
        await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand(TestProgram.FullPath, ["out:ready", "wait"])
            {
                OnLine = line =>
                {
                    lines.Add(line);
                    cancellation.Cancel();
                },
            },
            cancellation.Token).InTime());

        Assert.Equal("ready", Assert.Single(lines).Content);
    }

    [Fact]
    public async Task No_two_calls_to_the_caller_overlap()
    {
        string[] steps = [.. Enumerable.Range(0, 20).SelectMany(number => (string[])[$"out:{number}", $"error:{number}"])];
        var (calls, overlaps, inside) = (0, 0, 0);

        await RunAsync(new ProcessCommand(TestProgram.FullPath, steps)
        {
            OnLine = _ =>
            {
                overlaps += Interlocked.Increment(ref inside) - 1;
                Thread.Sleep(2);
                calls++;
                Interlocked.Decrement(ref inside);
            },
        });

        Assert.Equal(40, calls);
        Assert.Equal(0, overlaps);
    }

    [Fact]
    public async Task Nothing_is_passed_on_after_the_caller_throws()
    {
        var calls = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:one", "error:two", "wait"])
        {
            OnLine = _ =>
            {
                calls++;
                // Long enough for a line from the other stream to wait for its turn.
                Thread.Sleep(200);
                throw new InvalidDataException("From the caller.");
            },
        }));

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task A_secret_is_removed_before_a_line_is_kept_or_passed_on()
    {
        var passed = new List<string>();

        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["out:token=s3cret", "error:bad token s3cret", "exit:1"])
        {
            Redact = text => text.Replace("s3cret", "***", StringComparison.Ordinal),
            OnLine = line => passed.Add(line.Content),
        });
        var failure = Assert.Throws<ProcessFailedException>(result.EnsureSuccess);

        Assert.Equal("token=***", result.StandardOutput);
        Assert.Equal("bad token ***", result.StandardError);
        Assert.Equal(["bad token ***", "token=***"], passed.Order(StringComparer.Ordinal));
        Assert.EndsWith("bad token ***", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "wait")]
    [InlineData(false, "wait")]
    // The program has succeeded, but the caller has not.
    [InlineData(false, "exit:0")]
    public async Task An_exception_from_the_caller_stops_the_program_and_ends_the_run(bool isRedacting, string lastStep)
    {
        var expected = new InvalidDataException("From the caller.");
        var id = "";
        void Read(string text)
        {
            if (text is "bad")
            {
                throw expected;
            }

            id = text;
        }

        var actual = await Assert.ThrowsAsync<InvalidDataException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["id", "out:bad", lastStep])
        {
            Redact = isRedacting ? text => { Read(text); return text; } : null,
            OnLine = isRedacting ? null : line => Read(line.Content),
        }));

        Assert.Same(expected, actual);
        await TestProgram.AssertEndedAsync(TestProgram.Id(id));
    }

    // It is not from the run's own token, so the run was not canceled.
    [Theory]
    [InlineData("out:bad")]
    [InlineData("error:bad")]
    public async Task A_cancellation_that_the_caller_throws_is_passed_on(string step)
    {
        var expected = new OperationCanceledException("From the caller.");

        var actual = await Assert.ThrowsAsync<OperationCanceledException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, [step, "wait"]) { OnLine = _ => throw expected }));

        Assert.Same(expected, actual);
    }

    // The caller's function waits for the end of the program, which comes only once the run has seen that the other stream
    // cannot be read.
    [Fact]
    public async Task A_stream_that_cannot_be_read_stops_the_program_while_the_caller_is_busy()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        using var directory = new TestDirectory();
        // The two streams are read at the same time, so without this the function might never be called.
        var isBusy = Path.Combine(directory.FullName, "busy");
        var hasSeenTheEnd = false;
        var command = new ProcessCommand(TestProgram.FullPath, ["id", $"wait-for:{isBusy}", "error-bytes:80", "wait"])
        {
            Encoding = strict,
            OnLine = line =>
            {
                File.Create(isBusy).Dispose();
                TestProgram.WaitUntilEnded(line.Content);
                hasSeenTheEnd = true;
            },
        };

        await Assert.ThrowsAsync<DecoderFallbackException>(() => RunAsync(command));

        Assert.True(hasSeenTheEnd);
    }

    [Fact]
    public async Task Output_that_the_encoding_cannot_read_stops_the_program_and_ends_the_run()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        await Assert.ThrowsAsync<DecoderFallbackException>(() => RunAsync(new ProcessCommand(TestProgram.FullPath, ["error-bytes:80", "wait"]) { Encoding = strict }));
    }

    // The program would otherwise wait for ever for someone to read the rest of what it writes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stream_that_cannot_be_read_stops_the_program_and_ends_the_run(bool isError)
    {
        var expected = new IOException("The stream broke.");

        var actual = await Assert.ThrowsAsync<IOException>(() => ProcessRunner.RunAsync(
            TestProgram.Command("wait"), new FailingCapture(isError, expected), TestContext.Current.CancellationToken).InTime());

        Assert.Same(expected, actual);
    }

    // Leaving Redact out of account without a word would let a secret through.
    [Fact]
    public async Task A_function_that_works_on_lines_is_refused_where_nothing_reads_lines()
    {
        var redacting = new ProcessCommand("git") { Redact = text => text };
        var listening = new ProcessCommand("git") { OnLine = _ => { } };

        foreach (var command in (ProcessCommand[])[redacting, listening])
        {
            await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunForBytesAsync(command, TestContext.Current.CancellationToken));
            await Assert.ThrowsAsync<ArgumentException>("command", () => s_runner.RunInTerminalAsync(command, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_run_leaves_no_file_open()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux lists the files that a program has open.");

        var result = await RunAsync(TestProgram.Command("leak:60"));

        // One for each run would be 60. Others come and go with the threads that .NET uses.
        Assert.InRange(int.Parse(result.StandardOutput, System.Globalization.CultureInfo.InvariantCulture), -20, 20);
    }

    [Fact]
    public async Task A_program_that_cannot_start_because_too_many_files_are_open_is_named()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux lists the files that a program has open.");

        var result = await RunAsync(new ProcessCommand("/bin/sh", ["-c", "ulimit -n 200; exec \"$0\" run-with-few-files:200", TestProgram.FullPath]));

        Assert.Equal(nameof(ProcessStartException), result.StandardOutput);
    }

    // A shell passes on a file that it has open, and so would this program. On an older Linux, or in a container that forbids
    // the system call, .NET cannot start a program without them.
    [Fact]
    public async Task A_program_does_not_get_the_other_files_that_this_one_has_open()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux lists the files that a program has open.");

        var result = await RunAsync(new ProcessCommand("/bin/sh", ["-c", "exec 9</dev/null \"$0\" has-file:9", TestProgram.FullPath]));

        Assert.Equal(CanKeepFilesBack() ? "True False False" : "True True True", result.StandardOutput);
    }

    [Fact]
    public async Task A_run_in_the_terminal_writes_where_this_program_writes()
    {
        // The outer program's output is read here. The inner one writes to it without its help.
        var result = await RunAsync(TestProgram.Command("run-in-terminal", "out:inner", "error:problem", "input", "exit:5"));

        Assert.Equal("inner", result.StandardOutput);
        Assert.Equal("problem", result.StandardError);
        Assert.Equal(5, result.ExitCode);
    }

    private static Task<ProcessTextResult> RunAsync(ProcessCommand command) => s_runner.RunAsync(command, TestContext.Current.CancellationToken).InTime();

    private static bool CanKeepFilesBack()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("true") { InheritedHandles = [] })!;
            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(20)));
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    private sealed class CancelingEncoding(CancellationTokenSource cancellation) : UTF8Encoding
    {
        public override byte[] GetBytes(string s)
        {
            cancellation.Cancel();
            return base.GetBytes(s);
        }
    }

    /// <summary>Cannot read one stream, and reads the other to its end.</summary>
    private sealed class FailingCapture(bool failsOnError, Exception failure) : OutputCapture<ProcessResult>
    {
        public override ProcessResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) => new("test", exitCode);

        protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
        {
            if (isError == failsOnError)
            {
                throw failure;
            }

            await reader.ReadToEndAsync(cancellationToken);
        }
    }
}
