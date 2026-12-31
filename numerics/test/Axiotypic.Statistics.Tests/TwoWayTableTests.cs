// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

public sealed class TwoWayTableTests
{
    private const double Tolerance = 1e-10;

    [Fact]
    public void C04_Survey_SeparatesYatesFromPearsonAndUsesTheUnroundedScore()
    {
        int[] counts = [309, 191, 319, 281];
        var observed = new ReadOnlyNumericMatrix<int>(counts, 2, 2);
        var table = TwoWayTable.Analyze(counts, 2, 2);
        var score = table.CompareProportions(pooled: true);
        var wald = table.CompareProportions(pooled: false);
        var difference = (309.0 / 500) - (319.0 / 600);
        var pooled = 628.0 / 1100;
        var pooledError = Math.Sqrt(pooled * (1 - pooled) * ((1.0 / 500) + (1.0 / 600)));
        var error = Math.Sqrt((309.0 * 191 / Math.Pow(500, 3)) + (319.0 * 281 / Math.Pow(600, 3)));
        Assert.Equal(difference, score.Difference, Tolerance);
        Assert.Equal(pooledError, score.StandardError, Tolerance);
        Assert.Equal(error, wald.StandardError, Tolerance);
        Assert.Equal(difference / error, wald.Z, Tolerance);
        Assert.Equal(difference - (1.959963984540054 * error), score.Interval.Lower, Tolerance);
        Assert.Equal(difference + (1.959963984540054 * error), score.Interval.Upper, Tolerance);
        Assert.Equal(score.Interval, wald.Interval);
        Assert.Equal(8.281604938271613, Math.Pow(difference / 0.0300, 2), Tolerance);

        var pearson = table.Independence(continuityCorrection: false);
        var corrected = table.Independence(continuityCorrection: true);
        Assert.Equal(ChiSquaredTest.Independence(observed, continuityCorrection: false), pearson);
        Assert.Equal(ChiSquaredTest.Independence(observed, continuityCorrection: true), corrected);
        Assert.Equal(8.297921389758537, pearson.Statistic, Tolerance);
        Assert.Equal(7.949241943754723, corrected.Statistic, Tolerance);
        Assert.Equal(score.Z * score.Z, pearson.Statistic, Tolerance);
        Assert.Equal(score.PValue, pearson.PValue, Tolerance);
        Assert.Equal(ContingencyTableStatistics.CramersV(observed), table.CramersV);
        Assert.Equal(Math.Sqrt(pearson.Statistic / 1100), table.CramersV, Tolerance);
        Assert.Equal(ContingencyTableStatistics.MutualInformation(observed), table.MutualInformation);
        Assert.Equal(8.322319550742257, 2200 * table.MutualInformation, Tolerance);
        Assert.Equal(8.322319550742257, table.PowerDivergence(0).Statistic, Tolerance);
    }

    [Fact]
    public void C04_Odds_PreserveOrientationAndUseTheLogScale()
    {
        var table = TwoWayTable.Analyze([309, 191, 319, 281], 2, 2);
        var odds = table.LocalOdds(0, 0, 1, 1);
        const double Ratio = 1.425084934924256;
        const double Error = 0.123147728961552;
        Assert.Equal(Ratio, odds.OddsRatio, Tolerance);
        Assert.Equal(Math.Log(Ratio), odds.LogOddsRatio, Tolerance);
        Assert.Equal(Error, odds.LogStandardError, Tolerance);
        Assert.Equal((Ratio - 1) / (Ratio + 1), odds.YulesQ, Tolerance);
        Assert.Equal(Math.Log(Ratio) - (1.959963984540054 * Error), odds.LogInterval.Lower, Tolerance);
        Assert.Equal(Math.Log(Ratio) + (1.959963984540054 * Error), odds.LogInterval.Upper, Tolerance);
        Assert.Equal(1 / Ratio, table.LocalOdds(1, 0, 0, 1).OddsRatio, Tolerance);
    }

    [Fact]
    public void C05_Independence_UsesTheOriginalMarginsAndSignedResiduals()
    {
        int[] counts = [10, 6, 4, 3, 6, 11, 8, 6, 6];
        var table = TwoWayTable.Analyze(counts, 3, 3);
        counts[0] = 0;
        Assert.Equal(60, table.Total);
        int[] differences = [3, 0, -3, -4, 0, 4, 1, 0, -1];
        for (var i = 0; i < differences.Length; i++)
        {
            var cell = table.Cell(i / 3, i % 3);
            var expected = i % 3 == 1 ? 6 : 7;
            Assert.Equal(expected + differences[i], cell.Observed);
            Assert.Equal(expected, cell.Expected);
            Assert.Equal(differences[i] / Math.Sqrt(expected), cell.PearsonResidual, Tolerance);
            var variance = expected * (2.0 / 3) * (1 - (expected / 20.0));
            Assert.Equal(differences[i] / Math.Sqrt(variance), cell.AdjustedResidual, Tolerance);
        }

        Assert.Equal(6.0 / 11, table.LocalOdds(1, 1, 2, 2).OddsRatio, Tolerance);
        Assert.Equal(60.0 / 32, table.LocalOdds(0, 0, 2, 2).OddsRatio, Tolerance);
        Assert.Equal(52.0 / 7, table.PowerDivergence(1).Statistic, Tolerance);
    }

