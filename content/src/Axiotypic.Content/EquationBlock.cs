// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>An equation on its own line. For one in a sentence, use <see cref="RichText.Equation"/>.</summary>
public sealed class EquationBlock : Block
{
    /// <param name="tex">The equation, in the part of TeX that <see cref="Content.Equation"/> describes.</param>
    /// <exception cref="ArgumentException">
    /// The TeX has something that an equation cannot have. The message says what, and its position counted from 1.
    /// </exception>
    public EquationBlock(string tex) => Equation = new(tex);

    /// <summary>The equation.</summary>
    public Equation Equation { get; }
}
