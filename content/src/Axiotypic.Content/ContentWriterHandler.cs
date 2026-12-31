// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>Reads the interpolated string that a caller gives to a <see cref="ContentWriter"/>.</summary>
/// <remarks>The compiler calls it. Do not call it in your own code.</remarks>
[InterpolatedStringHandler]
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly ref struct ContentWriterHandler
{
    private readonly List<LinePart> _parts;
    private readonly ContentOptions _options;

    /// <param name="literalLength">The number of characters outside the values.</param>
    /// <param name="formattedCount">The number of values.</param>
    /// <param name="writer">The writer that gets the text.</param>
    public ContentWriterHandler(int literalLength, int formattedCount, ContentWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _parts = new((2 * formattedCount) + 1);
        _options = writer.Options;
    }

    /// <summary>The text and the values, in order. Nothing is written before all of them are ready.</summary>
    internal IReadOnlyList<LinePart> Parts => _parts ?? [];

    /// <summary>Adds the text between two values.</summary>
    /// <param name="value">The text.</param>
    public void AppendLiteral(string value) =>
        _parts.Add(new LinePart(value ?? throw new ArgumentNullException(nameof(value)), IsLiteral: true));

    /// <summary>Adds a value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The least number of characters. A negative one puts the spaces after the value.</param>
    /// <param name="format">The format of a number or a date.</param>
    /// <exception cref="ArgumentException">The content of the value does not fit on one line of a paragraph.</exception>
    public void AppendFormatted<T>(T value, int alignment = 0, string? format = null) =>
        _parts.Add(new LinePart(_options.InLine(value, alignment, format, nameof(value)), IsLiteral: false));

    internal RichText ToText() => RichText.Join(Parts.SelectMany(part => part.Text.Runs));
}
