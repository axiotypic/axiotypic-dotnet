// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Axiotypic.Content;

/// <summary>
/// Escapes text for Markdown. It covers what CommonMark, GitHub, Pandoc, Quarto and the extensions of Markdig give a meaning. A
/// character that has a meaning only in some places, such as a colon, is escaped only there.
/// </summary>
internal static partial class MarkdownText
{
    // GitHub looks for names, addresses and emoji after it has removed the backslashes, and Pandoc looks for tasks then. A
    // comment keeps the parts of one apart. In a table, GitHub removes comments before it looks for emoji, but not a tag.
    private const string Nothing = "<!-- -->";
    private const string EmptyTag = "<span></span>";

    // Both start and end an equation. A tag beside one keeps other text away.
    private const char EquationSign = '$';

    // No name of a character in HTML is longer. See https://html.spec.whatwg.org/multipage/named-characters.html.
    private const int LongestReference = 32;

    private static readonly SearchValues<char> s_letters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789");

    private static readonly SearchValues<char> s_emoji =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_+-");

    /// <summary>One line of text, with its styles and links.</summary>
    /// <param name="text">The text.</param>
    /// <param name="encoding">The encoding of the output.</param>
    /// <param name="place">What the line is part of.</param>
    public static string Of(RichText text, Encoding encoding, MarkdownPlace place = MarkdownPlace.Line)
    {
        var runs = Shown(text, encoding);
        var written = new StringBuilder();
        var lastSign = LastSign(runs);
        for (var index = 0; index < runs.Length; index++)
        {
            var run = runs[index];
            var signsEnd = index < lastSign.Run ? int.MaxValue : index == lastSign.Run ? lastSign.Index : 0;
            var (before, after) = (index > 0 ? runs[index - 1] : null, index + 1 < runs.Length ? runs[index + 1] : null);
            var isLink = run.Target is not null;
            if (NeedsSeparator(before, run))
            {
                _ = written.Append(EmptyTag);
            }

            _ = written.Append(isLink ? "[" : "");
            if (run.Equation is { } equation)
            {
                _ = written.Append(EquationSign).Append(equation.ToMarkdown(encoding)).Append(EquationSign);
            }
            else if (run.Style is RunStyle.Code)
            {
                AppendCode(written, run.Text, place, isLink);
            }
            else if (isLink && before is null && run is { Style: RunStyle.Plain, Text: "x" or "X" })
            {
                // At the start of a list item, Markdig reads this link as the box of a task that is done.
                _ = written.Append(CultureInfo.InvariantCulture, $"&#{(int)run.Text[0]};");
            }
            else if (run.Style is RunStyle.Plain)
            {
                AppendEscaped(
                    written,
                    run.Text,
                    place,
                    isLink ? Edges.Start | Edges.End
                    : (before is null ? Edges.Line | Edges.Start : 0) | (after is null ? Edges.End : after.Target is null ? 0 : Edges.Link),
                    signsEnd);
            }
            else
            {
                // Two marks side by side would join, unless the bracket of a link is between them.
                var canUseMark = isLink || !(IsMarked(before) || IsMarked(after));
                AppendMarked(written, run, place, canUseMark, isLink || IsEdge(before, ^1), isLink || IsEdge(after, 0), signsEnd);
            }

            if (run.Target is { } target)
            {
                _ = written.Append("](").Append(Address(LinkAddress.Of(target))).Append(')');
            }
        }

        return written.ToString();

        static bool IsMarked(TextRun? run) => run is { Style: RunStyle.Strong or RunStyle.Emphasis, Target: null, Equation: null };
        static bool IsEdge(TextRun? run, Index index) => run is null || (run.Equation is null && char.IsWhiteSpace(run.Text[index]));
    }

    /// <summary>
    /// The last dollar sign that could end an equation on GitHub, which does not know that a sign in text had a backslash. It could
    /// if no letter or digit comes after it. Code cannot hold an equation.
    /// </summary>
    private static (int Run, int Index) LastSign(ImmutableArray<TextRun> runs)
    {
        for (var run = runs.Length - 1; run >= 0; run--)
        {
            if (runs[run].Equation is not null)
            {
                return (run, 0);
            }

            var text = runs[run].Style is RunStyle.Code ? "" : runs[run].Text;
            for (var index = text.Length - 1; index >= 0; index--)
            {
                if (text[index] is EquationSign && !char.IsAsciiLetterOrDigit(At(text, index + 1)))
                {
                    return (run, index);
                }
            }
        }

        return (-1, 0);
    }

