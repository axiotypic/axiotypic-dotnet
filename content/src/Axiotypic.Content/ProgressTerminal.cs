// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Versioning;
using System.Text;

namespace Axiotypic.Content;

/// <summary>What a display can draw on standard error. Ordinary diagnostics still use <see cref="TerminalSettings"/>.</summary>
internal sealed class ProgressTerminal
{
    private readonly IProgressConsole _console;

    private ProgressTerminal(IProgressConsole console)
    {
        _console = console;
        UsesEscapes = console.TryUseErrorEscapes();
    }

    /// <summary>Whether the display can move up a line. An older Windows console can still redraw a single line.</summary>
    public bool UsesEscapes { get; }

    /// <summary>Reads the current size, leaving a column free to prevent wrapping. Zero means there is no room to draw.</summary>
    public (int Width, int Height) Size
    {
        get
        {
            var (columns, rows) = _console.ErrorWindow;
            var width = columns is > 1 ? columns.Value - 1 : 0;
            var height = rows is > 0 ? rows.Value : 0;
            return (width, UsesEscapes ? height : Math.Min(1, height));
        }
    }

    /// <summary>Returns <see langword="null"/> for a writer that should only get plain lines.</summary>
    [UnsupportedOSPlatform("browser")]
    public static ProgressTerminal? For(TextWriter error) =>
        For(error, SystemConsole.Instance, Environment.GetEnvironmentVariable("TERM"));

    internal static ProgressTerminal? For(TextWriter error, IProgressConsole console, string? term)
    {
        // Console.SetError can replace the writer without changing the underlying handle.
        if (!ReferenceEquals(error, console.Error) || console.IsErrorRedirected
            || error.Encoding.CodePage != console.OutputEncoding.CodePage
            || term == "dumb" || (!OperatingSystem.IsWindows() && string.IsNullOrEmpty(term)))
        {
            return null;
        }

        return new ProgressTerminal(console);
    }
}

/// <summary>The parts of the console that the display needs. A test can supply a window of any size.</summary>
internal interface IProgressConsole
{
    TextWriter Error { get; }

    bool IsErrorRedirected { get; }

    Encoding OutputEncoding { get; }

    (int? Width, int? Height) ErrorWindow { get; }

    bool TryUseErrorEscapes();
}
