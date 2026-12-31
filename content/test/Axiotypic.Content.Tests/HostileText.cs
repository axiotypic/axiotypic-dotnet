// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Text that tries to act as markup. Pieces with a meaning in Markdown or HTML stand among random characters.</summary>
internal static class HostileText
{
    private static readonly string[] s_pieces =
    [
        " ", " ", "  ", "\t", "\n", "\r\n", "\u001B", "\u202E", "\u00A0", "a", "B", "word", "snake_case", "it's", "1", "10", "-5.2", "é", "東", "👨‍👩‍👧",
        "|", "||", "\\", "\\\\", "\\|", "`", "``", "```", "*", "**", "***", "_", "__", "~", "~~", "~~~", "^", "$", "$$", "#", "##", " #", "# ", "=", "==", "===",
        "-", "--", "---", "- ", "+ ", "++", "* ", "> ", "1. ", "2) ", "a. ", "iv) ", "(b) ", ":", "::", ":::", ": ", "Table: ", "%", "...", "\"", "'", "(c)",
        "[", "]", "[x]", "[ ] ", "[^1]", "[a](b)", "![", "!", "(", ")", "{", "}", "{.a}", "{#b}", "{{< env HOME >}}", "&", "&amp;", "&#35;", "&copy", ";",
        "<", ">", "<b>", "</td>", "<script>alert(1)</script>", "<!--", "-->", "<!-- -->", "<https://a.example>", "https://a.example/x", "www.a.example",
        "a@b.example", "@user", "mailto:a@b.example", ":smile:", ":100:", "12:30:45", "|---|", "+---+", "---:", "</code>", "</strong>", "<br>", "\"", "' onload='x", "select",
    ];

    public static string Next(Random random)
    {
        var text = new StringBuilder();
        for (var count = random.Next(1, 7); count > 0; count--)
        {
            _ = random.Next(5) switch
            {
                0 => text.Append((char)random.Next(' ', 0x7F)),
                1 => text.Append((char)random.Next(1, 0x3000)),
                2 when random.Next(40) is 0 => text.Append((char)random.Next(0xD800, 0x10000)),
                _ => text.Append(s_pieces[random.Next(s_pieces.Length)]),
            };
        }

        return text.ToString();
    }

    /// <summary>Text whose parts have each style, and sometimes a link.</summary>
    public static RichText NextStyled(Random random) => RichText.FromRuns(
        [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => new TextRun(
            Next(random),
            (RunStyle)random.Next(4),
            random.Next(4) is 0 ? new Uri($"https://a.example/(x)_y_?q={Uri.EscapeDataString("|&*")}&copy;=[{random.Next(3)}]") : null))]);

    /// <summary>The same with equations among the parts. A subscript of each equation is text of the same kind.</summary>
    public static RichText NextWithEquations(Random random) => Enumerable.Range(0, random.Next(1, 5)).Aggregate(
        NextStyled(random),
        (text, _) => (random.Next(3), RichText.Equation($"x_{{{Equation.Text(Next(random))}}}")) switch
        {
            (0, var equation) => text + equation,
            (1, var equation) => text + RichText.Link(equation, new Uri("https://a.example/")),
            _ => text + NextStyled(random),
        });

    /// <summary>What a reader must get back: the same text, with an escape for each character that acts on a terminal.</summary>
    public static RichText Shown(RichText text) =>
        RichText.FromRuns([.. text.Runs.Select(run => run.Equation is { } equation
            ? MarkdownReader.Equation(equation.ToMarkdown(Encoding.UTF8), run.Target)
            : run with { Text = DisplayText.Escape(run.Text) })]);
}