    /// <summary>
    /// Whether a tag must stand between two pieces, because the dollar sign of an equation would join what the other piece has
    /// there. The brackets of a link keep them apart too. GitHub draws an equation after a space or an opening parenthesis, and before
    /// a space or most punctuation. Pandoc has fewer rules. A dollar sign in text has its own tag.
    /// </summary>
    private static bool NeedsSeparator(TextRun? before, TextRun run)
    {
        return before is { Target: null } && run.Target is null && (before.Equation, run.Equation) switch
        {
            (null, null) => false,
            (null, _) => before.Style is RunStyle.Code || (before.Style is RunStyle.Plain && before.Text[^1] is not (' ' or '(' or EquationSign)),
            (_, null) => run.Style is RunStyle.Code || (run.Style is RunStyle.Plain && !CanFollow(run.Text[0])),
            _ => true,
        };

        // Readers differ about a character outside ASCII, such as an accent on its own.
        static bool CanFollow(char character) =>
            character is ' ' || (char.IsAscii(character) && !char.IsAsciiLetterOrDigit(character) && character is not (EquationSign or '\\' or '_'));
    }

    /// <summary>The text that a reader sees, without its markup. An equation is about as wide as its plain text.</summary>
    public static string Visible(RichText text, Encoding encoding) => string.Concat(Shown(text, encoding).Select(run => run.Text));

    /// <summary>The description of an image, which goes between brackets.</summary>
    public static string Description(string text, Encoding encoding)
    {
        var written = new StringBuilder();
        AppendEscaped(written, Shown(text, encoding), MarkdownPlace.Description, Edges.Start | Edges.End, signsEnd: 0);
        return written.ToString();
    }

    /// <summary>An ASCII address without spaces, as it goes between the parentheses of a link or an image.</summary>
    public static string Address(string address)
    {
        var written = new StringBuilder(address.Length);
        for (var index = 0; index < address.Length; index++)
        {
            // Readers disagree about a backslash before this sign in an address, but not about its reference.
            _ = IsReference(address, index) ? written.Append("&amp;")
                : address[index] is '(' or ')' or '[' or ']' or '*' or '_' or '$' ? written.Append('\\').Append(address[index])
                : written.Append(address[index]);
        }

        return written.ToString();
    }

    /// <summary>
    /// Whether Quarto would replace part of the text. It does so even inside code, where a backslash does not help. A shortcode can
    /// put a file or an environment variable in the page. See https://quarto.org/docs/extensions/shortcodes.html.
    /// </summary>
    public static bool HasShortcode(string text) => text.Contains("{{<", StringComparison.Ordinal);

    /// <summary>The mark of a list item. Pandoc also takes letters, Roman numerals and brackets.</summary>
    [GeneratedRegex(@"\A\(?([0-9]+|[A-Za-z]|[ivxlcdmIVXLCDM]+)[.)](?=\s|\z)")]
    private static partial Regex ListMark { get; }

    private static string Shown(string text, Encoding encoding) => DisplayText.In(encoding, DisplayText.Escape(text));

    private static ImmutableArray<TextRun> Shown(RichText text, Encoding encoding)
    {
        var runs = text.Runs;
        ImmutableArray<TextRun>.Builder? changed = null;
        var unicode = DisplayText.HasEveryCharacter(encoding);
        for (var index = 0; index < runs.Length; index++)
        {
            var run = runs[index];
            if (run.Equation is not null)
            {
                continue;
            }

            var shown = unicode ? DisplayText.Of(run) : DisplayText.Of(run, encoding);
            if (shown != run.Text)
            {
                changed ??= runs.ToBuilder();
                changed[index] = run with { Text = shown };
            }
        }

        // An encoding can drop the only character in a run. Join its neighbors before choosing their Markdown delimiters.
        return changed is null ? runs : unicode ? changed.MoveToImmutable() : RichText.Join(changed).Runs;
    }

