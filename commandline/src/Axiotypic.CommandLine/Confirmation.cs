// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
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
    /// <param name="allowNonInteractive">Whether to proceed if the option is absent and input or error is redirected.</param>
    /// <param name="cancellationToken">Stops waiting for the answer. By default the runner's token applies.</param>
    /// <remarks>
    /// The question goes to standard error. Only y and yes, ignoring case, mean yes. Cancellation stops the wait,
    /// but the console may still be reading the line. End the command after cancellation.
    /// </remarks>
    /// <exception cref="ConfirmationRequiredException">The command needs consent and cannot ask for it.</exception>
    public static Task<bool> AskAsync(ParseResult parsed, string question, Option<bool> yes, bool allowNonInteractive = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(yes);
        var error = (parsed.InvocationConfiguration as RunConfiguration)?.RawError ?? parsed.InvocationConfiguration.Error;
        return AskAsync(parsed, question, yes, allowNonInteractive, Console.IsInputRedirected,
            Console.IsErrorRedirected || !ReferenceEquals(error, Console.Error), null, cancellationToken);
    }

    internal static Task<bool> AskAsync(ParseResult parsed, string question, Option<bool> yes, bool allowNonInteractive,
        bool inputRedirected, bool errorRedirected, TextReader? input, CancellationToken cancellationToken)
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

        if (inputRedirected || errorRedirected)
        {
            return allowNonInteractive ? Task.FromResult(true)
                : throw new ConfirmationRequiredException($"Cannot ask for confirmation without a terminal. Pass {yes.Name} to proceed.");
        }

        run?.StopProgress();
        return ReadAnswerAsync(question, input ?? Console.In, invocation.Error, cancellationToken);
    }

    private static async Task<bool> ReadAnswerAsync(string question, TextReader input, TextWriter error,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prompt = DisplayText.In(error.Encoding, DisplayText.Escape(question));
        await error.WriteAsync($"{prompt} [y/N] ".AsMemory(), cancellationToken).ConfigureAwait(false);
        await error.FlushAsync(cancellationToken).ConfigureAwait(false);

        // Console.In can block the calling thread even in ReadLineAsync. Let Ctrl+C end the wait immediately.
        var read = Task.Factory.StartNew(input.ReadLine, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var answer = await read.WaitAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
    }
}
