// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;

namespace Axiotypic.Processes;

/// <summary>A program to run, with its arguments and everything else that a run needs.</summary>
/// <remarks>One command can run many times, and at the same time.</remarks>
public sealed class ProcessCommand
{
    // The longest delay that a CancellationTokenSource takes.
    private static readonly TimeSpan s_longestTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>Initializes a command.</summary>
    /// <param name="program">A name to look for in <c>PATH</c>, or a full path.</param>
    /// <param name="arguments">The command copies the arguments. The runner passes them without a shell.</param>
    /// <exception cref="ArgumentException"><paramref name="program"/> is blank or a relative path, an argument is null,
    /// or the program or an argument contains a null character.</exception>
    public ProcessCommand(string program, IEnumerable<string>? arguments = null)
    {
        ProgramPath.Check(program, nameof(program));
        IReadOnlyList<string> all = [.. arguments ?? []];
        for (var i = 0; i < all.Count; i++)
        {
            // The message leaves out the argument, which can be a secret.
            if (all[i] is not { } argument || argument.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException($"Argument {i} of '{program}' is null or has a null character.", nameof(arguments));
            }
        }

        Program = program;
        Arguments = all;
    }

    /// <summary>The name to look for in <c>PATH</c>, or the full path.</summary>
    public string Program { get; }

