// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>A piece of text with one style.</summary>
/// <param name="Text">The text, as it is. Each writer escapes it for its own format.</param>
/// <param name="Style">How the text looks.</param>
/// <param name="Target">Where the text links to, or <see langword="null"/> for no link.</param>
/// <exception cref="ArgumentException">
/// The link is not an absolute <c>http</c>, <c>https</c> or <c>mailto</c> address.
/// </exception>
public sealed record TextRun(string Text, RunStyle Style = RunStyle.Plain, Uri? Target = null)
{
    /// <summary>The text, as it is. Each writer escapes it for its own format.</summary>
    public string Text
    {
        get;
        init
        {
            field = NotNull(value);
            // The places are those in the old text.
            Marks = [];
        }
    } = NotNull(Text);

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

    /// <summary>This run with the text of another after its own.</summary>
    internal TextRun Append(TextRun next) =>
        this with { Text = Text + next.Text, Marks = [.. Marks, .. next.Marks.Select(index => index + Text.Length)] };

    /// <inheritdoc/>
    public bool Equals(TextRun? other) =>
        other is not null && Text == other.Text && Style == other.Style && Target == other.Target;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Text, Style, Target);

    private static string NotNull(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text;
    }

    // A value can come from somebody else, and a link such as javascript: would run it.
    private static Uri? Allowed(Uri? target) =>
        target is null
        || (target.IsAbsoluteUri
            && (target.Scheme == Uri.UriSchemeHttp || target.Scheme == Uri.UriSchemeHttps || target.Scheme == Uri.UriSchemeMailto))
            ? target
            : throw new ArgumentException("A link must be an absolute http, https or mailto address.", nameof(target));
}
