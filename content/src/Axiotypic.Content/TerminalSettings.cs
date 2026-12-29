// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Versioning;
using System.Text;

namespace Axiotypic.Content;

/// <summary>What a terminal can show. Without a width and escape sequences, this describes plain text.</summary>
/// <remarks>
/// To write to a terminal through memory, read the settings from the real output with <see cref="For(TextWriter)"/> and give
/// them to the writer.
/// </remarks>
public sealed record TerminalSettings
{
    /// <summary>The target width in terminal columns, or <see langword="null"/> for no limit, which is the default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The width is less than 1.</exception>
    public int? Width
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 1, 1, nameof(value));
            field = value;
        }
    }

    /// <summary>
    /// The encoding of the terminal, or <see langword="null"/> to use the encoding of the output, which is the default.
    /// The writer replaces or escapes characters that either encoding lacks.
    /// </summary>
    public Encoding? Encoding { get; init; }

    /// <summary>
    /// Whether the terminal accepts escape sequences, for bold and underlined text. The default is <see langword="false"/>.
    /// </summary>
    public bool UsesEscapes { get; init; }

    /// <summary>Whether these settings describe a terminal and not plain text.</summary>
    internal bool IsTerminal => Width is not null || UsesEscapes;

    /// <summary>Finds out what an output can show.</summary>
    /// <param name="output">The output.</param>
    /// <returns>
    /// The encoding of the output. If the output is <see cref="Console.Out"/> and shows on a terminal, also the width and
    /// whether the terminal accepts escape sequences.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The width is one column less than the terminal has. Some terminals move to the next line as soon as a line is full, and
    /// the end of the line would then leave a gap.
    /// </para>
    /// <para>
    /// On Windows this turns on escape sequences for the console, and leaves them on. If Windows refuses, or on another system
    /// if the variable <c>TERM</c> is missing, empty or <c>dumb</c>, <see cref="UsesEscapes"/> is <see langword="false"/>.
    /// </para>
    /// </remarks>
    [UnsupportedOSPlatform("browser")]
    public static TerminalSettings For(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return For(output, SystemConsole.Instance);
    }

    internal static TerminalSettings For(TextWriter output, IConsole console)
    {
        var settings = new TerminalSettings { Encoding = output.Encoding };

        // Console.SetOut can put another writer in place of the terminal. One in memory has UTF-16, and a terminal hardly ever does.
        return !ReferenceEquals(output, console.Out)
            || console.IsOutputRedirected
            || output.Encoding.CodePage != console.OutputEncoding.CodePage
                ? settings
                : settings with
                {
                    Width = console.WindowWidth is > 1 and var width ? width - 1 : null,
                    UsesEscapes = console.TryUseEscapes(),
                };
    }
}
