// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Completions;
using System.CommandLine.Invocation;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.CommandLine;

/// <summary>
/// Runs a tool's own action, and notes the token that it got. System.CommandLine keeps that token to itself, and only the
/// token tells a cancellation by the user from any other, such as an HTTP timeout.
/// </summary>
internal sealed class ObservedAction(AsynchronousCommandLineAction action) : AsynchronousCommandLineAction
{
    public override bool Terminating => action.Terminating;

    public override bool ClearsParseErrors => action.ClearsParseErrors;

    /// <summary>Puts this type around each asynchronous action of a command and of everything below it.</summary>
    /// <remarks>
    /// A synchronous action needs a type of its own only if it runs before the command or completes a command line.
    /// It stays there, because runs can overlap. What it notes goes to the run, so it has no state of its own.
    /// </remarks>
    public static void Observe(Command root)
    {
        foreach (var command in CommandTree.All(root))
        {
            ObserveActions(command);
        }
    }

    private static void ObserveActions(Command command)
    {
        if (IsNew(command.Action, out var own))
        {
            command.Action = new ObservedAction(own);
        }

        foreach (var option in command.Options)
        {
            if (IsNew(option.Action, out var optionsOwn))
            {
                option.Action = new ObservedAction(optionsOwn);
            }
            else if (option.Action is SynchronousCommandLineAction { Terminating: false } first and not PrecedingAction)
            {
                option.Action = new PrecedingAction(first);
            }
        }

        if (command is not RootCommand root)
        {
            return;
        }

        foreach (var directive in root.Directives)
        {
            if (IsNew(directive.Action, out var directivesOwn))
            {
                directive.Action = new ObservedAction(directivesOwn);
            }
            else if (directive.Action is SynchronousCommandLineAction { Terminating: false } first and not PrecedingAction)
            {
                directive.Action = new PrecedingAction(first);
            }
            else if (directive is SuggestDirective suggest && suggest.Action is SynchronousCommandLineAction complete && CompletingAction.CanReplace(complete))
            {
                suggest.Action = new CompletingAction(suggest, complete);
            }
        }
    }

    public override Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default)
    {
        if (parseResult.InvocationConfiguration is not RunConfiguration run)
        {
            return action.InvokeAsync(parseResult, cancellationToken);
        }

        if (!Terminating && run.SkipsPrecedingActions)
        {
            return Task.FromResult(0);
        }

        run.Token = cancellationToken;
        var own = InvokeWhenReadyAsync(run, parseResult);
        if (!Terminating)
        {
            return HoldOptionAsync(run, own);
        }

        run.Command = own;
        return HoldCommandAsync(run, own);
    }

    private async Task<int> InvokeWhenReadyAsync(RunConfiguration run, ParseResult parseResult)
    {
        // It is ready already if an asynchronous option ran before this. Yielding then still returns the task first.
        await run.HasTask.Task.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        return await action.InvokeAsync(parseResult, run.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// What System.CommandLine waits for before it goes on to the command. It handles no signals yet, so only the caller can
    /// cancel this. The command must not start after that, and an exception stops it.
    /// </summary>
    private static async Task<int> HoldOptionAsync(RunConfiguration run, Task<int> option)
    {
        await WaitForCancellationAsync(option, run.Token).ConfigureAwait(false);
        if (!await EndsInTimeAsync(option, run).ConfigureAwait(false))
        {
            run.IsOver.SetResult(false);
            throw new OperationCanceledException(run.Token);
        }

        var exitCode = await option.ConfigureAwait(false);
        run.Token.ThrowIfCancellationRequested();
        return exitCode;
    }

    /// <summary>What System.CommandLine waits for while the command runs. It handles signals until this ends.</summary>
    private static async Task<int> HoldCommandAsync(RunConfiguration run, Task<int> command)
    {
        await WaitForCancellationAsync(command, run.Token).ConfigureAwait(false);
        run.HasSignal = run.Token.IsCancellationRequested && !run.CallerToken.IsCancellationRequested;
        var endedInTime = await EndsInTimeAsync(command, run).ConfigureAwait(false);
        run.IsOver.SetResult(endedInTime);
        if (run.HasSignal)
        {
            // The process is about to end with the command's code. Another signal must not end it first with one of its own,
            // which would happen if System.CommandLine let go of signals here.
            await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None).ConfigureAwait(false);
        }

        // Nothing reads the 0. The run has its own code for a command that did not end in time.
        return endedInTime ? await command.ConfigureAwait(false) : 0;
    }

    /// <summary>Waits until an action has ended or is canceled.</summary>
    /// <remarks>
    /// It waits for the token's handle, which is set before the token runs its callbacks. They run one after another, so a
    /// callback here would wait for those of the action, and one of them can block.
    /// </remarks>
    private static async Task WaitForCancellationAsync(Task action, CancellationToken cancellationToken)
    {
        var isCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = ThreadPool.RegisterWaitForSingleObject(
            cancellationToken.WaitHandle, (_, _) => isCanceled.SetResult(), state: null, Timeout.Infinite, executeOnlyOnce: true);
        await Task.WhenAny(action, isCanceled.Task).ConfigureAwait(false);
        wait.Unregister(null);
    }

    private static async Task<bool> EndsInTimeAsync(Task action, RunConfiguration run)
    {
        if (action.IsCompleted)
        {
            return true;
        }

        // Decide which ends first even while writing the notice. Neither the delay nor the write extends the limit.
        var timeout = run.CancellationTimeout;
        var end = WaitForEndAsync(action, run);
        run.StopProgress(finished: true);
        var delay = TimeSpan.FromSeconds(1);
        if (timeout == Timeout.InfiniteTimeSpan || timeout > delay)
        {
            await ((Task)end).WaitAsync(delay, run.Clock, CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (!end.IsCompleted && !action.IsCompleted)
            {
                // A caller's writer can reject a write. The notice must never prevent the signal to IsOver.
                await CommandLineRunner.WriteErrorAsync(run.Error, Canceling(timeout))
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        return await end.ConfigureAwait(false);
    }

    private static async Task<bool> WaitForEndAsync(Task action, RunConfiguration run)
    {
        using var timer = new CancellationTokenSource();
        var deadline = Task.Delay(run.CancellationTimeout, run.Clock, timer.Token);
        var first = await Task.WhenAny(action, deadline).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
        return first == action;
    }

    private static string Canceling(TimeSpan timeout)
    {
        if (timeout == Timeout.InfiniteTimeSpan)
        {
            return "Canceling. Waiting for the command to stop.";
        }

        var duration = timeout.Ticks % TimeSpan.TicksPerMinute == 0
            ? timeout == TimeSpan.FromMinutes(1) ? "1 minute" : FormattableString.Invariant($"{timeout.TotalMinutes} minutes")
            : FormattableString.Invariant($"{timeout.TotalSeconds:0.#######} seconds");
        return $"Canceling. Waiting up to {duration} for the command to stop.";
    }

    private static bool IsNew(CommandLineAction? action, [NotNullWhen(true)] out AsynchronousCommandLineAction? own)
    {
        own = action is ObservedAction ? null : action as AsynchronousCommandLineAction;
        return own is { };
    }
}
