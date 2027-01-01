// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;

namespace Axiotypic.CommandLine.Tests;

/// <summary>
/// The overloads that write to the console, against the one that is given its writers. The tool's codes are 64, 70 and 75.
/// </summary>
/// <remarks>These tests replace the writers of the console, which every test shares, so they run alone.</remarks>
[Collection(nameof(ConsoleTests))]
[CollectionDefinition(nameof(ConsoleTests), DisableParallelization = true)]
public sealed class ConsoleTests
{
    // Far longer than a command needs, so that only one that hangs reaches it.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    /// <summary>When the caller cancels.</summary>
    private enum Cancellation
    {
        Never,
        BeforeTheRun,

        /// <summary>When the action of the command, or of the option before it, says that it has started.</summary>
        DuringTheAction,
    }

    [Fact]
    public Task A_command_that_ends_gives_the_same_on_the_console_as_with_writers() =>
        AssertSameAsync(["greet", "Ada"], Cancellation.Never, 3, "Hello Ada", "A warning");

    [Fact]
    public Task A_bad_command_line_gives_the_same_on_the_console_as_with_writers() =>
        AssertSameAsync(["greet"], Cancellation.Never, 64, "", "Required argument 'name' missing for command: 'greet'.");

    [Fact]
    public Task A_cancellation_before_the_run_gives_the_same_on_the_console_as_with_writers() =>
        AssertSameAsync(["wait"], Cancellation.BeforeTheRun, 75, "", "Canceled.");

    // This command is synchronous and gets no token, so only the runner can stop it.
    [Fact]
    public Task A_synchronous_command_does_not_start_on_the_console_after_a_cancellation() =>
        AssertSameAsync(["save"], Cancellation.BeforeTheRun, 75, "", "Canceled.");

    [Fact]
    public Task A_cancellation_of_a_command_gives_the_same_on_the_console_as_with_writers() =>
        AssertSameAsync(["wait"], Cancellation.DuringTheAction, 75, "The command started", "Canceled.");

    // The command would write a line of its own if it started.
    [Fact]
    public Task A_cancellation_of_the_option_before_a_command_gives_the_same_on_the_console_as_with_writers() =>
        AssertSameAsync(["log", "--first"], Cancellation.DuringTheAction, 75, "The option started", "Canceled.");

    private static async Task AssertSameAsync(string[] args, Cancellation cancellation, int exitCode, string output, string error)
    {
        var withWriters = await RunAsync(cancellation, (tool, writers, token) => tool.RunAsync(args, writers.Output, writers.Error, token));

        Assert.Equal((exitCode, output, error), (withWriters.ExitCode, withWriters.Output.TrimEnd(), withWriters.Error.TrimEnd()));
        Assert.Equal(withWriters, await RunAsync(cancellation, (tool, _, token) => tool.RunAsync(args, token)));
        Assert.Equal(withWriters, await RunAsync(cancellation, (tool, _, token) => tool.RunAsync(args, cancellationToken: token)));
        if (cancellation == Cancellation.Never)
        {
#pragma warning disable CA2016 // This is the overload for a caller that has no token.
            Assert.Equal(withWriters, await RunAsync(cancellation, (tool, _, _) => tool.RunAsync(args)));
#pragma warning restore CA2016
        }
    }

    /// <summary>Runs a new tool. The writers that <paramref name="run"/> gets are those of the console too.</summary>
    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(
        Cancellation cancellation, Func<CommandLineRunner, (TextWriter Output, TextWriter Error), CancellationToken, Task<int>> run)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        if (cancellation == Cancellation.BeforeTheRun)
        {
            await source.CancelAsync();
        }

        var hasStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tool = Tool(hasStarted);
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var (consoleOutput, consoleError) = (Console.Out, Console.Error);
        try
        {
            Console.SetOut(output);
            Console.SetError(error);
            var running = run(tool, (output, error), source.Token);
            if (cancellation == Cancellation.DuringTheAction)
            {
                await hasStarted.Task.WaitAsync(s_limit, TestContext.Current.CancellationToken);
                await source.CancelAsync();
            }

            var exitCode = await running.WaitAsync(s_limit, TestContext.Current.CancellationToken);
            return (exitCode, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(consoleOutput);
            Console.SetError(consoleError);
        }
    }

    private static CommandLineRunner Tool(TaskCompletionSource hasStarted)
    {
        var name = new Argument<string>("name");
        var greet = new Command("greet") { name };
        greet.SetAction(async (parsed, cancellationToken) =>
        {
            await parsed.InvocationConfiguration.Output.WriteLineAsync($"Hello {parsed.GetValue(name)}".AsMemory(), cancellationToken);
            await parsed.InvocationConfiguration.Error.WriteLineAsync("A warning".AsMemory(), cancellationToken);
            return 3;
        });

        var wait = new Command("wait");
        wait.SetAction((parsed, cancellationToken) => WaitAsync("The command started", hasStarted, parsed, cancellationToken));

        var log = new Command("log") { new Option<bool>("--first") { Action = new WaitingOption(hasStarted) } };
        log.SetAction(parsed => parsed.InvocationConfiguration.Output.WriteLine("The command started"));

        var save = new Command("save");
        save.SetAction(parsed => parsed.InvocationConfiguration.Output.WriteLine("The command started"));

        return new(new RootCommand("A tool for these tests.") { greet, wait, log, save })
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            CancellationTimeout = s_limit,
        };
    }

    private static async Task<int> WaitAsync(string message, TaskCompletionSource hasStarted, ParseResult parsed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await parsed.InvocationConfiguration.Output.WriteLineAsync(message.AsMemory(), cancellationToken);
        hasStarted.SetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return 0;
    }

    /// <summary>An option whose action runs before the command.</summary>
    private sealed class WaitingOption(TaskCompletionSource hasStarted) : AsynchronousCommandLineAction
    {
        public override bool Terminating => false;

        public override Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default) =>
            WaitAsync("The option started", hasStarted, parseResult, cancellationToken);
    }
}
