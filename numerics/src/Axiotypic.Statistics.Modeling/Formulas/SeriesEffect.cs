// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Formulas;

/// <summary>A single effect over a named series.</summary>
/// <remarks>
/// For example, multiplying a numeric term by a categorical one includes both main effects
/// and their interaction. The interaction lets the numeric slope depend on the category.
/// </remarks>
public sealed class SeriesEffect : SeriesTerms
{
    internal SeriesEffect(Predictor input) : base([new FormulaTerm(input)]) => Input = input;
    internal Predictor Input { get; }

    /// <summary>Includes the two main effects and their product.</summary>
    public static SeriesTerms operator *(SeriesEffect left, SeriesEffect right) => Multiply(left, right);

    /// <summary>Includes the two main effects and their product.</summary>
    public static SeriesTerms Multiply(SeriesEffect left, SeriesEffect right) => SeriesFormula.Cross(left, right);
}
