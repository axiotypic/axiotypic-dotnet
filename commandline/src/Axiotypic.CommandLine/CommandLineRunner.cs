// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Runs the command lines of one tool, and ends each with an exit code that the tool chose.</summary>
/// <remarks>
/// <para>
/// A command returns its own exit code. This type returns one only when the command cannot: for a command line that is
/// wrong, a failure and a cancellation. It writes the reason to standard error.
/// </para>
/// <para>
/// The runner escapes control characters in diagnostics but keeps line breaks and tabs. A closed error writer or an I/O
/// error while reporting a problem leaves the exit code unchanged.
/// </para>
/// <para>
/// After a cancellation, an error writer that blocks cannot hold up the result. The last message has one second to be
/// written once the command has ended or <see cref="CancellationTimeout"/> has passed. The run then returns without it and
/// starts no other write. The second begins when the runner's thread for its messages runs, so a busy computer does not
/// lose the message. A write that the writer has already begun cannot be stopped, so it can still end after the run.
/// Without a cancellation the run waits for the writer.
/// </para>
/// <para>
/// Ctrl+C and a termination signal cancel the token of a command that has one. They end the process at once if the
/// command's action is synchronous, because such an action gets no token, and while an option's action runs before the
/// command, because System.CommandLine does not handle signals yet.
/// </para>
/// <para>
/// After a signal the process has to end when the run does. The run goes on handling signals, so that another one cannot
/// change the exit code, and on Windows a further run would wait for it.
/// </para>
/// <para>
/// A command writes to <see cref="InvocationConfiguration.Output"/> and <see cref="InvocationConfiguration.Error"/> of
/// <see cref="ParseResult.InvocationConfiguration"/>, and not to <see cref="Console"/>. A test can then read what it wrote.
/// </para>
/// </remarks>
public sealed class CommandLineRunner
{
    private readonly RootCommand _root;

    /// <summary>Initializes a runner for a tool.</summary>
    /// <param name="root">The tool's commands.</param>
    public CommandLineRunner(RootCommand root)
    {
        ArgumentNullException.ThrowIfNull(root);
        _root = root;
    }

    /// <summary>The exit code for a command line that is wrong. No command runs then.</summary>
    public required int ParseErrorExitCode { get; init; }

    /// <summary>The exit code when a command throws an exception.</summary>
    public required int FailureExitCode { get; init; }

    /// <summary>The exit code when the user, or the caller's token, canceled a command that had not started or not ended.</summary>
    public required int CancellationExitCode { get; init; }

    /// <summary>
    /// Whether the message of an exception is all that a user needs. For any other exception, its type is shown too. The
    /// default expects none.
    /// </summary>
    /// <remarks>
    /// A <see cref="ConfirmationRequiredException"/> is always expected, so this does not get one.
    /// After a cancellation this gets the <see cref="OperationCanceledException"/> too. If it is expected, its message is
    /// shown in place of "Canceled." If this function throws, its exception reaches the caller of <see cref="RunAsync(IReadOnlyList{string})"/>.
    /// </remarks>
    public Func<Exception, bool> IsExpected
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = _ => false;

    /// <summary>
    /// Whether to show the whole of an exception that was not expected, with its stack trace. It can read an option of
    /// the tool. The default never does. If this function throws, its exception reaches the caller.
    /// </summary>
    public Func<ParseResult, bool> ShowsStackTrace
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = _ => false;

