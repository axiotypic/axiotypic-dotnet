// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Typography.Internal.Layout;

namespace Axiotypic.Typography;

/// <summary>Turns text into placed glyphs.</summary>
/// <remarks>
/// It sets horizontal lines of Latin, Greek and Cyrillic text, with digits and symbols. It does not set other scripts or
/// text from right to left. Any number of threads can use it at once.
/// </remarks>
public static class TextLayout
{
    /// <summary>Sets a text on one line.</summary>
    /// <param name="text">The text. It has no line break.</param>
    /// <param name="style">The font, the size and the other choices.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="TypographyException">
    /// The library cannot set the text in this style. The diagnostics are the ones that <see cref="TrySingleLine"/> gives.
    /// </exception>
    public static TextLine SingleLine(string text, TextStyle style)
    {
        return TrySingleLine(text, style, out var line, out var diagnostics) ? line : throw new TypographyException(diagnostics);
    }

    /// <summary>Sets a text on one line, or says why it cannot.</summary>
    /// <remarks>
    /// With <see cref="UnsupportedText.Replace"/>, text that the library cannot set or the fonts lack does not stop the
    /// line. These still do: a line break, a size that is too large or too small, a language or a feature that is not
    /// supported, a damaged font, a layout rule of a kind that the library lacks, and a limit on the work.
    /// </remarks>
    /// <param name="text">The text. It has no line break.</param>
    /// <param name="style">The font, the size and the other choices.</param>
    /// <param name="line">The line, or <see langword="null"/> if the method returns <see langword="false"/>.</param>
    /// <param name="diagnostics">
    /// The reasons that there is no line. If there is one, the same as <see cref="TextLine.Diagnostics"/>.
    /// </param>
    /// <returns><see langword="true"/> if there is a line.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="text"/> or <paramref name="style"/> is <see langword="null"/>.
    /// </exception>
    public static bool TrySingleLine(
        string text,
        TextStyle style,
        [NotNullWhen(true)] out TextLine? line,
        out ImmutableArray<TextDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        try
        {
            line = new LineBuilder(text, style).Build();
            diagnostics = line.Diagnostics;
            return true;
        }
        catch (TypographyException exception)
        {
            line = null;
            diagnostics = exception.Diagnostics;
            return false;
        }
    }
}
