// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A single named main effect, eligible for a two-way crossing.</summary>
/// <remarks>
/// A main effect is the contribution of one predictor to the linear predictor. A numeric
/// main effect has one slope. A categorical one can use several coefficients.
/// </remarks>
public sealed class MainEffect : TermSet
{
    internal MainEffect(Predictor input) : base([new FormulaTerm(input)]) => Input = input;
    internal Predictor Input { get; }

    /// <summary>Includes both operands and their interaction.</summary>
    public static TermSet operator *(MainEffect left, MainEffect right) => Multiply(left, right);

    /// <summary>Includes both effects and their product.</summary>
    public static TermSet Multiply(MainEffect left, MainEffect right) => Formula.Cross(left, right);
}