    /// <summary>
    /// How long an asynchronous action has to end after cancellation. The run then stops waiting. The default is 15 seconds.
    /// <see cref="Timeout.InfiniteTimeSpan"/> sets no limit.
    /// </summary>
    /// <remarks>
    /// The run can take up to a second more, if the error writer blocks its last message.
    /// If a command runs other programs, give it longer than they have to end. Otherwise it cannot say which of them is
    /// still running.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value exceeds <see cref="int.MaxValue"/> milliseconds or is
    /// negative and differs from <see cref="Timeout.InfiniteTimeSpan"/>.</exception>
    public TimeSpan CancellationTimeout
    {
        get;
        init
        {
            if (value != Timeout.InfiniteTimeSpan)
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(value, TimeSpan.FromMilliseconds(int.MaxValue));
            }

            field = value;
        }
    } = TimeSpan.FromSeconds(15);

    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>Starts the thread that writes the runner's own messages after a cancellation.</summary>
    internal Action<Thread> StartThread { get; init; } = static thread => thread.UnsafeStart();

    /// <summary>
    /// Whether an argument such as <c>@file</c> stands for the arguments in that file. The default is
    /// <see langword="false"/>, so an argument that starts with <c>@</c> stays as it is.
    /// </summary>
    public bool AllowsResponseFiles { get; init; }

    /// <summary>Runs a command line, and writes to the console.</summary>
    /// <param name="args">The arguments, as <c>Main</c> gets them.</param>
    /// <returns>The exit code.</returns>
    public Task<int> RunAsync(IReadOnlyList<string> args) => RunAsync(args, Console.Out, Console.Error);

    /// <summary>Runs a command line that the caller can cancel, and writes to the console.</summary>
    /// <remarks>
    /// <see cref="CancellationExitCode"/> says how the tool itself ended. It says nothing of another program that the command
    /// was running. If the command runs it with the package Axiotypic.Processes and passes its token on, the command gets a
    /// <c>ProcessCanceledException</c> once that program had to be stopped. The exception has the token and the output so far.
    /// The command can catch it to read them. If it does not, this method treats it as any other cancellation.
    /// </remarks>
    /// <param name="args">The arguments, as <c>Main</c> gets them.</param>
    /// <param name="cancellationToken">
    /// Cancels the command, as Ctrl+C does. It also cancels an asynchronous action of an option that runs before the command.
    /// The command does not start if the token is canceled before the run, while the arguments are read or during such an
    /// action. If it is canceled before the run, the arguments are not read either.
    /// </param>
    /// <returns>The exit code.</returns>
    public Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken) =>
        RunAsync(args, Console.Out, Console.Error, cancellationToken);

    /// <summary>Runs a command line, and writes to the writers that it is given.</summary>
    /// <param name="args">The arguments, as <c>Main</c> gets them.</param>
    /// <param name="output">Gets what the command writes as its output.</param>
    /// <param name="error">Gets the errors.</param>
    /// <param name="cancellationToken">
    /// Cancels the command, as Ctrl+C does. It also cancels an asynchronous action of an option that runs before the command.
    /// The command does not start if the token is canceled before the run, while the arguments are read or during such an
    /// action. If it is canceled before the run, the arguments are not read either.
    /// </param>
    /// <returns>The exit code.</returns>
    public Task<int> RunAsync(IReadOnlyList<string> args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default) =>
        RunCoreAsync(args, null, output, error, cancellationToken);

    /// <summary>Runs a command line with a reader that answers its questions, and writes to the writers that it is given.</summary>
    /// <remarks>
    /// <para>
    /// The reader tells <see cref="Confirmation"/> that someone can answer. It then asks, whatever the writers are and even
    /// if the console is redirected. Each question takes one line, and the end of the input means no. A test can pass a
    /// <see cref="StringReader"/>. <see cref="Console.In"/> is the exception: the command asks only if standard input and
    /// standard error are both a terminal, as without a reader. Set <see cref="Console.InputEncoding"/> before you get that
    /// reader, because setting it makes .NET replace <see cref="Console.In"/>.
    /// </para>
    /// <para>
    /// The runner does not dispose the reader. After a cancellation a read can still be in progress when the run returns. Do
    /// not use the reader again then.
    /// </para>
    /// </remarks>
    /// <param name="args">The arguments, as <c>Main</c> gets them.</param>
    /// <param name="input">Gives the user's answers. A command that reads <see cref="Console.In"/> itself does not get it.</param>
    /// <param name="output">Gets what the command writes as its output.</param>
    /// <param name="error">Gets the errors and the questions.</param>
    /// <param name="cancellationToken">
    /// Cancels the command, as Ctrl+C does. It also cancels an asynchronous action of an option that runs before the command.
    /// The command does not start if the token is canceled before the run, while the arguments are read or during such an
    /// action. If it is canceled before the run, the arguments are not read either.
    /// </param>
    /// <returns>The exit code.</returns>