    /// <summary>The arguments.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>The directory to run in, or <see langword="null"/> for this program's current directory.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// The environment variables to add or replace for this run. A <see langword="null"/> value removes the variable. The
    /// program gets every other variable that this one has.
    /// </summary>
    /// <remarks>
    /// The command copies the dictionary. The runner uses its own <c>PATH</c> to find <see cref="Program"/>. A
    /// <c>PATH</c> here applies only to the program it starts. On Windows, if names differ only in case, the last
    /// entry supplies the value.
    /// </remarks>
    /// <exception cref="ArgumentException">A name is null, empty or contains <c>=</c>, or a name or value
    /// contains a null character.</exception>
    public IReadOnlyDictionary<string, string?> Environment
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            // Copy each entry as we check it. A second pass could read different values.
            var copy = ImmutableDictionary.CreateBuilder<string, string?>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var (name, text) in value)
            {
                if (string.IsNullOrEmpty(name) || name.AsSpan().ContainsAny('=', '\0') || text?.Contains('\0', StringComparison.Ordinal) is true)
                {
                    // Even the name can hold a secret if the caller passed NAME=value.
                    throw new ArgumentException($"Environment variable {copy.Count} has an invalid name or value.", nameof(value));
                }

                copy[name] = text;
            }

            field = copy.ToImmutable();
        }
    } = ImmutableDictionary<string, string?>.Empty;

    /// <summary>
    /// The text that the program reads as its standard input. Without one, the input ends at once, so that a program that
    /// asks a question stops instead of waiting for an answer.
    /// </summary>
    public string? Input { get; init; }

    /// <summary>The encoding of the program's input and output. The default is UTF-8.</summary>
    /// <remarks>
    /// The command keeps this instance. Leave it unchanged while using the command or its results.
    /// Some Windows programs use <see cref="Console.OutputEncoding"/>. When reading lines, .NET can switch encodings
    /// if a stream starts with a byte order mark. <see cref="IProcessRunner.RunForBytesAsync"/> preserves the bytes.
    /// </remarks>
    public Encoding Encoding
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = Encoding.UTF8;

    /// <summary>
    /// Removes secrets from a line. It gets each line first, and only what it returns is kept or passed on, to
    /// <see cref="OnLine"/>, to <see cref="OnLineAsync"/> or to the function of
    /// <see cref="IProcessRunner.RunForEachLineAsync"/>.
    /// </summary>
    /// <remarks>
    /// <para>A secret that has a line break reaches it in pieces. Remove each line of such a secret.</para>
    /// <para>
    /// As with <see cref="OnLine"/>, an exception during the run stops the program. The callback can outlive the run
    /// if <see cref="StopTimeout"/> expires.
    /// </para>
    /// </remarks>
    public Func<string, string>? Redact { get; init; }

    /// <summary>
    /// Gets each line as it arrives. It is synchronous, so do not set it to an <see langword="async"/> lambda. Use
    /// <see cref="OnLineAsync"/> for that. Calls within a run take turns. Calls from different runs can overlap.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An <see langword="async"/> lambda here compiles, but it returns as soon as it has to wait. The run does not wait for the
    /// rest, so calls can overlap and go on after the run. The run cannot catch an exception from the rest either, and such an
    /// exception can end your own program.
    /// </para>
    /// <para>
    /// Only <see cref="IProcessRunner.RunAsync"/> uses this, and it also keeps every line. To deal with each line without
    /// keeping it, use <see cref="IProcessRunner.RunForEachLineAsync"/>. A command cannot have both this and
    /// <see cref="OnLineAsync"/>.
    /// </para>
    /// <para>
    /// If it throws during the run, the runner stops the program and rethrows the exception. If the stop is incomplete,
    /// the runner throws a <see cref="ProcessStopException"/> with that exception inside it. The callback can outlive
    /// the run if <see cref="StopTimeout"/> expires. The runner cannot report an exception thrown after it returns.
    /// </para>
    /// <para>
    /// It can miss lines that the program has already written if either stream cannot be read, for example because
    /// <see cref="Encoding"/> throws for bytes that are not valid text.
    /// </para>
    /// </remarks>
    public Action<ProcessOutputLine>? OnLine { get; init; }

    /// <summary>
    /// Gets each line as it arrives, and a token that says when to give up. The run waits for each call to finish before it
    /// makes the next, whichever stream the line is from. Calls from different runs can overlap.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only <see cref="IProcessRunner.RunAsync"/> uses this, and it also keeps every line. It keeps a line, without what
    /// <see cref="Redact"/> removes, before it passes the line on. To deal with each line without keeping it, use
    /// <see cref="IProcessRunner.RunForEachLineAsync"/>. A command cannot have both this and <see cref="OnLine"/>.
    /// </para>
    /// <para>
    /// If the function is slow, the run stops reading, and the program has to wait once the operating system holds no more of
    /// its output. That time counts toward <see cref="Timeout"/>. If the delegate combines several functions, the run calls each
    /// in order and waits for it before it calls the next.
    /// </para>
    /// <para>
    /// A function that returns has dealt with its line. If it gives up on a line, let the
    /// <see cref="OperationCanceledException"/> reach the run. Otherwise the run cannot tell that the last line was missed.
    /// </para>
    /// <para>
    /// After a timeout or a cancellation, the function still gets lines until <see cref="GracePeriod"/> is over, or until
    /// <see cref="StopTimeout"/> after the program was stopped if that is sooner. The token that it got is then canceled, and
    /// it gets no more. The run still keeps what is left of the output. If the function then throws an
    /// <see cref="OperationCanceledException"/>, or throws one with the token of the run before that, it has given up, and the
    /// run ends as it would without the function. If it missed a line, or did not finish one,
    /// <see cref="ProcessResult.IsOutputIncomplete"/> is <see langword="true"/>. If the other stream cannot be read, the token is
    /// canceled at once. A run that ends by itself does not cancel it.
    /// </para>
    /// <para>
    /// If the function throws anything else during the run, before or after it has waited, the runner stops the program and
    /// rethrows the exception. This includes an <see cref="OperationCanceledException"/> with a token that combines the token of
    /// the run with another, because the run cannot tell why that one was canceled. If the stop is incomplete, the runner
    /// throws a <see cref="ProcessStopException"/> with that exception inside it.
    /// </para>
    /// <para>
    /// A function that is still busy <see cref="StopTimeout"/> after its token was canceled can outlive the run. It gets no
    /// other line, and the runner cannot report an exception that it throws after that.
    /// </para>
    /// </remarks>
    public Func<ProcessOutputLine, CancellationToken, ValueTask>? OnLineAsync { get; init; }

    /// <summary>
    /// How long to wait after startup, including the wait for other programs that hold the output open. The default is
    /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>. Stopping the program can take additional time.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A finite timeout is not positive or exceeds 4,294,967,294 milliseconds.</exception>
    public TimeSpan Timeout
    {
        get;
        init
        {
            if (value != System.Threading.Timeout.InfiniteTimeSpan)
            {
                CheckTimeout(value);
            }

            field = value;
        }
    } = System.Threading.Timeout.InfiniteTimeSpan;

    /// <summary>
    /// How long the program has to end by itself when the run has to stop it. The run asks it to end first, and kills it only
    /// after this time. The default is 3 seconds. <see cref="TimeSpan.Zero"/> kills it at once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The program can use the time to remove a lock file, for example. On Linux and macOS it gets SIGTERM, and so does what
    /// it started. If the user pressed Ctrl+C in the terminal no longer ago than this time, that has already asked them. They
    /// then get no second signal.
    /// </para>
    /// <para>
    /// Some programs cannot be asked, and are killed at once. On Windows that is each one whose output is captured. In the
    /// terminal on Windows and macOS it is each one if the user did not press Ctrl+C. On Linux it is one whose child processes
    /// this program could not find or may not signal.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, or is longer than about 49.7 days.</exception>
    public TimeSpan GracePeriod
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, s_longestTimeout);
            field = value;
        }
    } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long to wait, once the program and everything that it started have been killed, for them to end. The default is 10
    /// seconds.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive, or is longer than about 49.7 days.</exception>
    public TimeSpan StopTimeout
    {
        get;
        init
        {
            CheckTimeout(value);
            field = value;
        }
    } = TimeSpan.FromSeconds(10);

    /// <summary>The program, without its arguments, which can hold a secret.</summary>
    /// <returns><see cref="Program"/>.</returns>
    public override string ToString() => Program;

    internal void RequireNoLineFunctions()
    {
        if (Redact is { } || OnLine is { } || OnLineAsync is { })
        {
            // Ignoring Redact would let a secret through.
            throw new ArgumentException($"{nameof(Redact)}, {nameof(OnLine)} and {nameof(OnLineAsync)} work on lines. Only {nameof(IProcessRunner.RunAsync)} and {nameof(IProcessRunner.RunForEachLineAsync)} read lines.", "command");
        }
    }

    internal void RequireNoOnLine()
    {
        if (OnLine is { } || OnLineAsync is { })
        {
            throw new ArgumentException($"{nameof(IProcessRunner.RunForEachLineAsync)} passes each line to its own function, so the command cannot have an {nameof(OnLine)} or an {nameof(OnLineAsync)}.", "command");
        }
    }

    internal void RequireOneLineFunction()
    {
        if (OnLine is { } && OnLineAsync is { })
        {
            throw new ArgumentException($"The command has both an {nameof(OnLine)} and an {nameof(OnLineAsync)}. Set only one of them.", "command");
        }
    }

    private static void CheckTimeout(TimeSpan value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, s_longestTimeout);
    }
}
