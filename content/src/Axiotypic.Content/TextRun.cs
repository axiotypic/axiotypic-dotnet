// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text;

namespace Axiotypic.Content;

/// <summary>A piece of text with one style, or an equation from <see cref="RichText.Equation"/>.</summary>
/// <param name="Text">The text, as it is. Each writer escapes it for its own format.</param>
/// <param name="Style">How the text looks.</param>
/// <param name="Target">Where the text links to, or <see langword="null"/> for no link.</param>
/// <exception cref="ArgumentException">
/// The link is not an absolute <c>http</c>, <c>https</c> or <c>mailto</c> address.
/// </exception>
/// <exception cref="ArgumentOutOfRangeException">The style is not one of the values of <see cref="RunStyle"/>.</exception>
public sealed record TextRun(string Text, RunStyle Style = RunStyle.Plain, Uri? Target = null)
{
    // This comes first because ToString lists the members in the order of their declarations.
    /// <summary>How the text looks.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of those of <see cref="RunStyle"/>.</exception>
    public RunStyle Style { get; init => field = Defined(value); } = Defined(Style);

    /// <summary>
    /// The text, as it is. Each writer escapes it for its own format. For an equation it is the plain text. Other text in its place
    /// is not an equation.
    /// </summary>
    public string Text
    {
        get;
        init
        {
            field = NotNull(value);
            // The places are those in the old text.
            Marks = [];
            Equation = null;
        }
    } = NotNull(Text);

    /// <summary>
    /// The equation, or <see langword="null"/> for text. <see cref="RichText.Equation"/> makes one. An equation has no style.
    /// </summary>
    public Equation? Equation { get; private init; }

    /// <summary>
    /// Where the text links to, or <see langword="null"/> for no link. It is an absolute <c>http</c>, <c>https</c> or
    /// <c>mailto</c> address.
    /// </summary>
    /// <exception cref="ArgumentException">The link has another scheme, or is not absolute.</exception>
    public Uri? Target { get; init => field = Allowed(value); } = Allowed(Target);

    /// <summary>
    /// Where the text has a direction mark that .NET put in a number or a date. A writer keeps these, and shows any other as an
    /// escape. They do not take part in <see cref="Equals(TextRun?)"/>, because the text is the same.
    /// </summary>
    internal ImmutableArray<int> Marks { get; private init; } = [];

    /// <summary>The text of a number or a date from .NET, in which direction marks belong.</summary>
    internal static TextRun Formatted(string text) =>
        text.AsSpan().ContainsAny(DisplayText.DirectionMarks)
            ? new(text) { Marks = [.. Enumerable.Range(0, text.Length).Where(index => DisplayText.DirectionMarks.Contains(text[index]))] }
            : new(text);

    /// <summary>An equation in a line of text.</summary>
    internal static TextRun Of(Equation equation) => new(equation.ToString()) { Equation = equation };

    /// <summary>Whether the text of two neighbors can become one run. An equation stays on its own.</summary>
    internal bool CanJoin(TextRun other) => Equation is null && other.Equation is null && HasSameStyleAndLink(other);

    // Uri.Equals ignores the fragment, but two links can lead to different sections of the same page.
    private bool HasSameStyleAndLink(TextRun other) =>
        Style == other.Style && Target?.AbsoluteUri == other.Target?.AbsoluteUri;

    /// <summary>Joins two or more runs with the same style and link, keeping each direction mark with its number.</summary>
    internal static TextRun Combine(IReadOnlyList<TextRun> runs, int start, int end)
    {
        var first = runs[start];
        if (end == start + 2 && first.Marks.IsEmpty && runs[start + 1].Marks.IsEmpty)
        {
            return first with { Text = first.Text + runs[start + 1].Text };
        }

        var text = new StringBuilder();
        ImmutableArray<int>.Builder? marks = null;
        for (var position = start; position < end; position++)
        {
            var run = runs[position];
            foreach (var index in run.Marks)
            {
                (marks ??= ImmutableArray.CreateBuilder<int>()).Add(text.Length + index);
            }

            _ = text.Append(run.Text);
        }

        return first with { Text = text.ToString(), Marks = marks?.ToImmutable() ?? [] };
    }

    /// <inheritdoc/>
    public bool Equals(TextRun? other) =>
        other is not null && Text == other.Text && Equation?.Tex == other.Equation?.Tex && HasSameStyleAndLink(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Text, Style, Target?.AbsoluteUri, Equation?.Tex);

    // The compiler gives each check the name that the caller knows: that of the constructor's parameter, or value for a property.
    private static string NotNull(string text, [CallerArgumentExpression(nameof(text))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(text, name);
        return text;
    }

    private static RunStyle Defined(RunStyle style, [CallerArgumentExpression(nameof(style))] string? name = null)
    {
        // The comparison is signed so that the error has the number that the caller gave.
        ArgumentOutOfRangeException.ThrowIfNegative((int)style, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)style, (int)RunStyle.Code, name);
        return style;
    }

    // A value can come from somebody else, and a link such as javascript: would run it.
    internal static Uri? Allowed(Uri? target, [CallerArgumentExpression(nameof(target))] string? name = null) =>
        target is null
        || (target.IsAbsoluteUri
            && (target.Scheme == Uri.UriSchemeHttp || target.Scheme == Uri.UriSchemeHttps || target.Scheme == Uri.UriSchemeMailto))
            ? target
            : throw new ArgumentException("A link must be an absolute http, https or mailto address.", name);
}
