// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The deviance ceiling for one order of interaction and the calculation behind it.</summary>
public sealed record AitkinThreshold
{
    internal AitkinThreshold(int order, int termCount, int baselineOrder, double logLowerProbability, TableFit lower,
        TableFit upper, ChiSquaredTestResult test, double cutoff) =>
        (Order, TermCount, BaselineOrder, LogLowerProbability, Lower, Upper, Test, Cutoff) =
        (order, termCount, baselineOrder, logLowerProbability, lower, upper, test, cutoff);

    /// <summary>Gets the number of axes in each term that the ceiling applies to.</summary>
    public int Order { get; }

    /// <summary>Gets the number of optional terms of this order, including any aliased ones.</summary>
    public int TermCount { get; }

    /// <summary>Gets the highest order whose optional terms the ceiling covers.</summary>
    /// <remarks>This exceeds <see cref="Order"/> if an adequate model must keep an optional term of a higher order. The ceiling
    /// then covers the optional terms of every order from this one down to <see cref="Order"/>.</remarks>
    public int BaselineOrder { get; }

    /// <summary>Gets the upper chi-squared probability for all the terms that the ceiling covers, after any correction.</summary>
    /// <remarks>This can round to one while the quantile is still positive. Use <see cref="LogLowerProbability"/> to check the
    /// calculation.</remarks>
    public double Probability => GammaFunctions.OneMinusExpNegative(-LogLowerProbability);

    /// <summary>Gets the natural logarithm of one minus <see cref="Probability"/>, without rounding that difference to zero.</summary>
    public double LogLowerProbability { get; }

    /// <summary>Gets the fit without the optional terms that the ceiling covers.</summary>
    public TableFit Lower { get; }

    /// <summary>Gets the fit with every term up to <see cref="BaselineOrder"/>.</summary>
    public TableFit Upper { get; }

    /// <summary>Gets the likelihood ratio test of all the optional terms that the ceiling covers.</summary>
    public ChiSquaredTestResult Test { get; }

    /// <summary>Gets the ceiling: the deviance of <see cref="Upper"/> plus the chi-squared quantile.</summary>
    public double Cutoff { get; }
}