    /// <summary>
    /// Strong or stressed text. A mark beside a letter has no effect if the text inside it starts or ends with punctuation. Such
    /// text gets a tag, which always works.
    /// </summary>
    private static void AppendMarked(
        StringBuilder written, TextRun run, MarkdownPlace place, bool canUseMark, bool startsAtEdge, bool endsAtEdge, int signsEnd)
    {
        var usesMark = canUseMark && Fits(run.Text[0], startsAtEdge) && Fits(run.Text[^1], endsAtEdge);
        var isStrong = run.Style is RunStyle.Strong;
        var (start, end) = usesMark ? (isStrong ? "**" : "*", isStrong ? "**" : "*") : isStrong ? ("<strong>", "</strong>") : ("<em>", "</em>");
        _ = written.Append(start);
        AppendEscaped(written, run.Text, place, 0, signsEnd);
        _ = written.Append(end);

        static bool Fits(char character, bool isAtEdge) =>
            char.IsLetterOrDigit(character) || (isAtEdge && !char.IsWhiteSpace(character));
    }

    /// <summary>
    /// Code between backticks if every reader gives it back unchanged. A tag suits the rest: Pandoc drops spaces at the ends, and
    /// readers disagree about a backslash or a pipe in a table. Markdig reads attributes from a brace inside code in a heading.
    /// In a link, code such as <c>a]: b</c> could make the whole line the definition of a link, which does not show.
    /// </summary>
    private static void AppendCode(StringBuilder written, string text, MarkdownPlace place, bool isLink)
    {
        if (text.Contains('`', StringComparison.Ordinal) || char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1]) || HasShortcode(text)
            || (place is MarkdownPlace.Cell && text.AsSpan().ContainsAny('\\', '|'))
            || (isLink && text.Contains(']', StringComparison.Ordinal))
            || (place is MarkdownPlace.Heading && text.Contains('{', StringComparison.Ordinal)))
        {
            _ = written.Append("<code>");
            AppendEscaped(written, text, place, 0, signsEnd: 0);
            _ = written.Append("</code>");
        }
        else
        {
            _ = written.Append('`').Append(text).Append('`');
        }
    }

    /// <summary>Writes text in which nothing has a meaning.</summary>
    /// <param name="written">Gets the text.</param>
    /// <param name="text">The text, without line breaks.</param>
    /// <param name="place">What the line is part of.</param>
    /// <param name="edges">What the text is next to.</param>
    /// <param name="signsEnd">Where the dollar signs end that need a tag, because one after them could end an equation.</param>
    private static void AppendEscaped(StringBuilder written, string text, MarkdownPlace place, Edges edges, int signsEnd)
    {
        var listMark = edges.HasFlag(Edges.Line) && ListMark.Match(text) is { Success: true } mark ? mark.Length - 1 : -1;

        // Signs at the end of a heading do not show. In CommonMark a space must come before them, but not in Pandoc.
        var headingEnd = place is MarkdownPlace.Heading && edges.HasFlag(Edges.End) ? text.AsSpan().TrimEnd('#').Length : text.Length;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];

            // A space at the edge of a line or a cell is lost. A backslash before it does not help, because Pandoc reads the two as
            // a space that does not break. In a heading, Markdig reads attributes after a brace even if it has a backslash.
            var isEdge = (index is 0 && edges.HasFlag(Edges.Start)) || (index == text.Length - 1 && edges.HasFlag(Edges.End));
            if ((isEdge && char.IsWhiteSpace(character)) || (place is MarkdownPlace.Heading && character is '{'))
            {
                _ = written.Append(CultureInfo.InvariantCulture, $"&#{(int)character};");
                continue;
            }

            // GitHub would make a link of "www." alone, so the comment goes before the dot.
            var canSplit = place is not MarkdownPlace.Description;
            if (canSplit && character is '.' && EndsWith(text, index, "www"))
            {
                _ = written.Append(Nothing);
            }

            if (index == listMark || index >= headingEnd || HasMeaning(text, index, edges))
            {
                _ = written.Append('\\');
            }

            _ = written.Append(character);

            // A comment or a tag would show in the description of an image.
            if (canSplit && ((character is ':' && IsEmoji(text, index)) || (character is EquationSign && index < signsEnd)))
            {
                _ = written.Append(EmptyTag);
            }
            else if ((canSplit && IsLinkedByGitHub(text, index)) || (index is 0 && edges.HasFlag(Edges.Line) && IsTask(text)))
            {
                _ = written.Append(Nothing);
            }
        }
    }

    private static bool HasMeaning(string text, int index, Edges edges)
    {
        var isFirst = index is 0 && edges.HasFlag(Edges.Line);
        var (before, after) = (At(text, index - 1), At(text, index + 1));
        return text[index] switch
        {
            '\\' or '`' or '*' or '[' or ']' or '{' or '~' or '^' or '$' or '|' or '@' or '"' => true,
            '_' => !(char.IsAsciiLetterOrDigit(before) && char.IsAsciiLetterOrDigit(after)),
            // Pandoc curves a quotation mark, and makes a dash or an ellipsis from several characters. An apostrophe can curve.
            '\'' => !(char.IsLetter(before) && char.IsLetter(after)),
            '.' => (after is '.' && At(text, index + 2) is '.') || EndsWith(text, index, "www"),
            '-' => before is '-' || after is '-' || (isFirst && IsBlockMark(after)),
            '+' => after is '+' || (isFirst && IsBlockMark(after)),
            '=' => after is '=' || isFirst,
            '<' => !(char.IsWhiteSpace(after) || char.IsAsciiDigit(after)),
            '>' or '%' or '#' => isFirst,
            '&' => IsReference(text, index),
            '!' => edges.HasFlag(Edges.Link) && index == text.Length - 1,
            // Pandoc takes a paragraph beside a table for its caption if it starts with this word.
            ':' => isFirst || after is '/' or ':' || IsEmoji(text, index) || (index is 5 && edges.HasFlag(Edges.Line) && EndsWith(text, index, "table"))
                || EndsWith(text, index, "mailto") || EndsWith(text, index, "xmpp") || EndsWith(text, index, "tel"),
            _ => false,
        };
    }

    /// <summary>Whether GitHub makes a link from the text around this character even if it has a backslash.</summary>
    private static bool IsLinkedByGitHub(string text, int index) =>
        (text[index] is '@' && char.IsAsciiLetterOrDigit(At(text, index + 1)))
        || (text[index] is ':' && At(text, index + 1) is '/' && At(text, index + 2) is '/');

    /// <summary>The character there, or a null character beyond the ends. The text has none, because each shows as an escape.</summary>
    private static char At(string text, int index) => (uint)index < (uint)text.Length ? text[index] : '\0';

    private static bool EndsWith(string text, int end, string word) =>
        text.AsSpan(0, end).EndsWith(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a dash or a plus sign before this character can start a list, a line or a table. One before a number cannot.</summary>
    private static bool IsBlockMark(char after) => after is '\0' || char.IsWhiteSpace(after) || (char.IsAscii(after) && char.IsPunctuation(after) && after is not '.');

    /// <summary>Whether the text would be a task with a box in a list.</summary>
    private static bool IsTask(string text) => text is ['[', ' ' or 'x' or 'X', ']'] or ['[', ' ' or 'x' or 'X', ']', ' ', ..];

    /// <summary>Whether a reference to a character, such as <c>&amp;amp;</c>, starts here.</summary>
    private static bool IsReference(string text, int index)
    {
        if (text[index] is not '&')
        {
            return false;
        }

        var rest = text.AsSpan(index + 1, Math.Min(LongestReference, text.Length - index - 1));
        var length = rest.IndexOf(';');
        return length > 0 && (rest[0] is '#' || !rest[..length].ContainsAnyExcept(s_letters));
    }

    /// <summary>Whether a colon starts a name such as <c>:smile:</c>. The part of a time such as 12:30:45 is not one.</summary>
    private static bool IsEmoji(string text, int index)
    {
        var rest = text.AsSpan(index + 1);
        var length = rest.IndexOfAnyExcept(s_emoji);
        return length > 0 && rest[length] is ':' && (rest[..length].ContainsAnyExceptInRange('0', '9') || rest[..length] is "100" or "1234");
    }

    /// <summary>What a piece of text is next to. It depends on the piece whether that gives a character a meaning.</summary>
    [Flags]
    private enum Edges
    {
        /// <summary>The text starts a line, where it could start a list, a heading or another block.</summary>
        Line = 1,

        /// <summary>Nothing comes before the text in its line, cell or link.</summary>
        Start = 2,

        /// <summary>Nothing comes after the text there.</summary>
        End = 4,

        /// <summary>A link follows. An exclamation mark before it would make it an image.</summary>
        Link = 8,
    }
}