    [Fact]
    public void C05_Divergence_MatchesDirectPowersAndBothLogarithmicLimits()
    {
        int[] counts = [10, 6, 4, 3, 6, 11, 8, 6, 6];
        var table = TwoWayTable.Analyze(counts, 3, 3);
        var likelihood = 0.0;
        var reverse = 0.0;
        var freeman = 0.0;
        var power = 0.0;
        for (var i = 0; i < counts.Length; i++)
        {
            var expected = i % 3 == 1 ? 6.0 : 7.0;
            var ratio = counts[i] / expected;
            likelihood += 2 * counts[i] * Math.Log(ratio);
            reverse -= 2 * expected * Math.Log(ratio);
            freeman += 4 * Math.Pow(Math.Sqrt(counts[i]) - Math.Sqrt(expected), 2);
            power += 1.8 * counts[i] * (Math.Pow(ratio, 2.0 / 3) - 1);
        }

        Assert.Equal(freeman, table.PowerDivergence(-0.5).Statistic, Tolerance);
        Assert.Equal(power, table.PowerDivergence(2.0 / 3).Statistic, Tolerance);
        Assert.Equal(likelihood, table.PowerDivergence(0).Statistic, Tolerance);
        Assert.Equal(likelihood, table.PowerDivergence(1e-13).Statistic, Tolerance);
        Assert.Equal(reverse, table.PowerDivergence(-1).Statistic, Tolerance);
        Assert.Equal(reverse, table.PowerDivergence(-1 - 1e-13).Statistic, Tolerance);
    }

    [Fact]
    public void C05_Partition_UsesSuccessivePooledRowsAndColumns()
    {
        var table = TwoWayTable.Analyze([24, 8, 4, 3, 2, 2, 4, 4, 1], 3, 3);
        var parts = table.Partition();
        Assert.Equal(4, parts.Length);
        Assert.Equal(Likelihood(24, 8, 3, 2), parts[0].Statistic, Tolerance);
        Assert.Equal(Likelihood(32, 4, 5, 2), parts[1].Statistic, Tolerance);
        Assert.Equal(Likelihood(27, 10, 4, 4), parts[2].Statistic, Tolerance);
        Assert.Equal(Likelihood(37, 6, 8, 1), parts[3].Statistic, Tolerance);
        AssertPartition(table, 4);
        AssertPartition(TwoWayTable.Analyze([5, 2, 7, 8, 4, 1, 3, 4, 6, 1, 2, 3], 3, 4), 6);

        static double Likelihood(double a, double b, double c, double d)
        {
            static double Term(double x) => x * Math.Log(x);
            return 2 * (Term(a) + Term(b) + Term(c) + Term(d) + Term(a + b + c + d)
                - Term(a + b) - Term(c + d) - Term(a + c) - Term(b + d));
        }

        static void AssertPartition(TwoWayTable table, int degrees)
        {
            var parts = table.Partition();
            Assert.Equal(degrees, parts.Sum(p => p.DegreesOfFreedom));
            Assert.Equal(table.PowerDivergence(0).Statistic, parts.Sum(p => p.Statistic), Tolerance);
        }
    }

    [Fact]
    public void C05_ZeroCells_PreserveBoundaryOddsAndUnavailableInference()
    {
        var table = TwoWayTable.Analyze([0, 4, 4, 0], 2, 2);
        var zero = table.LocalOdds(0, 0, 1, 1);
        var infinite = table.LocalOdds(1, 0, 0, 1);
        Assert.Equal(0, zero.OddsRatio);
        Assert.Equal(-1, zero.YulesQ);
        Assert.Equal(double.NegativeInfinity, zero.LogOddsRatio);
        Assert.Equal(double.PositiveInfinity, infinite.OddsRatio);
        Assert.Equal(1, infinite.YulesQ);
        Assert.True(double.IsNaN(zero.LogStandardError));
        Assert.True(double.IsNaN(infinite.LogInterval.Upper));
        Assert.True(double.IsNaN(table.CompareProportions(pooled: false).PValue));
        Assert.Equal(double.PositiveInfinity, table.PowerDivergence(-1).Statistic);
        Assert.Equal(0, table.PowerDivergence(-2).PValue);
        Assert.Equal(16 * Math.Log(2), table.Partition()[0].Statistic, Tolerance);
        Assert.Equal(4 * (4 + (2 * Math.Pow(2 - Math.Sqrt(2), 2))), table.PowerDivergence(-0.5).Statistic, Tolerance);

        var empty = TwoWayTable.Analyze([0, 0, 1, 2], 2, 2);
        Assert.True(double.IsNaN(empty.LocalOdds(0, 0, 1, 1).OddsRatio));
        Assert.True(double.IsNaN(empty.PowerDivergence(0).Statistic));
        Assert.True(double.IsNaN(empty.Cell(0, 0).AdjustedResidual));
        Assert.Equal(0, empty.Partition()[0].DegreesOfFreedom);
        Assert.True(double.IsNaN(empty.Partition()[0].PValue));
    }

