// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>What a part of an equation is to its neighbors. TeX has similar classes.</summary>
internal enum SymbolKind
{
    /// <summary>Text, or a part that is made of others.</summary>
    Word,

    /// <summary>A letter that is usually italic.</summary>
    Letter,

    /// <summary>A capital Greek letter or another sign that is upright and stands for a value.</summary>
    Upright,

    /// <summary>A number.</summary>
    Number,

    /// <summary>The name of a function, such as <c>log</c>.</summary>
    Function,

    /// <summary>The name of a function whose subscript goes below it in an equation on its own line, such as <c>max</c>.</summary>
    Limit,

    /// <summary>The sign for a sum.</summary>
    Sum,

    /// <summary>A plus or a minus between two values.</summary>
    Additive,

    /// <summary>A sign for a product between two values.</summary>
    Multiplicative,

    /// <summary>A plus or a minus that belongs to the value after it.</summary>
    Sign,

    /// <summary>A sign that compares two sides, such as an equals sign.</summary>
    Relation,

    /// <summary>A bracket that opens.</summary>
    Open,

    /// <summary>A bracket that closes.</summary>
    Close,

    /// <summary>A sign with a space after it.</summary>
    Comma,

    /// <summary>A period that is not part of a number.</summary>
    End,

    /// <summary>A sign with no space around it, such as a slash.</summary>
    Mark,
}
