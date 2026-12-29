// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>An asymptotic upper-tail chi-squared test for a table of counts.</summary>
public readonly record struct TableTestResult
{
    internal TableTestResult(double statistic, int degrees)
    {
        Statistic = statistic;
        DegreesOfFreedom = degrees;
        PValue = degrees == 0 || double.IsNaN(statistic)
            ? double.NaN
            : new ChiSquaredDistribution(degrees).UpperProbability(statistic);
    }

    /// <summary>Gets the statistic, or NaN if the hypothesis cannot be tested.</summary>
    public double Statistic { get; }

    /// <summary>Gets the degrees of freedom for the specified hypothesis.</summary>
    public int DegreesOfFreedom { get; }

    /// <summary>Gets the probability of at least this statistic, or NaN if the test is undefined.</summary>
    public double PValue { get; }

    internal static TableTestResult Quadratic(double[] differences, double[] covariance)
    {
        var n = differences.Length;
        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(covariance, [n, n]), out var factor)
            || factor.EstimateReciprocalConditionNumber() <= n * Math.ScaleB(1, -52))
            return new(double.NaN, n);

        // The sum of squares of L^-1 d is d' V^-1 d without forming the inverse.
        var scaled = new double[n];
        factor.SolveLower(differences, scaled);
        var sum = 0.0;
        foreach (var value in scaled)
            sum += value * value;

        return new(sum, n);
    }
}