    [Fact]
    public void C05_SparseRectangle_PreservesTheTotalAndResidualSigns()
    {
        // Two rows of 1,591. The first two columns have no observations in the first row.
        var table = TwoWayTable.Analyze([0, 0, 1100, 491, 300, 600, 400, 291], 2, 4);
        Assert.Equal(3182, table.Total);
        int[] deviations = [-150, -300, 350, 100];
        for (var j = 0; j < deviations.Length; j++)
        {
            var first = table.Cell(0, j);
            var second = table.Cell(1, j);
            Assert.Equal(deviations[j], first.Observed - first.Expected);
            Assert.Equal(Math.Sign(deviations[j]), Math.Sign(first.AdjustedResidual));
            Assert.Equal(-first.PearsonResidual, second.PearsonResidual, Tolerance);
        }

        var parts = table.Partition();
        Assert.Equal(0, parts[0].DegreesOfFreedom);
        Assert.Equal(table.PowerDivergence(0).Statistic, parts.Sum(part => part.Statistic), Tolerance);
    }

    [Fact]
    public void C05_LargeCounts_KeepAFiniteDivergenceWhenOnlyTheNumeratorOverflows()
    {
        // The diagonal counts are twice their expectations. The statistic is 4 n (2^p - 1) / (p (p + 1)).
        const int Count = 100_000_000;
        const int Power = 1008;
        var table = TwoWayTable.Analyze([Count, 0, 0, Count], 2, 2);
        var expected = Math.ScaleB(4.0 * Count / (Power * (Power + 1)), Power);

        Assert.Equal(1.0, table.PowerDivergence(Power).Statistic / expected, 1e-12);
    }

    [Fact]
    public void C05_LargePowers_ScaleTheExponentialBeforeItOverflows()
    {
        var table = TwoWayTable.Analyze([2, 0, 0, 2], 2, 2);
        // Here the statistic is 8 (2^power - 1) / (power (power + 1)).
        var expected = Math.ScaleB(8.0 / (1024 * 1025), 1024);
        Assert.Equal(1, table.PowerDivergence(1024).Statistic / expected, Tolerance);
        Assert.Equal(double.PositiveInfinity, table.PowerDivergence(2048).Statistic);
        var balanced = TwoWayTable.Analyze([1, 1, 1, 1], 2, 2);
        Assert.Equal(0, balanced.PowerDivergence(double.MaxValue).Statistic);
    }

    [Fact]
    public void C05_LargeCounts_KeepOneUnitOfCrossProductDifference()
    {
        const int N = int.MaxValue;
        var table = TwoWayTable.Analyze([N, N - 1, N - 1, N - 2], 2, 2);
        Assert.Equal((4L * N) - 4, table.Total);
        Assert.True(table.Cell(0, 0).PearsonResidual < 0);
        Assert.True(table.CompareProportions(pooled: true).Z < 0);
        Assert.True(table.LocalOdds(0, 0, 1, 1).YulesQ < 0);
        Assert.True(table.LocalOdds(0, 0, 1, 1).LogOddsRatio < 0);
        Assert.True(table.PowerDivergence(-0.5).Statistic > 0);
        Assert.True(table.Partition()[0].Statistic > 0);
    }

    [Fact]
    public void C05_InvalidTablesAndComparisons_AreRejected()
    {
        Assert.Throws<ArgumentException>(() => TwoWayTable.Analyze([1], 2, 2));
        Assert.Throws<ArgumentException>(() => TwoWayTable.Analyze([1], int.MaxValue, int.MaxValue));
        Assert.Throws<ArgumentException>(() => TwoWayTable.Analyze([0, 0, 0, 0], 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => TwoWayTable.Analyze([0, 1, 2, -1], 2, 2));
        var table = TwoWayTable.Analyze([2, 1, 3, 4, 1, 2], 2, 3);
        Assert.Throws<InvalidOperationException>(() => table.CompareProportions(pooled: true));
        Assert.Throws<ArgumentException>(() => table.LocalOdds(0, 0, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.LocalOdds(0, 0, 1, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.LocalOdds(0, 0, 1, 2, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.PowerDivergence(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Cell(-1, 0));
    }
}
