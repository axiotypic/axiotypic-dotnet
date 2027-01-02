// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Runtime.CompilerServices;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Asks for confirmation before a command changes something.</summary>
public static class Confirmation
{
    /// <summary>Returns whether the user agreed to the action in <paramref name="question"/>.</summary>
    /// <param name="parsed">The command line of the running command.</param>
    /// <param name="question">The question, including the name of anything that the action will change.</param>
    /// <param name="yes">
    /// The command's option, such as <c>--yes</c>. An explicit value answers the question. Its default is ignored.
    /// </param>
    /// <param name="allowNonInteractive">
    /// Whether to proceed if the option is absent and the command cannot ask. <see langword="false"/> means
    /// <see cref="NonInteractiveConfirmationHandling.RequireExplicitYes"/> and <see langword="true"/> means
    /// <see cref="NonInteractiveConfirmationHandling.AssumeYes"/>. The other overload takes these by name.
    /// </param>
    /// <param name="cancellationToken">Stops waiting for the answer. By default the runner's token applies.</param>
    /// <remarks><inheritdoc cref="AskAsync(ParseResult, string, Option{bool}, NonInteractiveConfirmationHandling, CancellationToken)" path="/remarks/node()"/></remarks>
    /// <exception cref="ConfirmationRequiredException">The command needs consent and cannot ask for it.</exception>
    public static Task<bool> AskAsync(ParseResult parsed, string question, Option<bool> yes, bool allowNonInteractive = false,
        CancellationToken cancellationToken = default) =>
        AskAsync(parsed, question, yes,
            allowNonInteractive ? NonInteractiveConfirmationHandling.AssumeYes : NonInteractiveConfirmationHandling.RequireExplicitYes, cancellationToken);

    /// <summary>
    /// Returns whether the user agreed to the action in <paramref name="question"/>, with a choice of what happens when the
    /// command cannot ask.
    /// </summary>
    /// <param name="parsed">The command line of the running command.</param>
    /// <param name="question">The question, including the name of anything that the action will change.</param>
    /// <param name="yes">
    /// The command's option, such as <c>--yes</c>. An explicit value answers the question. Its default is ignored.
    /// </param>
    /// <param name="nonInteractive">What to do if the option is absent and the command cannot ask.</param>
    /// <param name="cancellationToken">Stops waiting for the answer. By default the runner's token applies.</param>
    /// <remarks>
    /// <para>
    /// The command can ask if the host gave the runner a reader for the answers, or if standard input and standard error
    /// are both a terminal. An error writer other than <see cref="Console.Error"/> counts as redirected.
    /// </para>
    /// <para>
    /// The question goes to standard error. Only y and yes, ignoring case, mean yes. Cancellation stops the wait,
    /// but a read can still be in progress. End the command after cancellation.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nonInteractive"/> is not a named value.</exception>
    /// <exception cref="ConfirmationRequiredException">
    /// The command cannot ask, and <paramref name="nonInteractive"/> is <see cref="NonInteractiveConfirmationHandling.RequireExplicitYes"/>.
    /// </exception>
#pragma warning disable RS0026 // The required choice separates the overloads. No call without it can select this one.
    [OverloadResolutionPriority(-1)] // A bare `default` in fourth place still means the Boolean, as before.
    public static Task<bool> AskAsync(ParseResult parsed, string question, Option<bool> yes, NonInteractiveConfirmationHandling nonInteractive,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(parsed);
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(yes);
        if (!Enum.IsDefined(nonInteractive))
        {
            throw new ArgumentOutOfRangeException(nameof(nonInteractive), nonInteractive, "Choose a named value.");
        }

        var error = (parsed.InvocationConfiguration as RunConfiguration)?.RawError ?? parsed.InvocationConfiguration.Error;
        return AskAsync(parsed, question, yes, nonInteractive, Console.IsInputRedirected,
            Console.IsErrorRedirected || !ReferenceEquals(error, Console.Error), null, cancellationToken);
    }

    /// <summary>Asks with a console that a test describes. A reader that the host gave the runner comes before it.</summary>
    internal static Task<bool> AskAsync(ParseResult parsed, string question, Option<bool> yes, NonInteractiveConfirmationHandling nonInteractive,
        bool inputRedirected, bool errorRedirected, TextReader? console, CancellationToken cancellationToken)
    {
        var invocation = parsed.InvocationConfiguration;
        var run = invocation as RunConfiguration;
        if (!cancellationToken.CanBeCanceled && run is not null)
        {
            cancellationToken = run.Token;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (parsed.GetResult(yes) is { Implicit: false })
        {
            return Task.FromResult(parsed.GetValue(yes));
        }

        if (run?.Input is null && (inputRedirected || errorRedirected))
        {
            return nonInteractive switch
            {
                NonInteractiveConfirmationHandling.AssumeYes => Task.FromResult(true),
                NonInteractiveConfirmationHandling.Decline => Task.FromResult(false),
                _ => throw new ConfirmationRequiredException($"Cannot ask for confirmation without a terminal. Pass {yes.Name} to proceed."),
            };
        }

        run?.StopProgress();
        return ReadAnswerAsync(question, run?.Input ?? console ?? Console.In, invocation.Error, cancellationToken);
    }

    private static async Task<bool> ReadAnswerAsync(string question, TextReader input, TextWriter error,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prompt = DisplayText.In(error.Encoding, DisplayText.Escape(question));
        await error.WriteAsync($"{prompt} [y/N] ".AsMemory(), cancellationToken).ConfigureAwait(false);
        await error.FlushAsync(cancellationToken).ConfigureAwait(false);

        // Console.In can block the calling thread even in ReadLineAsync. Let Ctrl+C end the wait immediately.
        // A host's reader can override either method, because the base ReadLineAsync calls ReadLine.
        var read = Task.Factory.StartNew(() => input.ReadLineAsync(cancellationToken).AsTask(), cancellationToken,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        var answer = await read.WaitAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
    }
}
