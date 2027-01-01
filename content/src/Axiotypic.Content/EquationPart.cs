// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>A part of an equation. Each writer turns the same parts into its own format.</summary>
internal abstract record EquationPart
{
    /// <summary>What the part is to its neighbors, which decides the space between them.</summary>
    public virtual SymbolKind Kind => SymbolKind.Word;

    /// <summary>
    /// Whether text and TeX have a space between two neighbors. In a subscript, letters and digits stay together, as in
    /// <c>x[i1]</c>.
    /// </summary>
    public static bool AreApart(EquationPart left, EquationPart right, bool isSubscript)
    {
        var (before, after) = (left.Kind, right.Kind);
        if (after is SymbolKind.Close or SymbolKind.Comma or SymbolKind.End || before is SymbolKind.Open or SymbolKind.Sign)
        {
            return false;
        }

        if (before is SymbolKind.Comma || IsSpaced(before) || IsSpaced(after))
        {
            return true;
        }

        if (before is SymbolKind.Mark || after is SymbolKind.Mark)
        {
            return false;
        }

        // Without the space, x^n (a + b) would look like a power of n(a + b), and log |x| would have two bars alike.
        return after is SymbolKind.Open ? left is EquationScripts { Upper: not null } || right is EquationSymbol { Plain: "|" }
            : !(isSubscript && IsShort(left) && IsShort(right) && (before is SymbolKind.Letter || after is SymbolKind.Letter));

        static bool IsSpaced(SymbolKind kind) => kind is SymbolKind.Additive or SymbolKind.Multiplicative or SymbolKind.Relation;
        static bool IsShort(EquationPart part) => part is EquationSymbol { Kind: SymbolKind.Letter, Plain.Length: 1 } or EquationSymbol { Kind: SymbolKind.Number };
    }
}

/// <summary>A letter, a number, a sign or the name of a function.</summary>
/// <param name="Tex">How the Markdown writer writes it. It has no character that means something to Markdown.</param>
/// <param name="Character">What a web page shows.</param>
/// <param name="Plain">What plain text shows.</param>
/// <param name="Role">What it is to its neighbors.</param>
internal sealed record EquationSymbol(string Tex, string Character, string Plain, SymbolKind Role) : EquationPart
{
    public override SymbolKind Kind => Role;
}

/// <summary>Text, as it is. Each writer escapes it.</summary>
internal sealed record EquationText(string Text) : EquationPart;

/// <summary>Parts beside each other: a whole equation, or what stands between braces.</summary>
internal sealed record EquationRow(ImmutableArray<EquationPart> Parts) : EquationPart;

/// <summary>A fraction.</summary>
internal sealed record EquationFraction(EquationRow Top, EquationRow Bottom) : EquationPart;

/// <summary>A square root, or another one if it has a degree.</summary>
internal sealed record EquationRoot(EquationRow Inside, EquationRow? Degree) : EquationPart;

/// <summary>A part with a subscript, a superscript or both.</summary>
internal sealed record EquationScripts(EquationPart Base, EquationRow? Lower, EquationRow? Upper) : EquationPart
{
    public override SymbolKind Kind => Base.Kind;
}
