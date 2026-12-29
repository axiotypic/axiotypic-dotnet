// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Regression;

/// <summary>A joint test of several restrictions, with the method that gave its covariance.</summary>
/// <remarks>
/// The null hypothesis says that all the restrictions hold together. The test combines the differences
/// from the targets using their estimated covariance. If the method supplies denominator degrees of
/// freedom, the statistic uses an F reference. Otherwise it uses a chi-squared reference.
/// </remarks>
public sealed record RobustWaldTest
{
    internal RobustWaldTest(double sumOfSquares, int restrictions, int? denominator, double scaling, string method)
    {
        NumeratorDegreesOfFreedom = restrictions;
        DenominatorDegreesOfFreedom = denominator;
        Scaling = scaling;
        Method = method;
        Statistic = denominator is null ? sumOfSquares : scaling * sumOfSquares / restrictions;
        PValue = denominator is int degrees
            ? new FDistribution(restrictions, degrees).UpperProbability(Statistic)
            : new ChiSquaredDistribution(restrictions).UpperProbability(Statistic);
    }

    /// <summary>Gets the F statistic after <see cref="Scaling"/>, or the chi-squared statistic if there is no denominator.</summary>
    public double Statistic { get; }
    /// <summary>Gets the number of restrictions.</summary>
    public int NumeratorDegreesOfFreedom { get; }
    /// <summary>Gets the second degrees of freedom of the F distribution, or null for a chi-squared distribution.</summary>
    public int? DenominatorDegreesOfFreedom { get; }
    /// <summary>Gets the chance of a statistic at least this large, if every restriction holds.</summary>
    public double PValue { get; }
    /// <summary>Gets the correction for several restrictions that the statistic includes, or 1 if the method has none.</summary>
    public double Scaling { get; }
    /// <summary>Gets the name of the method that gave the covariance and the degrees of freedom.</summary>
    public string Method { get; }
}
