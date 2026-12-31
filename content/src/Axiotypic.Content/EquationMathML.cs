// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content;

/// <summary>
/// Writes an equation as MathML, which a browser shows without a script. It keeps to https://www.w3.org/TR/mathml-core/. Where the
/// space that a browser would put around a sign is not that of TeX, the sign has its own.
/// </summary>
/// <param name="written">Gets the elements.</param>
/// <param name="encoding">The encoding of the output.</param>
internal sealed class EquationMathML(StringBuilder written, Encoding encoding)
{
    private const string NoSpace = " lspace=\"0\" rspace=\"0\"";
    private const string RelationSpace = " lspace=\"0.2778em\" rspace=\"0.2778em\"";

    /// <summary>The element of an equation.</summary>
    /// <param name="equation">The equation.</param>
    /// <param name="encoding">The encoding of the output.</param>
    /// <param name="isBlock">Whether the equation has its own line, where it can be taller.</param>
    public static string Of(EquationRow equation, Encoding encoding, bool isBlock)
    {
        var written = new StringBuilder(isBlock ? "<math display=\"block\">" : "<math>");
        new EquationMathML(written, encoding).AppendParts(equation);
        return written.Append("</math>").ToString();
    }

    private void AppendParts(EquationRow row)
    {
        for (var index = 0; index < row.Parts.Length; index++)
        {
            if (index > 0 && HasFunctionSpace(row.Parts[index - 1].Kind, row.Parts[index]))
            {
                _ = written.Append("<mspace width=\"0.1667em\"/>");
            }

            Append(row.Parts[index]);
        }
    }

    /// <summary>
    /// Whether TeX has a thin space there: between the name of a function and a value, but not before a bracket. A bar is not a
    /// bracket to TeX.
    /// </summary>
    private static bool HasFunctionSpace(SymbolKind left, EquationPart right)
    {
        return IsName(left)
            ? IsValue(right.Kind) || right.Kind is SymbolKind.Sign || right is EquationSymbol { Kind: SymbolKind.Open, Plain: "|" }
            : IsName(right.Kind) && (IsValue(left) || left is SymbolKind.Close);

        static bool IsName(SymbolKind kind) => kind is SymbolKind.Function or SymbolKind.Limit;
        static bool IsValue(SymbolKind kind) => IsName(kind) || kind is SymbolKind.Word or SymbolKind.Letter or SymbolKind.Upright or SymbolKind.Number;
    }

    private void Append(EquationPart part)
    {
        switch (part)
        {
            case EquationSymbol symbol:
                AppendSymbol(symbol);
                break;
            case EquationText text:
                AppendText(text.Text);
                break;
            case EquationRow row:
                AppendOne(row);
                break;
            case EquationFraction fraction:
                _ = written.Append("<mfrac>");
                AppendOne(fraction.Top);
                AppendOne(fraction.Bottom);
                _ = written.Append("</mfrac>");
                break;
            case EquationRoot { Degree: { } degree } root:
                _ = written.Append("<mroot>");
                AppendOne(root.Inside);
                AppendOne(degree);
                _ = written.Append("</mroot>");
                break;
            case EquationRoot root:
                _ = written.Append("<msqrt>");
                AppendParts(root.Inside);
                _ = written.Append("</msqrt>");
                break;
            case EquationScripts scripts:
                AppendScripts(scripts);
                break;
        }
    }

    /// <summary>Writes parts as one element, because the elements around it give each of their children a meaning.</summary>
    private void AppendOne(EquationRow row)
    {
        if (row.Parts.Length is 1)
        {
            Append(row.Parts[0]);
            return;
        }

        _ = written.Append("<mrow>");
        AppendParts(row);
        _ = written.Append("</mrow>");
    }

    private void AppendScripts(EquationScripts scripts)
    {
        var isBelow = scripts.Kind is SymbolKind.Sum or SymbolKind.Limit;
        var tag = (scripts.Lower, scripts.Upper) switch
        {
            (not null, not null) => isBelow ? "munderover" : "msubsup",
            (not null, null) => isBelow ? "munder" : "msub",
            _ => isBelow ? "mover" : "msup",
        };
        _ = written.Append('<').Append(tag).Append('>');
        Append(scripts.Base);
        if (scripts.Lower is { } lower)
        {
            AppendOne(lower);
        }

        if (scripts.Upper is { } upper)
        {
            AppendOne(upper);
        }

        _ = written.Append("</").Append(tag).Append('>');
    }

    private void AppendSymbol(EquationSymbol symbol)
    {
        // A browser makes a letter italic if it is alone in its element.
        var (tag, attributes) = symbol.Kind switch
        {
            SymbolKind.Letter => ("mi", ""),
            SymbolKind.Number => ("mn", ""),
            SymbolKind.Upright => ("mi", " mathvariant=\"normal\""),
            SymbolKind.Function => ("mi", symbol.Character.Length is 1 ? " mathvariant=\"normal\"" : ""),
            SymbolKind.Limit => ("mo", " movablelimits=\"true\"" + NoSpace),
            SymbolKind.Sign => ("mo", " form=\"prefix\""),
            SymbolKind.Open => ("mo", " form=\"prefix\" stretchy=\"false\""),
            SymbolKind.Close => ("mo", " form=\"postfix\" stretchy=\"false\""),
            SymbolKind.Mark => ("mo", " stretchy=\"false\"" + NoSpace),
            SymbolKind.End => ("mo", NoSpace),
            SymbolKind.Relation when symbol.Character is ":" or "∣" or "→" => ("mo", " stretchy=\"false\"" + RelationSpace),
            _ => ("mo", ""),
        };
        _ = written.Append('<').Append(tag).Append(attributes).Append('>')
            .Append(HtmlText.Encode(symbol.Character, encoding))
            .Append("</").Append(tag).Append('>');
    }

    /// <summary>Writes text. A browser drops the spaces at its ends, so those become spaces that it keeps.</summary>
    private void AppendText(string text)
    {
        var (start, end) = (text.Length - text.AsSpan().TrimStart(' ').Length, text.AsSpan().TrimEnd(' ').Length);
        var shown = end is 0 ? new string('\u00A0', text.Length)
            : new string('\u00A0', start) + text[start..end] + new string('\u00A0', text.Length - end);
        _ = written.Append("<mtext>").Append(HtmlText.Line(shown, encoding)).Append("</mtext>");
    }
}
