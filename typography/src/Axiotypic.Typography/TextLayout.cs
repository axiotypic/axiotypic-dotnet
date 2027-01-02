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
    /// <remarks>It never starts a second line. A text with a line break fails, whatever the style.</remarks>
    /// <param name="text">The text. It has no line break.</param>
    /// <param name="style">The font, the size and the other choices.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="TypographyException">
    /// The library cannot set the text in this style. The diagnostics are the ones that
    /// <see cref="TryCreateLine(string, TextStyle, out TextLine?, out ImmutableArray{TextDiagnostic})"/> gives.
    /// </exception>
    public static TextLine CreateLine(string text, TextStyle style)
    {
        return CreateLine(text, style, CancellationToken.None);
    }

    /// <summary>Sets one line, checking cancellation before work and between runs and clusters.</summary>
    /// <remarks>It never starts a second line. A text with a line break fails, whatever the style.</remarks>
    /// <param name="text">The text. It has no line break.</param>
    /// <param name="style">The font, the size and the other choices.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="TypographyException">The library cannot set the text in this style.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the work.</exception>
    public static TextLine CreateLine(string text, TextStyle style, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        return new LineBuilder(text, style, cancellationToken).TryBuild(out var line, out var diagnostics)
            ? line
            : throw new TypographyException(diagnostics);
    }

    /// <summary>Sets a text on one line, or says why it cannot.</summary>
    /// <remarks>
    /// With <see cref="UnsupportedText.Replace"/>, layout replaces unsupported text and missing glyphs. A line break,
    /// an unusable size, an unsupported language, feature or layout rule, a damaged font or a work limit still stops layout.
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
    public static bool TryCreateLine(
        string text,
        TextStyle style,
        [NotNullWhen(true)] out TextLine? line,
        out ImmutableArray<TextDiagnostic> diagnostics)
    {
        return TryCreateLine(text, style, CancellationToken.None, out line, out diagnostics);
    }

    /// <summary>Sets a text on one line, or says why it cannot. It stops if the caller cancels the work.</summary>
    /// <remarks>
    /// <para>
    /// It checks for cancellation where <see cref="CreateLine(string, TextStyle, CancellationToken)"/> does: before any
    /// work, and between runs and clusters. It does not check while the font's rules shape a run. The style and its fonts
    /// stay usable after a stop.
    /// </para>
    /// <para>
    /// With <see cref="UnsupportedText.Replace"/>, layout replaces unsupported text and missing glyphs. A line break,
    /// an unusable size, an unsupported language, feature or layout rule, a damaged font or a work limit still stops layout.
    /// </para>
    /// </remarks>
    /// <param name="text">The text. It has no line break.</param>
    /// <param name="style">The font, the size and the other choices.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <param name="line">The line, or <see langword="null"/> if the method returns <see langword="false"/>.</param>
    /// <param name="diagnostics">
    /// The reasons that there is no line. If there is one, the same as <see cref="TextLine.Diagnostics"/>.
    /// </param>
    /// <returns><see langword="true"/> if there is a line.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="text"/> or <paramref name="style"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static bool TryCreateLine(
        string text,
        TextStyle style,
        CancellationToken cancellationToken,
        [NotNullWhen(true)] out TextLine? line,
        out ImmutableArray<TextDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        try
        {
            // The caller's variables change only once layout ends, so a canceled call leaves what they held.
            var isSet = new LineBuilder(text, style, cancellationToken).TryBuild(out var result, out var problems);
            line = result;
            diagnostics = problems;
            return isSet;
        }
        catch (TypographyException exception)
        {
            // Only a limit, or something that the font lacks or has wrong, still arrives this way.
            line = null;
            diagnostics = exception.Diagnostics;
            return false;
        }
    }
}
