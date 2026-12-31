// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;

namespace Axiotypic.Content;

/// <summary>
/// Writes an equation as TeX that can stand between dollar signs in Markdown, also in a table. Pandoc looks for the dollar signs
/// first, and leaves what is between them alone. GitHub reads the Markdown first. So the TeX has no backslash before a sign, which
/// GitHub would remove, and nothing else that means something to Markdown or HTML.
/// </summary>
/// <param name="written">Gets the TeX.</param>
/// <param name="encoding">The encoding of the output.</param>
internal sealed partial class EquationTex(StringBuilder written, Encoding encoding)
{
    /// <summary>The TeX of an equation, without the dollar signs around it.</summary>
    public static string Of(EquationRow equation, Encoding encoding)
    {
        var written = new StringBuilder();
        new EquationTex(written, encoding).AppendRow(equation, isSubscript: false);

        // Quarto would take these three signs for the start of a shortcode, also in an equation.
        return Select.Replace(written.Replace("{{<", "{ {<").ToString(), "$0 ");
    }

    /// <summary>
    /// The start of a word that GitHub refuses in an equation inside a sentence. TeX leaves out a space there, except in text.
    /// </summary>
    [GeneratedRegex("se(?=lect)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Select { get; }

    private void AppendRow(EquationRow row, bool isSubscript)
    {
        for (var index = 0; index < row.Parts.Length; index++)
        {
            var part = row.Parts[index];
            if (index > 0 && (EquationPart.AreApart(row.Parts[index - 1], part, isSubscript) || WouldJoin(row.Parts[index - 1], part)))
            {
                _ = written.Append(' ');
            }

            Append(part);
        }
    }

    /// <summary>Whether a letter would become part of the name of the command before it.</summary>
    private static bool WouldJoin(EquationPart left, EquationPart right) =>
        left is EquationSymbol { Tex: ['\\', .., var last] } && char.IsAsciiLetter(last)
        && (right is EquationScripts scripts ? scripts.Base : right) is EquationSymbol { Tex: [var first, ..] } && char.IsAsciiLetter(first);

    private void Append(EquationPart part)
    {
        switch (part)
        {
            case EquationSymbol symbol:
                _ = written.Append(symbol.Tex);
                break;
            case EquationText text:
                AppendText(DisplayText.In(encoding, DisplayText.Escape(text.Text)));
                break;
            case EquationRow row:
                AppendGroup(row);
                break;
            case EquationFraction fraction:
                _ = written.Append(@"\frac");
                AppendGroup(fraction.Top);
                AppendGroup(fraction.Bottom);
                break;
            case EquationRoot root:
                _ = written.Append(@"\sqrt");
                if (root.Degree is { } degree)
                {
                    // Braces keep a bracket in the degree from ending it.
                    _ = written.Append("[{");
                    AppendRow(degree, isSubscript: false);
                    _ = written.Append("}]");
                }

                AppendGroup(root.Inside);
                break;
            case EquationScripts scripts:
                AppendBase(scripts.Base);
                AppendScript('_', scripts.Lower);
                AppendScript('^', scripts.Upper);
                break;
        }
    }

    private void AppendBase(EquationPart part)
    {
        if (part is EquationText)
        {
            // Text can become several pieces, and a script applies only to the last thing before it.
            AppendGroup(new([part]));
        }
        else
        {
            Append(part);
        }
    }

    private void AppendScript(char sign, EquationRow? script)
    {
        if (script is not null)
        {
            // GitHub would take two such signs for emphasis if each had punctuation on both sides.
            var needsSpace = sign is '_' && !char.IsAsciiLetterOrDigit(written[^1]);
            _ = written.Append(sign).Append(needsSpace ? " " : "");
            AppendGroup(script, isSubscript: sign is '_');
        }
    }

    private void AppendGroup(EquationRow row, bool isSubscript = false)
    {
        _ = written.Append('{');
        AppendRow(row, isSubscript);
        _ = written.Append('}');
    }

    /// <summary>
    /// Writes text. A sign that TeX or Markdown could give a meaning goes outside the braces of <c>\text</c>, as a command that is
    /// a word. Inside them, one build of MathJax shows a command as it is and another refuses the sign without one.
    /// </summary>
    private void AppendText(string text)
    {
        if (text.Length is 0)
        {
            _ = written.Append(@"\text{}");
            return;
        }

        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var sign = Sign(text[index]);
            if (sign is not null || SplitsWord(text.AsSpan(start), index - start))
            {
                AppendPiece(text.AsSpan(start, index - start));
                _ = written.Append(sign);
                start = sign is null ? index : index + 1;
            }
        }

        AppendPiece(text.AsSpan(start));
    }

    /// <summary>Whether text must become two pieces here. GitHub makes a link of "www.", and <see cref="Select"/> has the other word.</summary>
    private static bool SplitsWord(ReadOnlySpan<char> text, int index) =>
        (text[index] is '.' && text[..index].EndsWith("www", StringComparison.OrdinalIgnoreCase))
        || (text[index..].StartsWith("lect", StringComparison.OrdinalIgnoreCase) && text[..index].EndsWith("se", StringComparison.OrdinalIgnoreCase));

    private void AppendPiece(ReadOnlySpan<char> text)
    {
        if (text.Length > 0)
        {
            _ = written.Append(@"\text{").Append(text).Append('}');
        }
    }

    // The braces keep the space of a relation away, and the sign apart from the signs beside it. No word gives a dollar, a percent, an
    // ampersand or a number sign in every reader, so those are similar signs. Pandoc does not know \And, and shows the TeX of the
    // whole equation in Word. It also makes a small negative space wider in Typst. LaTeX leaves out a sign that its font does not
    // have, such as a wide ampersand from Unicode. GitHub refuses some commands without saying which, so these are common ones.
    private static string? Sign(char character) => character switch
    {
        '_' => @"\underline{\phantom{n}}",
        '$' => @"{\not S}",
        '%' => @"{{}^{\circ}/_ {\circ}}",
        '&' => @"{\wedge}",
        '#' => @"{\sharp}",
        '{' => @"{\lbrace}",
        '}' => @"{\rbrace}",
        '\\' => @"{\backslash}",
        '~' => @"{\sim}",
        '^' => @"\hat{\phantom{n}}",
        '`' => @"\grave{\phantom{n}}",
        '|' => @"{\vert}",
        '*' => @"{\ast}",
        '<' => "{ <}",
        '>' => "{ >}",
        '[' => @"{\lbrack}",
        ']' => @"{\rbrack}",
        ':' => "{:}",
        '@' => "{@}",
        _ => null,
    };
}
