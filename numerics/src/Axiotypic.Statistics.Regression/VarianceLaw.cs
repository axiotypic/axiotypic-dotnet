// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>How the variance of an observation depends on its mean, before any dispersion or precision.</summary>
/// <remarks>
/// The variance of one observation is the dispersion times the value of this law, divided by the precision of the row.
/// Compare laws with ==, which compares references.
/// </remarks>
public sealed class VarianceLaw
{
    private VarianceLaw(string name) => Name = name;

    /// <summary>Gets the law of Gaussian data, for which the variance is the same at every mean.</summary>
    public static VarianceLaw Constant { get; } = new("constant");

    /// <summary>Gets the law of a proportion from n trials with probability p, which is <c>p (1 - p) / n</c>.</summary>
    public static VarianceLaw Binomial { get; } = new("binomial");

    /// <summary>Gets the law of Poisson counts, for which the variance is the mean.</summary>
    public static VarianceLaw Poisson { get; } = new("poisson");

    /// <summary>Gets the name used in messages.</summary>
    public string Name { get; }

    /// <summary>Returns the name.</summary>
    public override string ToString() => Name;
}
