// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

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
    public async Task A_command_that_is_busy_when_two_signals_come_still_has_its_time(PosixSignal signal) =>
        Assert.Equal((3, "finished", ""), await RunAsync("block", signal));

    [Theory]
    [InlineData("--stop")]
    [InlineData("[stop]")]
    public async Task A_signal_cancels_an_option_or_a_directive_that_has_an_action(string argument) =>
        Assert.Equal((75, "", "Canceled."), await RunAsync(argument));

    [Fact]
    public async Task A_reader_that_leaves_early_does_not_change_the_code()
    {
        using var tool = Start("lines");
        Assert.Equal("line 0", await tool.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken));

        tool.StandardOutput.Close();

        Assert.Equal((3, "wrote every line"), await EndAsync(tool));
    }

    private static Task<(int ExitCode, string Output, string Error)> RunAsync(string command, PosixSignal signal)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() && signal == PosixSignal.SIGTERM, "Windows sends this only when it shuts down.");
        return RunAsync(command, $"{signal}");
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        using var tool = Start(args);
        var output = tool.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var (exitCode, error) = await EndAsync(tool);
        return (exitCode, (await output).TrimEnd(), error);
    }

    private static Process Start(params string[] args) => Process.Start(
        new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? $"{Name}.exe" : Name), args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // On Windows this gives it a console of its own.
            CreateNoWindow = true,
        })!;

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
