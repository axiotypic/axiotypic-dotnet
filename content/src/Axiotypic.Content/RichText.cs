// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>Text for one line, in which each part can have a style or a link. It cannot be changed.</summary>
/// <remarks>
/// A string converts to plain text. The text can hold any character. Each writer escapes it, and shows a line break as an
/// escape, so that a value cannot start a new line.
/// </remarks>
public sealed class RichText
{
    private RichText(ImmutableArray<TextRun> runs) => Runs = runs;

    /// <summary>No text.</summary>
    public static RichText Empty { get; } = new([]);

    /// <summary>The parts of the text, in order. None is empty, and neighbors differ in style or link.</summary>
    public ImmutableArray<TextRun> Runs { get; }

    /// <summary>Makes plain text.</summary>
    /// <param name="text">The text.</param>
    public static implicit operator RichText(string text) => FromString(text);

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
    public static RichText Strong(string text) => FromRuns(new TextRun(text, RunStyle.Strong));

    /// <summary>Makes stressed text, which is usually italic.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Emphasis(string text) => FromRuns(new TextRun(text, RunStyle.Emphasis));

    /// <summary>Makes a name or a value from a program.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with its style.</returns>
    public static RichText Code(string text) => FromRuns(new TextRun(text, RunStyle.Code));

    /// <summary>Makes a link.</summary>
    /// <param name="text">The text to show.</param>
    /// <param name="target">An absolute <c>http</c>, <c>https</c> or <c>mailto</c> address.</param>
    /// <returns>The text with its link.</returns>
    /// <exception cref="ArgumentException">The address has another scheme, or is not absolute.</exception>
    public static RichText Link(string text, Uri target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return FromRuns(new TextRun(text, Target: target));
    }

    /// <summary>Joins parts that each have their own style.</summary>
    /// <param name="runs">The parts, in order.</param>
    /// <returns>The text. Empty parts are left out, and neighbors with the same style and link become one.</returns>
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

    /// <summary>Gives the text as it is, without its styles and links. Nothing in it is escaped.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => string.Concat(Runs.Select(run => run.Text));

    /// <summary>The text with every part strong, apart from code, which has no second style.</summary>
    internal RichText ToStrong() => Join(Runs.Select(run => run.Style is RunStyle.Code ? run : run with { Style = RunStyle.Strong }));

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
            while (index < parts.Count && (parts[index].Text.Length is 0 || first.HasSameStyleAndLink(parts[index])))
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
