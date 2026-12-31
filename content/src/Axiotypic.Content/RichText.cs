// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Content;

/// <summary>Text for one line, in which each part can have a style or a link, or be an equation. It cannot be changed.</summary>
/// <remarks>
/// <para>
/// A string converts to plain text. The text can hold any character. Each writer escapes it, and shows a line break as an
/// escape, so that a value cannot start a new line.
/// </para>
/// <para>
/// In C#, an interpolated string can also be the text if it holds only strings and <see cref="RichText"/>. Any other value,
/// such as a number, does not compile, because this type does not know the culture. For those, use
/// <see cref="ContentOptions.Text(OptionsTextHandler)"/>. The compiler cannot check text that C# makes into a string first, as
/// it does in <c>$"..." + "..."</c> and in <c>known ? $"..." : "..."</c>.
/// </para>
/// <para>Two texts are equal if their <see cref="Runs"/> are.</para>
/// </remarks>
[InterpolatedStringHandler]
public sealed class RichText : IEquatable<RichText>
{
    // The array of parts, or the list that an interpolated string fills. The first read makes the list into an array, so nobody
    // sees the text change. One field holds either, so another thread finds one or the other and never half of the change.
    private object _parts;

    private RichText(ImmutableArray<TextRun> runs) => _parts = ImmutableCollectionsMarshal.AsArray(runs)!;

    /// <summary>Starts the text of an interpolated string. The compiler calls it. Do not call it in your own code.</summary>
    /// <param name="literalLength">The number of characters outside the values.</param>
    /// <param name="formattedCount">The number of values.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public RichText(int literalLength, int formattedCount) => _parts = new List<TextRun>((2 * formattedCount) + 1);

    /// <summary>No text.</summary>
    public static RichText Empty { get; } = new([]);

    /// <summary>The parts of the text, in order. None is empty. Neighbors differ in style or link, or one of them is an equation.</summary>
    public ImmutableArray<TextRun> Runs
    {
        get
        {
            var parts = _parts;
            if (parts is List<TextRun> list)
            {
                _parts = parts = Join(list)._parts;
            }

            return ImmutableCollectionsMarshal.AsImmutableArray((TextRun[])parts);
        }
    }

    /// <summary>Makes plain text.</summary>
    /// <param name="text">The text.</param>
    public static implicit operator RichText(string text) => FromString(text);

    /// <summary>Whether two texts have the same parts, with the same styles and links.</summary>
    /// <param name="left">The first text, or <see langword="null"/>.</param>
    /// <param name="right">The second text, or <see langword="null"/>.</param>
    public static bool operator ==(RichText? left, RichText? right) => left is null ? right is null : left.Equals(right);

    /// <summary>Whether two texts differ in a part, a style or a link.</summary>
    /// <param name="left">The first text, or <see langword="null"/>.</param>
    /// <param name="right">The second text, or <see langword="null"/>.</param>
    public static bool operator !=(RichText? left, RichText? right) => !(left == right);

    /// <summary>Joins two texts.</summary>
    /// <param name="left">The first text.</param>
    /// <param name="right">The text that follows it.</param>
    public static RichText operator +(RichText left, RichText right) => Add(left, right);

    /// <summary>Makes plain text. A string converts to the same text without this call.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, with one part, or none if it is empty.</returns>
    public static RichText FromString(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FromRuns(new TextRun(text));
    }

    /// <summary>Joins two texts, as <c>+</c> does.</summary>
    /// <param name="left">The first text.</param>
    /// <param name="right">The text that follows it.</param>
    /// <returns>Both texts as one.</returns>
    public static RichText Add(RichText left, RichText right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return Join([.. left.Runs, .. right.Runs]);
    }

    /// <summary>Makes important text, which is usually bold.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Strong(string text) => Styled(text, RunStyle.Strong);

    /// <summary>Makes text important, such as a number from <see cref="ContentOptions.Text(OptionsTextHandler)"/>.</summary>
    /// <param name="text">The text. Its links stay, and so do code and equations, because a part has only one style.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Strong(RichText text) => Styled(text, RunStyle.Strong);

    /// <summary>Makes stressed text, which is usually italic.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Emphasis(string text) => Styled(text, RunStyle.Emphasis);

    /// <summary>Makes text stressed, such as a number from <see cref="ContentOptions.Text(OptionsTextHandler)"/>.</summary>
    /// <param name="text">The text. Its links stay, and so do code and equations, because a part has only one style.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Emphasis(RichText text) => Styled(text, RunStyle.Emphasis);

    /// <summary>Makes a name or a value from a program.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Code(string text) => Styled(text, RunStyle.Code);

    /// <summary>Makes text a value from a program, such as a number from <see cref="ContentOptions.Text(OptionsTextHandler)"/>.</summary>
    /// <param name="text">The text. Its links and equations stay, and its other styles do not.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Code(RichText text) => Styled(text, RunStyle.Code);

    /// <summary>Makes an equation that can be part of a sentence. For one on its own line, use <see cref="EquationBlock"/>.</summary>
    /// <param name="tex">The equation, in the part of TeX that <see cref="Content.Equation"/> describes.</param>
    /// <returns>The equation as text, which other text can hold or follow.</returns>
    /// <exception cref="ArgumentException">
    /// The TeX has something that an equation cannot have. The message says what, and its position counted from 1.
    /// </exception>
    public static RichText Equation(string tex) => FromRuns(TextRun.Of(new Equation(tex)));

