// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Axiotypic.CommandLine.Tests;

/// <summary>What only a process of its own can show. The tool's codes are 64, 70 and 75, and its commands return 3.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessTests
{
    private const string Name = "Axiotypic.CommandLine.TestProgram";

    // Far longer than the tool needs, so that only one that hangs reaches it.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData(PosixSignal.SIGINT)]
    [InlineData(PosixSignal.SIGTERM)]
    public async Task A_signal_cancels_the_command(PosixSignal signal) =>
        Assert.Equal((75, "", "Canceled."), await RunAsync("stop", signal));

    // This one and the next get another signal when the run has ended, before the process has. System.CommandLine alone
    // would have let go of signals by then, so the process would end with the code of the signal.
    [Theory]
    [InlineData(PosixSignal.SIGINT)]
    [InlineData(PosixSignal.SIGTERM)]
    public async Task A_command_that_ends_in_time_after_a_signal_keeps_its_code(PosixSignal signal) =>
        Assert.Equal((3, "finished", ""), await RunAsync("finish", signal));

    // The first waits, the second blocks its thread, and the third also blocks the thread that cancels it.
    [Theory]
    [InlineData("hang", PosixSignal.SIGINT)]
    [InlineData("hang", PosixSignal.SIGTERM)]
    [InlineData("stall", PosixSignal.SIGINT)]
    [InlineData("stall", PosixSignal.SIGTERM)]
    [InlineData("callback", PosixSignal.SIGINT)]
    [InlineData("callback", PosixSignal.SIGTERM)]
    public async Task A_command_that_does_not_end_in_time_gives_the_code_for_a_cancellation(string command, PosixSignal signal) =>
        Assert.Equal((75, "", "Canceled before the command had ended."), await RunAsync(command, signal));

    [Theory]
    [InlineData(PosixSignal.SIGINT)]
    [InlineData(PosixSignal.SIGTERM)]
    public async Task A_full_pipe_that_nobody_reads_does_not_keep_a_canceled_process_alive(PosixSignal signal)
    {
        using var tool = Start(WithSignal("flood", signal));
        try
        {
            // Read nothing from standard error, so that the last message has no room either.
            await tool.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(s_limit, TestContext.Current.CancellationToken);
            Assert.Equal(75, tool.ExitCode);
        }
        finally
        {
            tool.Kill();
        }
    }

    // System.CommandLine handles signals only while the command itself runs.
    [Fact]
    public async Task A_signal_while_an_option_runs_before_the_command_ends_the_process()
    {
        var (exitCode, output, error) = await RunAsync("before", "--log");

        Assert.Equal(("", ""), (output, error));
        Assert.NotEqual(0, exitCode);
        Assert.NotEqual(75, exitCode);
    }

    // The process may go on for long after that, so it needs its signals back.
    [Theory]
    [InlineData(PosixSignal.SIGINT)]
    [InlineData(PosixSignal.SIGTERM)]
    public async Task A_signal_after_the_caller_canceled_a_command_ends_the_process(PosixSignal signal)
    {
        var (exitCode, _, error) = await RunAsync("wait", signal);

        Assert.Equal("Canceled.", error);
        Assert.NotEqual(75, exitCode);
    }

    // System.CommandLine alone does not wait for this one, and the second signal would kill it.
    [Theory]
    [InlineData(PosixSignal.SIGINT)]
    [InlineData(PosixSignal.SIGTERM)]
    public async Task A_command_that_is_busy_when_two_signals_come_still_has_its_time(PosixSignal signal)
    {
        using var tool = Start(WithSignal("block", signal));
        var token = TestContext.Current.CancellationToken;
        string? notice;
        try
        {
            // Let the command finish only after the runner has reported that it is stopping.
            notice = await tool.StandardError.ReadLineAsync(token).AsTask().WaitAsync(s_limit, token);
            await tool.StandardInput.WriteLineAsync("finish".AsMemory(), token);
        }
        catch
        {
            tool.Kill();
            throw;
        }

        Assert.Equal((3, ""), await EndAsync(tool));
        Assert.Equal("Canceling. Waiting up to 20 seconds for the command to stop.", notice);
        Assert.Equal("finished", await tool.StandardOutput.ReadLineAsync(token));
    }

    [Theory]
    [InlineData("--stop")]
    [InlineData("[stop]")]
    public async Task A_signal_cancels_an_option_or_a_directive_that_has_an_action(string argument) =>
        Assert.Equal((75, "", "Canceled."), await RunAsync(argument));

    [Fact]
    public async Task A_cycle_elsewhere_in_the_commands_does_not_prevent_a_run() =>
        Assert.Equal((3, "", ""), await RunAsync("cycle"));

    [Fact]
    public async Task A_reader_that_leaves_early_does_not_change_the_code()
    {
        using var tool = Start("lines");
        Assert.Equal("line 0", await tool.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken));

        tool.StandardOutput.Close();

        Assert.Equal((3, "wrote every line"), await EndAsync(tool));
    }

    [Fact]
    public async Task A_table_for_another_program_keeps_each_row_on_one_line()
    {
        var (exitCode, output, error) = await RunAsync("list");

        Assert.Equal((0, "", 3), (exitCode, error, output.Split('\n').Length));
    }

    [Fact]
    public async Task Progress_reaches_a_log_even_when_the_only_worker_is_blocked()
    {
        using var tool = Start("progress", "--busy");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var line = await tool.StandardError.ReadLineAsync(token).AsTask().WaitAsync(s_limit, token);
            Assert.NotNull(line);
            Assert.StartsWith("Free workers  0  ", line, StringComparison.Ordinal);
            Assert.DoesNotContain('\u001B', line);
            await tool.StandardInput.WriteLineAsync("finish".AsMemory(), token);
            Assert.Equal((3, ""), await EndAsync(tool));
            Assert.Empty(await tool.StandardOutput.ReadToEndAsync(token));
        }
        finally
        {
            tool.Kill();
        }
    }

    [Fact]
    public async Task Progress_uses_the_window_of_standard_error_when_both_other_streams_are_redirected()
    {
        const string Script = "/usr/bin/script";
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists(Script), "This needs the script command of Linux.");
        using var terminal = Process.Start(new ProcessStartInfo(Script,
            ["-qec", "stty cols 22 rows 2; \"$TEST_TOOL\" progress </dev/null >/dev/null", "/dev/null"])
        {
            Environment = { ["TEST_TOOL"] = Path.Combine(AppContext.BaseDirectory, Name), ["TERM"] = "xterm" },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = terminal.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Equal((3, ""), await EndAsync(terminal));
        var text = await output;
        Assert.StartsWith("A very", text, StringComparison.Ordinal);
        Assert.InRange(text.IndexOf('\r', StringComparison.Ordinal), 1, 21);
        Assert.EndsWith(ProgressLinesTests.Erase, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("y", 3)]
    [InlineData("n", 1)]
    public async Task A_command_can_ask_at_a_terminal(string answer, int exitCode)
    {
        const string Script = "/usr/bin/script";
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists(Script), "This needs the script command of Linux.");
        using var terminal = Process.Start(new ProcessStartInfo(Script, ["-qec", "\"$TEST_TOOL\" ask", "/dev/null"])
        {
            Environment = { ["TEST_TOOL"] = Path.Combine(AppContext.BaseDirectory, Name) },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = terminal.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await terminal.StandardInput.WriteLineAsync(answer.AsMemory(), TestContext.Current.CancellationToken);

        Assert.Equal((exitCode, ""), await EndAsync(terminal));
        Assert.Contains("Proceed? [y/N] ", await output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("RequireExplicitYes", 70, "Cannot ask for confirmation without a terminal. Pass --yes to proceed.")]
    [InlineData("Decline", 1, "")]
    [InlineData("AssumeYes", 3, "")]
    public async Task A_command_that_cannot_ask_follows_its_policy(string policy, int exitCode, string error) =>
        Assert.Equal((exitCode, "", error), await RunAsync("ask", "--policy", policy));

    // The command sets the encoding of the input, and .NET then gives another reader for Console.In. The runner still has
    // the first one, which reads from the same pipe.
    [Theory]
    [InlineData("RequireExplicitYes", "yes", 70, "Cannot ask for confirmation without a terminal. Pass --yes to proceed.")]
    [InlineData("Decline", "yes", 1, "")]
    [InlineData("AssumeYes", "no", 3, "")]
    public async Task A_pipe_cannot_answer_when_the_command_changes_the_encoding(string policy, string answer, int exitCode, string error)
    {
        using var tool = Start("ask", "--change-encoding", "--policy", policy);
        await tool.StandardInput.WriteLineAsync(answer.AsMemory(), TestContext.Current.CancellationToken);
        tool.StandardInput.Close();

        Assert.Equal((exitCode, error), await EndAsync(tool));
    }

    // Only one of the two streams is redirected, so a pipe cannot answer and a question cannot end up in a log.
    [Theory]
    [InlineData("RequireExplicitYes", "echo yes |", "", 70)]
    [InlineData("Decline", "echo yes |", "", 1)]
    [InlineData("AssumeYes", "echo no |", "", 3)]
    [InlineData("RequireExplicitYes", "", "2> /dev/null", 70)]
    [InlineData("Decline", "", "2> /dev/null", 1)]
    [InlineData("AssumeYes", "", "2> /dev/null", 3)]
    public async Task One_redirected_stream_at_a_terminal_is_enough_for_the_policy(string policy, string before, string after, int exitCode)
    {
        const string Script = "/usr/bin/script";
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists(Script), "This needs the script command of Linux.");
        using var terminal = Process.Start(new ProcessStartInfo(Script, ["-qec", $"{before} \"$TEST_TOOL\" ask --policy {policy} {after}", "/dev/null"])
        {
            Environment = { ["TEST_TOOL"] = Path.Combine(AppContext.BaseDirectory, Name) },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = terminal.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);

        Assert.Equal((exitCode, ""), await EndAsync(terminal));
        Assert.DoesNotContain("Proceed?", await output, StringComparison.Ordinal);
    }

    // The value is 449 columns wide. In lines of at most 39 columns it takes 13, and the heading and the dashes come first.
    [Theory]
    [InlineData("", 15)]
    [InlineData(" | cat", 3)]
    public async Task A_table_wraps_on_a_terminal_but_not_in_a_pipe_from_one(string pipe, int lines)
    {
        const string Script = "/usr/bin/script";
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists(Script), "This needs the script command of Linux, which gives a program a terminal.");
        using var terminal = Process.Start(new ProcessStartInfo(Script, ["-qec", $"stty cols 40; \"$TEST_TOOL\" list{pipe}", "/dev/null"])
        {
            Environment = { ["TEST_TOOL"] = Path.Combine(AppContext.BaseDirectory, Name) },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = terminal.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);

        Assert.Equal((0, ""), await EndAsync(terminal));
        Assert.Equal(lines, (await output).TrimEnd().Split('\n').Length);
    }

    [Fact]
    public async Task JSON_for_another_program_is_UTF_8_whatever_the_encoding_of_the_console()
    {
        using var document = JsonDocument.Parse(await ListInAnOldEncodingAsync("--output", "json"));

        Assert.StartsWith("Åbo 東京 Åbo", document.RootElement[0].GetString(), StringComparison.Ordinal);
    }

    // In the code page of the console on Windows, the arrow is the escape character and the note is a carriage return.
    [Fact]
    public async Task A_value_cannot_become_a_control_character_in_the_encoding_of_the_console()
    {
        var shown = OperatingSystem.IsWindows() ? @"a\u2190[31mred\u266Aover" : "a?[31mred?over";

        Assert.Equal(
            $"Name{Environment.NewLine}{new string('-', shown.Length)}{Environment.NewLine}{shown}{Environment.NewLine}",
            Encoding.Latin1.GetString(await ListInAnOldEncodingAsync("a←[31mred♪over")));
    }

    [Fact]
    public async Task Redirected_text_leads_to_a_saved_figure_even_if_its_encoding_lacks_a_letter_of_the_path()
    {
        var root = Directory.CreateTempSubdirectory("café-");
        try
        {
            var lines = await SaveFigureAsync(root.FullName);

            Assert.Equal("Counts by year", lines[0]);
            Assert.StartsWith("file:///", lines[1], StringComparison.Ordinal);
            var path = new Uri(lines[1]).LocalPath;
            Assert.StartsWith(root.FullName, path, StringComparison.Ordinal);
            Assert.Contains("<p>Counts by year</p>", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_figure_that_cannot_be_saved_gives_the_reason_and_the_write_succeeds()
    {
        var file = Path.GetTempFileName();
        try
        {
            var lines = await SaveFigureAsync(file);

            Assert.Equal("Counts by year", lines[0]);
            Assert.StartsWith("The figure could not be saved. ", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>Runs <c>figure</c> with a temporary directory of its own.</summary>
    private static async Task<string[]> SaveFigureAsync(string temporary)
    {
        // The runtime keeps a socket for diagnostics in the temporary directory, which the test must not depend on.
        using var tool = Start(
            new Dictionary<string, string?> { ["TMPDIR"] = temporary, ["TMP"] = temporary, ["TEMP"] = temporary, ["DOTNET_EnableDiagnostics"] = "0" },
            "figure");
        var output = tool.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Equal((3, ""), await EndAsync(tool));
        return (await output).Split(Environment.NewLine);
    }

    /// <summary>Runs <c>list</c> with a console that is not Unicode. On Windows the tool sets that itself.</summary>
    private static async Task<byte[]> ListInAnOldEncodingAsync(params string[] args)
    {
        using var tool = Start(new Dictionary<string, string?> { ["LC_ALL"] = "en_US.ISO-8859-1" }, ["list", .. args]);
        var output = ReadBytesAsync(tool.StandardOutput.BaseStream);
        Assert.Equal((0, ""), await EndAsync(tool));
        return await output;
    }

    private static async Task<byte[]> ReadBytesAsync(Stream stream)
    {
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, TestContext.Current.CancellationToken);
        return bytes.ToArray();
    }

    private static Task<(int ExitCode, string Output, string Error)> RunAsync(string command, PosixSignal signal) =>
        RunAsync(WithSignal(command, signal));

    private static string[] WithSignal(string command, PosixSignal signal)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() && signal == PosixSignal.SIGTERM, "Windows sends this only when it shuts down.");
        return [command, $"{signal}"];
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        using var tool = Start(args);
        var output = tool.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var (exitCode, error) = await EndAsync(tool);
        return (exitCode, (await output).TrimEnd(), error);
    }

    private static Process Start(params string[] args) => Start([], args);

    private static Process Start(Dictionary<string, string?> environment, params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? $"{Name}.exe" : Name), args)
        {
            RedirectStandardInput = args is ["block" or "progress", ..] or ["ask", "--change-encoding", ..],
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // On Windows this gives it a console of its own.
            CreateNoWindow = true,
        };
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        return Process.Start(start)!;
    }

    private static async Task<(int ExitCode, string Error)> EndAsync(Process tool)
    {
        try
        {
            var error = await tool.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken).WaitAsync(s_limit, TestContext.Current.CancellationToken);
            await tool.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(s_limit, TestContext.Current.CancellationToken);
            return (tool.ExitCode, error.TrimEnd());
        }
        finally
        {
            // Does nothing if it has ended.
            tool.Kill();
        }
    }
}
