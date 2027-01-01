// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content;

/// <summary>An equation, which each writer shows in its own format. It cannot be changed.</summary>
/// <remarks>
/// <para>
/// Give the equation in TeX to <see cref="EquationBlock"/> for its own line, or to <see cref="RichText.Equation"/> for part of a
/// sentence. Markdown gets TeX, a web page gets MathML, and text gets words such as <c>y = beta[0] + beta[1] x</c>.
/// </para>
/// <para>An equation can have this part of TeX:</para>
/// <list type="bullet">
/// <item><description>Letters, numbers and the signs <c>+ - * / = &lt; &gt; ( ) [ ] | ! , ; : .</c></description></item>
/// <item><description><c>_</c> for a subscript and <c>^</c> for a superscript. Put braces around more than one symbol.</description></item>
/// <item><description><c>\frac{a}{b}</c>, <c>\sqrt{x}</c>, <c>\sqrt[3]{x}</c> and <c>\sum</c>.</description></item>
/// <item><description>
/// Greek letters such as <c>\beta</c> and <c>\Sigma</c>, and the second forms such as <c>\varepsilon</c>.
/// </description></item>
/// <item><description>
/// The signs <c>\{ \} \pm \times \cdot \ne \le \ge \approx \sim \propto \in \to \mid \infty \ldots \cdots</c>. The names
/// <c>\neq</c>, <c>\leq</c>, <c>\geq</c> and <c>\dots</c> also work.
/// </description></item>
/// <item><description>
/// The functions that LaTeX names, such as <c>\log</c>, <c>\exp</c>, <c>\max</c> and <c>\Pr</c>, and
/// <c>\operatorname{logit}</c> for any other name in letters and digits.
/// </description></item>
/// <item><description><c>\text{...}</c> for words.</description></item>
/// </list>
/// <para>
/// Anything else is an error. The message has the command or the character, and its position counted from 1. The equation is at
/// most 32 levels deep.
/// </para>
/// <para>
/// <b>Names from data.</b> Use <see cref="Text"/> to put a name in an equation. Other text would be read as TeX, so a name such
/// as <c>hours_slept</c> would have a subscript.
/// </para>
/// <para>
/// <b>Numbers.</b> TeX reads a comma as the end of an item in a list. In C#, put a number in an equation with
/// <see cref="FormattableString.Invariant"/>, because some cultures write a comma in a number. F# always writes a period.
/// </para>
/// </remarks>
public sealed class Equation
{
    private readonly EquationRow _parts;
    private readonly string _plain;

    /// <param name="tex">The equation in TeX. Each caller has a parameter with this name, which an exception then gives.</param>
    internal Equation(string tex)
    {
        ArgumentNullException.ThrowIfNull(tex);
        (Tex, _parts) = (tex, EquationParser.Parse(tex));
        _plain = EquationPlain.Of(_parts);
        if (string.IsNullOrWhiteSpace(_plain))
        {
            throw new ArgumentException("The equation is empty.", nameof(tex));
        }
    }

    /// <summary>The equation in TeX, as its author wrote it. It is not ready for Markdown.</summary>
    public string Tex { get; }

    /// <summary>Makes TeX that shows text as it is, such as the name of a variable from data.</summary>
    /// <param name="text">The text. It can hold any character. One that could act on a terminal shows as an escape.</param>
    /// <returns>The TeX, which starts with <c>\text</c>. It can be part of an equation.</returns>
    public static string Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tex = new StringBuilder(@"\text{");
        foreach (var character in DisplayText.Escape(text))
        {
            _ = character switch
            {
                '{' or '}' or '$' or '%' or '&' or '#' or '_' => tex.Append('\\').Append(character),
                '\\' => tex.Append(@"\textbackslash{}"),
                '~' => tex.Append(@"\textasciitilde{}"),
                '^' => tex.Append(@"\textasciicircum{}"),
                _ => tex.Append(character),
            };
        }

        return tex.Append('}').ToString();
    }

    /// <summary>Gives the equation as plain text, such as <c>beta[1] x</c>. Nothing in it is escaped.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => _plain;

    /// <summary>The TeX that can stand between dollar signs in Markdown.</summary>
    internal string ToMarkdown(Encoding encoding) => EquationTex.Of(_parts, encoding);

    /// <summary>The <c>math</c> element.</summary>
    internal string ToHtml(Encoding encoding, bool isBlock) => EquationMathML.Of(_parts, encoding, isBlock);
}