    /// <summary>Makes a link.</summary>
    /// <param name="text">The text to show.</param>
    /// <param name="target">An absolute <c>http</c>, <c>https</c> or <c>mailto</c> address.</param>
    /// <returns>The text with its link.</returns>
    /// <exception cref="ArgumentException">The address has another scheme, or is not absolute.</exception>
    public static RichText Link(string text, Uri target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(text);
        return FromRuns(new TextRun(text, Target: TextRun.Allowed(target)));
    }

    /// <summary>Makes text a link, such as a number from <see cref="ContentOptions.Text(OptionsTextHandler)"/>.</summary>
    /// <param name="text">The text to show. Its styles stay, and any link in it leads to the new address.</param>
    /// <param name="target">An absolute <c>http</c>, <c>https</c> or <c>mailto</c> address.</param>
    /// <returns>The text with its link.</returns>
    /// <exception cref="ArgumentException">The address has another scheme, or is not absolute.</exception>
    public static RichText Link(RichText text, Uri target)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(target);
        _ = TextRun.Allowed(target); // Checks the address even if the text has no parts.
        return Join(text.Runs.Select(run => run with { Target = target }));
    }

    /// <summary>Joins parts that each have their own style.</summary>
    /// <param name="runs">The parts, in order.</param>
    /// <returns>
    /// The text. Empty parts are left out, and neighbors with the same style and link become one. An equation stays on its own.
    /// </returns>
    /// <exception cref="ArgumentException">A part is null.</exception>
    public static RichText FromRuns(params TextRun[] runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (Array.IndexOf(runs, null) >= 0)
        {
            throw new ArgumentException("A part of the text is missing.", nameof(runs));
        }

        return Join(runs);
    }

    /// <summary>Adds the text between two values. The compiler calls it. Do not call it in your own code.</summary>
    /// <param name="value">The text.</param>
    /// <exception cref="InvalidOperationException">The text is complete.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void AppendLiteral(string value) => Unfinished().Add(new TextRun(value ?? throw new ArgumentNullException(nameof(value))));

    /// <summary>Adds a string. The compiler calls it. Do not call it in your own code.</summary>
    /// <param name="value">The string. A <see langword="null"/> adds nothing.</param>
    /// <exception cref="InvalidOperationException">The text is complete.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void AppendFormatted(string? value) => Unfinished().Add(new TextRun(value ?? ""));

    /// <summary>Adds text with its styles. The compiler calls it. Do not call it in your own code.</summary>
    /// <param name="value">The text. A <see langword="null"/> adds nothing.</param>
    /// <exception cref="InvalidOperationException">The text is complete.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void AppendFormatted(RichText? value) => Unfinished().AddRange(value?.Runs ?? []);

    /// <summary>Stops the build, because the text of any other value depends on a culture.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="alignment">The width.</param>
    /// <param name="format">The format.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Obsolete("RichText does not know the culture for this value. Use options.Text($\"...\") for the text, or options.Format in F#.", error: true)]
    public void AppendFormatted<T>(T value, int alignment = 0, string? format = null) =>
        throw new NotSupportedException("RichText does not know the culture for this value. Use options.Text for the text.");

    /// <summary>Whether another text has the same parts, with the same styles and links.</summary>
    /// <param name="other">The other text.</param>
    /// <returns>Whether the texts are equal.</returns>
    public bool Equals(RichText? other) => other is not null && Runs.AsSpan().SequenceEqual(other.Runs.AsSpan());

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as RichText);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var run in Runs)
        {
            hash.Add(run);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gives the text as it is, without its styles and links. Nothing in it is escaped.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => string.Concat(Runs.Select(run => run.Text));

    private List<TextRun> Unfinished() =>
        _parts as List<TextRun> ?? throw new InvalidOperationException("The text is complete, so nothing can be added to it.");

    /// <summary>The text with one style. Code and equations stay, because they say what the text is and not how to stress it.</summary>
    private static RichText Styled(RichText text, RunStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Join(text.Runs.Select(run => run.Style is RunStyle.Code || run.Equation is not null ? run : run with { Style = style }));
    }

    private static RichText Styled(string text, RunStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FromRuns(new TextRun(text, style));
    }

    internal static RichText Join(IEnumerable<TextRun> runs)
    {
        var parts = runs as IReadOnlyList<TextRun> ?? [.. runs];
        ImmutableArray<TextRun>.Builder? joined = null;
        for (var index = 0; index < parts.Count;)
        {
            var start = index;
            var first = parts[index++];
            if (first.Text.Length is 0)
            {
                continue;
            }

            // Copy the text once per group, even for a line made by thousands of calls to Write.
            while (first.Equation is null && index < parts.Count && (parts[index].Text.Length is 0 || first.CanJoin(parts[index])))
            {
                index++;
            }

            var run = index == start + 1 ? first : TextRun.Combine(parts, start, index);
            if (joined is null && index == parts.Count)
            {
                return new RichText([run]);
            }

            (joined ??= ImmutableArray.CreateBuilder<TextRun>()).Add(run);
        }

        return joined is null ? Empty : new RichText(joined.ToImmutable());
    }
}
