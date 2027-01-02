// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The deviance ceiling for one order of interaction and the calculation behind it.</summary>
public sealed record AitkinThreshold
{
    internal AitkinThreshold(int order, int termCount, double probability, TableFit lower, TableFit upper,
        ChiSquaredTestResult test, double cutoff) =>
        (Order, TermCount, Probability, Lower, Upper, Test, Cutoff) = (order, termCount, probability, lower, upper, test, cutoff);

    /// <summary>Gets the number of axes in each term that the ceiling applies to.</summary>
    public int Order { get; }

    /// <summary>Gets the number of optional terms of this order, including any aliased ones.</summary>
    public int TermCount { get; }

    /// <summary>Gets the upper chi-squared probability used for the order, after any correction.</summary>
    public double Probability { get; }

    /// <summary>Gets the fit without the optional terms of this order.</summary>
    public TableFit Lower { get; }

    /// <summary>Gets the fit with every term up to this order.</summary>
    public TableFit Upper { get; }

    /// <summary>Gets the likelihood ratio test of all the optional terms of this order together.</summary>
    public ChiSquaredTestResult Test { get; }

    /// <summary>Gets the largest adequate deviance: that of <see cref="Upper"/> plus the chi-squared quantile.</summary>
    public double Cutoff { get; }
}
