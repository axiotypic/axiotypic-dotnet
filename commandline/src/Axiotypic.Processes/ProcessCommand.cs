// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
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
    /// <param name="arguments">The arguments. Each reaches the program unchanged, and no shell reads them.</param>
    /// <exception cref="ArgumentException"><paramref name="program"/> is empty or a relative path, or an argument has a
    /// null character, which would end it early.</exception>
    public ProcessCommand(string program, IEnumerable<string>? arguments = null)
    {
        ProgramPath.Check(program, nameof(program));
        string[] all = [.. arguments ?? []];
        for (var i = 0; i < all.Length; i++)
        {
            // The message leaves out the argument, which can be a secret.
            if (all[i] is not { } argument || argument.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException($"Argument {i} of '{program}' is null or has a null character.", nameof(arguments));
            }
        }

        Program = program;
        Arguments = Array.AsReadOnly(all);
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
    /// <remarks>A <c>PATH</c> here is for the program to use. <see cref="Program"/> is found in this program's own.</remarks>
    /// <exception cref="ArgumentException">A name is empty, or a name or value has a character that would change what it
    /// means.</exception>
    public IReadOnlyDictionary<string, string?> Environment
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            foreach (var (name, text) in value)
            {
                if (name.Length is 0 || name.AsSpan().ContainsAny('=', '\0') || text?.Contains('\0', StringComparison.Ordinal) is true)
                {
                    throw new ArgumentException($"The environment variable '{name}' has a name or a value that is not valid.", nameof(value));
                }
            }

            field = new ReadOnlyDictionary<string, string?>(value.ToDictionary(StringComparer.Ordinal));
        }
    } = ReadOnlyDictionary<string, string?>.Empty;

    /// <summary>
    /// The text that the program reads as its standard input. Without one, the input ends at once, so that a program that
    /// asks a question stops instead of waiting for an answer.
    /// </summary>
    public string? Input { get; init; }

    /// <summary>The encoding of the program's input and output. The default is UTF-8.</summary>
    /// <remarks>Some Windows programs write in the console's code page. For those, use <see cref="Console.OutputEncoding"/>.</remarks>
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
    /// Removes secrets from a line. It gets each line first, and only what it returns is kept or passed to
    /// <see cref="OnLine"/>.
    /// </summary>
    /// <remarks>
    /// <para>A secret that has a line break reaches it in pieces. Remove each line of such a secret.</para>
    /// <para>
    /// If it throws, the program is stopped and the run throws the same exception. If something could not be stopped, the run
    /// throws a <see cref="ProcessStopException"/> with that exception inside it.
    /// </para>
    /// </remarks>
    public Func<string, string>? Redact { get; init; }

    /// <summary>Gets each line as it arrives. The program waits if this takes long, and no two calls overlap.</summary>
    /// <remarks>
    /// <para>
    /// If it throws, the program is stopped and the run throws the same exception. If something could not be stopped, the run
    /// throws a <see cref="ProcessStopException"/> with that exception inside it.
    /// </para>
    /// <para>
    /// It can miss lines that the program has already written if either stream cannot be read, for example because
    /// <see cref="Encoding"/> throws for bytes that are not valid text.
    /// </para>
    /// </remarks>
    public Action<ProcessOutputLine>? OnLine { get; init; }

    /// <summary>
    /// How long the run can take, which includes the wait for something that the program left behind and that holds its output
    /// open. The default is <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive, or is longer than about 49.7 days.</exception>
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
        if (Redact is { } || OnLine is { })
        {
            // Ignoring Redact would let a secret through.
            throw new ArgumentException($"{nameof(Redact)} and {nameof(OnLine)} work on lines. Only {nameof(IProcessRunner.RunAsync)} reads lines.", "command");
        }
    }

    private static void CheckTimeout(TimeSpan value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, s_longestTimeout);
    }
}