#pragma warning disable RS0026 // The required reader comes before the writers, so no call without it can select this one.
    public async Task<int> RunAsync(IReadOnlyList<string> args, TextReader input, TextWriter output, TextWriter error,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(input);
        // A host that passes on Console.In has not said that anyone is there, so a pipe must not give consent. Decide before
        // any code of the command runs, because Console.In is another reader once the command sets Console.InputEncoding.
        var answers = ReferenceEquals(input, Console.In) ? null : input;
        return await RunCoreAsync(args, answers, output, error, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> RunCoreAsync(IReadOnlyList<string> args, TextReader? input, TextWriter output, TextWriter error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        // The action can still be writing when the runner reports a cancellation.
        var errors = TextWriter.Synchronized(error);
        var run = new RunConfiguration
        {
            Output = ReferenceEquals(output, error) ? errors : output,
            RawError = errors,
            Input = input,
            EnableDefaultExceptionHandler = false,
            // It then handles signals. The time limit is the one below, so that System.CommandLine never gives a code of its own.
            ProcessTerminationTimeout = Timeout.InfiniteTimeSpan,
            CancellationTimeout = CancellationTimeout,
            Clock = Clock,
            StartThread = StartThread,
            CallerToken = cancellationToken,
        };
        ParseResult? parsed = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObservedAction.Observe(_root);
            var configuration = new ParserConfiguration();
            if (!AllowsResponseFiles)
            {
                configuration.ResponseFileTokenReplacer = null;
            }

            var (result, validatorFailed) = CommandTree.Parse(_root, args, configuration);
            if (result.Errors.Count > 0)
            {
                await WriteErrorAsync(errors, string.Join(Environment.NewLine, result.Errors.Select(problem => problem.Message))).ConfigureAwait(false);
                if (Suggestions(result) is { Length: > 0 } suggestions)
                {
                    await WriteErrorAsync(errors, suggestions).ConfigureAwait(false);
                }

                return ParseErrorExitCode;
            }

            parsed = result;
            run.SkipsPrecedingActions = validatorFailed;
            // A validator can take time, and the caller can cancel meanwhile.
            cancellationToken.ThrowIfCancellationRequested();
            var invocation = run.InvokeAsync(parsed);
            run.HasTask.SetResult();
            await Task.WhenAny(invocation, run.IsOver.Task).ConfigureAwait(false);
            if (run.Command is null && !run.IsOver.Task.IsCompleted)
            {
                // The command is synchronous, or an option ended the run before it.
                return await invocation.ConfigureAwait(false);
            }

            // System.CommandLine does not wait for the command if a signal came just as it started.
            if (await run.IsOver.Task.ConfigureAwait(false))
            {
                return await (run.HasSignal ? run.Command! : invocation).ConfigureAwait(false);
            }

            await run.EndAsync("Canceled before the command had ended.").ConfigureAwait(false);
            return CancellationExitCode;
        }
        catch (OperationCanceledException exception) when (run.Token.IsCancellationRequested || cancellationToken.IsCancellationRequested)
        {
            run.RequestStop();
            await run.EndAsync(IsExpected(exception) ? exception.Message : "Canceled.").ConfigureAwait(false);
            return CancellationExitCode;
        }
#pragma warning disable CA1031 // The process boundary: whatever escaped, the run failed.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            run.RequestStop();
            var message = exception is ConfirmationRequiredException || IsExpected(exception) ? exception.Message
                : $"{_root.HelpName ?? _root.Name} failed: {(parsed is { } && ShowsStackTrace(parsed) ? exception : $"{exception.GetType().Name}: {exception.Message}")}";
            await run.EndAsync(message).ConfigureAwait(false);
            return FailureExitCode;
        }
        finally
        {
            await run.EndAsync().ConfigureAwait(false);
        }
    }

    private static string Suggestions(ParseResult result)
    {
        if (result.Action is not ParseErrorAction action)
        {
            return "";
        }

        // System.CommandLine sends suggestions to standard output and writes a blank line even without a match.
        // Invoke just the error action so that no option or command runs. WriteErrorAsync escapes the names.
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        result.InvocationConfiguration.Output = output;
        result.InvocationConfiguration.Error = TextWriter.Null;
        action.ShowHelp = false;
        action.ShowTypoCorrections = true;
        action.Invoke(result);
        return output.ToString().TrimEnd('\r', '\n');
    }

    private static async Task WriteErrorAsync(TextWriter error, string message)
    {
        try
        {
            await error.WriteLineAsync(DisplayText.Message(error.Encoding, message)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // There is nowhere left to say so, and the exit code still tells the caller.
        }
    }
}
