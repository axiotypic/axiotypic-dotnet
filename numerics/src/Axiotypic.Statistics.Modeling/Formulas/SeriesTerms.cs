// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Formulas;

/// <summary>Predictors that reference the original series until the formula is bound.</summary>
/// <remarks>
/// Combine terms with addition, then pass the result to the response's <c>On</c> method.
/// Changes to the source series before that call can change the resulting design.
/// </remarks>
public class SeriesTerms
{
    internal SeriesTerms(FormulaTerm[] terms) => Terms = terms;
    internal FormulaTerm[] Terms { get; }

    /// <summary>Combines two collections of predictors.</summary>
    public static SeriesTerms operator +(SeriesTerms left, SeriesTerms right) => Add(left, right);

    /// <summary>Combines two collections of predictors.</summary>
    public static SeriesTerms Add(SeriesTerms left, SeriesTerms right) => SeriesFormula.Include(left, right);
}
