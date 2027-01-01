// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Writes an equation as plain text, such as <c>y[i] = beta[0] + beta[1] x[i]</c>.</summary>
/// <param name="written">Gets the text.</param>
internal sealed class EquationPlain(StringBuilder written)
{
    /// <summary>The text of an equation. Nothing in it is escaped.</summary>
    public static string Of(EquationRow equation)
    {
        var written = new StringBuilder();
        new EquationPlain(written).AppendRow(equation);
        return written.ToString();
    }

    private void AppendRow(EquationRow row, bool isSubscript = false)
    {
        // Braces that only keep parts together do not show in an equation either.
        var parts = row.Parts.Any(part => part is EquationRow) ? [.. Flat(row)] : row.Parts;
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            if (index > 0 && EquationPart.AreApart(parts[index - 1], part, isSubscript) && !HasSpace(part))
            {
                _ = written.Append(' ');
            }

            var isEnclosed = part is EquationFraction && !(StandsAlone(parts, index - 1, SymbolKind.Open) && StandsAlone(parts, index + 1, SymbolKind.Close));
            _ = written.Append(isEnclosed ? "(" : "");
            Append(part);
            _ = written.Append(isEnclosed ? ")" : "");
        }

        bool HasSpace(EquationPart part) => written.Length is 0 || written[^1] is ' ' || part is EquationText { Text: [' ', ..] };
    }

    private static IEnumerable<EquationPart> Flat(EquationRow row) => row.Parts.SelectMany(part => part is EquationRow inner ? Flat(inner) : [part]);

    /// <summary>Whether a fraction needs no parentheses on the side of this neighbor. In <c>a / b x</c> it does.</summary>
    private static bool StandsAlone(ImmutableArray<EquationPart> parts, int neighbor, SymbolKind bracket) =>
        neighbor < 0 || neighbor == parts.Length || parts[neighbor].Kind == bracket
        || parts[neighbor].Kind is SymbolKind.Relation or SymbolKind.Additive or SymbolKind.Sign or SymbolKind.Comma or SymbolKind.End;

    private void Append(EquationPart part)
    {
        switch (part)
        {
            case EquationSymbol symbol:
                _ = written.Append(symbol.Plain);
                break;
            case EquationText text:
                _ = written.Append(text.Text);
                break;
            case EquationRow row:
                AppendRow(row);
                break;
            case EquationFraction fraction:
                AppendOperand(fraction.Top, canHavePower: true);
                _ = written.Append(" / ");
                AppendOperand(fraction.Bottom, canHavePower: true);
                break;
            case EquationRoot { Degree: { } degree } root:
                AppendOperand(root.Inside, canHavePower: false);
                _ = written.Append("^(1 / ");
                AppendOperand(degree, canHavePower: true);
                _ = written.Append(')');
                break;
            case EquationRoot root:
                _ = written.Append("sqrt(");
                AppendRow(root.Inside);
                _ = written.Append(')');
                break;
            case EquationScripts scripts:
                AppendScripts(scripts);
                break;
        }
    }

    private void AppendScripts(EquationScripts scripts)
    {
        AppendOperand(new([scripts.Base]), canHavePower: false);
        if (scripts.Kind is SymbolKind.Sum)
        {
            _ = written.Append('[');
            if (scripts.Lower is { } from)
            {
                AppendRow(from);
            }

            if (scripts.Upper is { } to)
            {
                _ = written.Append(scripts.Lower is null ? "to " : " to ");
                AppendRow(to);
            }

            _ = written.Append(']');
            return;
        }

        if (scripts.Lower is { } lower)
        {
            _ = written.Append('[');
            AppendRow(lower, isSubscript: true);
            _ = written.Append(']');
        }

        if (scripts.Upper is { } upper)
        {
            _ = written.Append('^');
            AppendOperand(upper, canHavePower: false);
        }
    }

    /// <summary>Writes parts that something applies to, in parentheses unless they are clearly one thing without them.</summary>
    private void AppendOperand(EquationRow row, bool canHavePower)
    {
        var isEnclosed = !(IsOne(row, canHavePower) || HasParentheses(row));
        _ = written.Append(isEnclosed ? "(" : "");
        AppendRow(row);
        _ = written.Append(isEnclosed ? ")" : "");
    }

    private static bool IsOne(EquationPart part, bool canHavePower) => part switch
    {
        EquationRow { Parts: [var only] } => IsOne(only, canHavePower),
        EquationSymbol => true,
        EquationText text => text.Text.Length > 0 && text.Text.All(character => char.IsLetterOrDigit(character) || character is '_'),
        EquationRoot root => canHavePower || root.Degree is null,
        EquationScripts scripts => (canHavePower || scripts.Upper is null) && IsOne(scripts.Base, canHavePower: false),
        _ => false,
    };

    /// <summary>Whether the first part is a parenthesis that ends at the last one.</summary>
    private static bool HasParentheses(EquationRow row)
    {
        var level = 0;
        for (var index = 0; index < row.Parts.Length; index++)
        {
            level += row.Parts[index] switch
            {
                EquationSymbol { Plain: "(" } => 1,
                { Kind: SymbolKind.Close } and (EquationSymbol { Plain: ")" } or EquationScripts { Base: EquationSymbol { Plain: ")" } }) => -1,
                _ => 0,
            };
            if (level <= 0)
            {
                return index > 0 && index == row.Parts.Length - 1 && row.Parts[index] is EquationSymbol;
            }
        }

        return false;
    }
}
