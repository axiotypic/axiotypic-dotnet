// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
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
    /// It stays there, because runs can overlap. What it notes goes to the run, so it has no state of its own.
    /// </remarks>
    public static void Observe(Command command)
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
        }

        foreach (var directive in (command as RootCommand)?.Directives ?? [])
        {
            if (IsNew(directive.Action, out var directivesOwn))
            {
                directive.Action = new ObservedAction(directivesOwn);
            }
        }

        foreach (var subcommand in command.Subcommands)
        {
            Observe(subcommand);
        }
    }

    public override Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default)
    {
        if (parseResult.InvocationConfiguration is not RunConfiguration run)
        {
            return action.InvokeAsync(parseResult, cancellationToken);
        }

        run.Token = cancellationToken;
        // One that is not terminating runs before the command. System.CommandLine handles no signals yet.
        return Terminating ? run.Command = InvokeWhenReadyAsync(run, parseResult) : action.InvokeAsync(parseResult, cancellationToken);
    }

    private async Task<int> InvokeWhenReadyAsync(RunConfiguration run, ParseResult parseResult)
    {
        // It is ready already if an asynchronous option ran before the command. Yielding then still returns this task first.
        await run.HasTask.Task.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        return await action.InvokeAsync(parseResult, run.Token).ConfigureAwait(false);
    }

    private static bool IsNew(CommandLineAction? action, [NotNullWhen(true)] out AsynchronousCommandLineAction? own)
    {
        own = action is ObservedAction ? null : action as AsynchronousCommandLineAction;
        return own is { };
    }
}
