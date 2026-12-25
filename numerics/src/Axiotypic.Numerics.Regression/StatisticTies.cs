// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>Decides when a simulated or permuted test statistic counts as equal to the observed one.</summary>
internal static class StatisticTies
{
    // Two data sets with the same statistic on paper give slightly different ones here, because a double holds a value
    // such as 2020.1 with a rounding error. The relative gap is a few times 1e-16, times the largest value over its
    // smallest step. This allows for values such as 1,000,000.1. A wider allowance than necessary makes little
    // difference, because few unequal statistics are this close.
    private const double Tolerance = 1e-8;

    /// <summary>Gets the lowest statistic that counts as at least as large as the observed one.</summary>
    internal static double GetCutoff(double observed)
    {
        return double.IsPositiveInfinity(observed) ? observed : observed - (Tolerance * Math.Max(1.0, observed));
    }
}
