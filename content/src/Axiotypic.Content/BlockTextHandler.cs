// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>
/// Reads the interpolated string that a caller gives to a block. It accepts strings and <see cref="RichText"/> only, because a
/// block does not know the culture.
/// </summary>
/// <remarks>The compiler calls it. Do not call it in your own code.</remarks>
[InterpolatedStringHandler]
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly ref struct BlockTextHandler
{
    private readonly List<TextRun> _runs;

    /// <param name="literalLength">The number of characters outside the values.</param>
    /// <param name="formattedCount">The number of values.</param>
    public BlockTextHandler(int literalLength, int formattedCount) => _runs = new((2 * formattedCount) + 1);

    /// <summary>Adds the text between two values.</summary>
    /// <param name="value">The text.</param>
    public void AppendLiteral(string value) => _runs.Add(new TextRun(value ?? throw new ArgumentNullException(nameof(value))));

    /// <summary>Adds a string.</summary>
    /// <param name="value">The string. A <see langword="null"/> adds nothing.</param>
    public void AppendFormatted(string? value) => _runs.Add(new TextRun(value ?? ""));

    /// <summary>Adds text with its styles.</summary>
    /// <param name="value">The text. A <see langword="null"/> adds nothing.</param>
    public void AppendFormatted(RichText? value) => _runs.AddRange(value?.Runs ?? []);

    /// <summary>Stops the build, because the text of any other value depends on a culture.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The width.</param>
    /// <param name="format">The format.</param>
    [Obsolete("A block does not know the culture for this value. Use options.Text($\"...\") for the text, or options.Format in F#.", error: true)]
    public void AppendFormatted<T>(T value, int alignment = 0, string? format = null) =>
        throw new NotSupportedException("A block does not know the culture for this value. Use options.Text for the text.");

    // A default instance has no list.
    internal RichText ToText() => RichText.Join(_runs ?? []);
}
