// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Named predictors to resolve against a training frame.</summary>
/// <remarks>
/// Pass these terms to the response's <c>On</c> method. The intercept, if requested, comes
/// first. Other terms follow their first declaration. Reversing the operands of an existing
/// interaction does not add another set of columns.
/// </remarks>
public class TermSet
{
    internal TermSet(FormulaTerm[] terms) => Terms = terms;
    internal FormulaTerm[] Terms { get; }

    /// <summary>Declares a varying block with unrestricted covariance.</summary>
    public static TermSet operator |(TermSet terms, Grouping group) => BitwiseOr(terms, group);

    /// <summary>Declares a varying block with unrestricted covariance.</summary>
    public static TermSet BitwiseOr(TermSet terms, Grouping group) => Formula.Varying(terms, group);

    /// <summary>Combines declarations without changing either operand.</summary>
    public static TermSet operator +(TermSet left, TermSet right) => Add(left, right);

    /// <summary>Combines two collections of predictors.</summary>
    public static TermSet Add(TermSet left, TermSet right) => Formula.Include(left, right);
}
