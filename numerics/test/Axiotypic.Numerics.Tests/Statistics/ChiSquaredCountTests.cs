// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Statistics;

public sealed class ChiSquaredCountTests
{
    [Fact]
    public void GoodnessOfFit_KeepsTheSpreadOfCountsBeyondDoubleRange()
    {
        // Each deviation is the square root of the common expectation, so each contributes one.
        var mean = BigInteger.One << 1100;
        var deviation = BigInteger.One << 550;
        var result = ChiSquaredTest.GoodnessOfFit([mean - deviation, mean + deviation]);

        Assert.Equal(2.0, result.Statistic);
        Assert.Equal(double.PositiveInfinity, result.SmallestExpectedCount);
    }

    [Fact]
    public void GoodnessOfFit_KeepsDecimalDifferencesFromTheExpectedCounts()
    {
        // Both counts round to the expectation in double precision.
        decimal[] counts = [1m - 1e-20m, 1m + 1e-20m];
        var result = ChiSquaredTest.GoodnessOfFit(counts, [1.0, 1.0]);

        Assert.Equal(2e-40, result.Statistic, 1e-54);
    }

    [Fact]
    public void Independence_UsesTheSameUnitsAcrossFractionalAndWholeCells()
    {
        // Multiplying all counts by four multiplies the statistic and each expected count by four.
        var weights = new NumericMatrix<double>([1.5, 1.25, 4, 2], 2, 2);
        var counts = new NumericMatrix<int>([6, 5, 16, 8], 2, 2);
        var whole = ChiSquaredTest.Independence(counts, continuityCorrection: false);
        var fractional = ChiSquaredTest.Independence(weights, continuityCorrection: false);
        Assert.Equal(whole.Statistic / 4, fractional.Statistic);
        Assert.Equal(whole.SmallestExpectedCount / 4, fractional.SmallestExpectedCount);
    }

    [Fact]
    public void Independence_KeepsFractionalCountsWhenTheMarginsRound()
    {
        // Each count fits in a double but neither the last row total nor the last column total does.
        // The determinant is n/4. Pearson's statistic is the total times the squared determinant
        // divided by the four margins, which is 1/(64n) to within one part in 10^15.
        const double N = 1L << 50;
        var table = new NumericMatrix<double>([N, N, N, N + 0.25], 2, 2);
        var result = ChiSquaredTest.Independence(table, continuityCorrection: false);
        const double Expected = 1.0 / (64.0 * N);

        Assert.Equal(Expected, result.Statistic, 1e-15 * Expected);
    }
}
