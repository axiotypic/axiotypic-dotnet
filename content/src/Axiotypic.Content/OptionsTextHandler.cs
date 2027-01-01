// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>Reads the interpolated string that a caller gives to <see cref="ContentOptions.Text(OptionsTextHandler)"/>.</summary>
/// <remarks>The compiler calls it. Do not call it in your own code.</remarks>
[InterpolatedStringHandler]
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly ref struct OptionsTextHandler
{
    private readonly List<TextRun> _runs;
    private readonly ContentOptions _options;

    /// <param name="literalLength">The number of characters outside the values.</param>
    /// <param name="formattedCount">The number of values.</param>
    /// <param name="options">The culture and the formatters for the values.</param>
    public OptionsTextHandler(int literalLength, int formattedCount, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _runs = new((2 * formattedCount) + 1);
        _options = options;
    }

    /// <summary>Adds the text between two values.</summary>
    /// <param name="value">The text.</param>
    public void AppendLiteral(string value) => _runs.Add(new TextRun(value ?? throw new ArgumentNullException(nameof(value))));

    /// <summary>Adds a value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The least number of characters. A negative one puts the spaces after the value.</param>
    /// <param name="format">The format of a number or a date.</param>
    /// <exception cref="ArgumentException">The content of the value does not fit on one line of a paragraph.</exception>
    public void AppendFormatted<T>(T value, int alignment = 0, string? format = null) =>
        _runs.AddRange(_options.InLine(value, alignment, format, nameof(value)).Runs);

    internal RichText ToText() => RichText.Join(_runs ?? []);
}
