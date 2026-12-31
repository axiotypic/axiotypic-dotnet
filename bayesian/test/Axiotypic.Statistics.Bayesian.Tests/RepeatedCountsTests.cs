// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks the negative binomial terms that look up what depends only on the count.</summary>
public sealed class RepeatedCountsTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("distributions.json").GetProperty("repeatedCounts");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    // ReferenceValues/README.md derives the tolerances.
    [Theory]
    [MemberData(nameof(Cases))]
    public void EachTermMatchesTheReferenceValue(string name)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var (count, logMean, precision) = ((int)inputs[0], inputs[1], inputs[2]);
        // The other counts put the one to check at both ends of the table and in the middle.
        var next = Math.Min(count + 1, RepeatedCounts.MaximumCount);
        foreach (var others in new int[][] { [], [next], [count / 2, next], [count / 2] })
        {
            int[] counts = [.. Enumerable.Range(0, 40).Select(i => i % 3 == 0 && others.Length > 0 ? others[i % others.Length] : count)];
            var row = Array.IndexOf(counts, count);
            var (terms, meanSlopes, precisionSlopes) = Terms(counts, Repeat(logMean, counts.Length), precision, row);
            Near(test.GetProperty("value").GetDouble(), terms[row], test.GetProperty("tolerance").GetDouble());
            var expected = ReferenceFile.Doubles(test.GetProperty("gradient"));
            var tolerance = ReferenceFile.Doubles(test.GetProperty("gradientTolerance"));
            Near(expected[0], meanSlopes[row], tolerance[0]);
            Near(expected[1], precisionSlopes, tolerance[1]);
        }
    }

    // The rows cross a chunk of 256 and have a different log mean each, so a row in the wrong place shows.
    [Theory]
    [InlineData(1e-6)]
    [InlineData(0.3)]
    [InlineData(4)]
    [InlineData(1e4)]
    [InlineData(1e7)]
    public void EveryRowMatchesTheMethodWithoutATable(double precision)
    {
        const int Rows = 600;
        var random = new Philox(17);
        int[] counts = [.. Enumerable.Range(0, Rows).Select(_ => random.NextInt32(0, 60))];
        double[] logMeans = [.. counts.Select(_ => (8 * random.NextDouble()) - 3)];
        double[] weights = [.. counts.Select(_ => random.NextDouble())];
        weights[^1] = 0;
        var (terms, slopes, precisionSlope) = Terms(counts, logMeans, precision, weights);

        double[] values = Array.ConvertAll(counts, k => (double)k);
        double[] factorials = Array.ConvertAll(values, NegativeBinomialKernels.FactorialTerm);
        var expected = new double[Rows];
        var expectedSlopes = new double[Rows];
        var expectedPrecisionSlope = new double[1];
        NegativeBinomialKernels.Evaluate(log: true, values, factorials, default, logMeans, [precision], expected);
        NegativeBinomialKernels.Evaluate(log: true, values, factorials, default, logMeans, [precision], default, weights,
            expectedSlopes, expectedPrecisionSlope);

        // No term of a row is larger than about 1,000, and the precision times its slope is no larger.
        Assert.All(expected.Zip(terms), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
        Assert.All(expectedSlopes.Zip(slopes), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
        Assert.Equal(precision * expectedPrecisionSlope[0], precision * precisionSlope, 1e-12 * Rows);
        Assert.True(expected.Distinct().Count() > Rows / 2);
    }

    [Theory]
    [InlineData(0.9, 1e-9)]
    [InlineData(0.9, 1e9)]
    [InlineData(0.9, 0)]
    [InlineData(0.9, double.NaN)]
    [InlineData(-700, 1)]
    [InlineData(700, 1)]
    [InlineData(double.NaN, 1)]
    public void InputsOutsideTheLimitsAreLeftToTheOtherMethod(double logMean, double precision)
    {
        int[] counts = [.. Enumerable.Range(0, 40).Select(i => i % 5)];
        var values = Array.ConvertAll(counts, k => (double)k);
        var repeated = RepeatedCounts.Find(counts)!;
        var logMeans = Repeat(0.9, counts.Length);
        logMeans[^1] = logMean;
        var (terms, slopes, precisionSlope) = (Repeat(5, 40), Repeat(5, 40), Repeat(5, 1));
        Assert.False(NegativeBinomialKernels.TryLogProbability(repeated, 0, values, logMeans, precision, terms));
        Assert.False(NegativeBinomialKernels.TryAccumulateDerivatives(Repeat(1, 40), repeated, 0, values, logMeans, precision,
            slopes, precisionSlope));
        Assert.All((double[])[.. terms, .. slopes, .. precisionSlope], value => Assert.Equal(5, value));
    }

    [Fact]
    public void ATableNeedsEnoughRowsForEachCount()
    {
        Assert.NotNull(RepeatedCounts.Find(Cycle(32, 8)));
        Assert.Null(RepeatedCounts.Find(Cycle(31, 2)));
        Assert.Null(RepeatedCounts.Find(Cycle(32, 9)));
        Assert.NotNull(RepeatedCounts.Find(Cycle(5000, 256)));
        Assert.Null(RepeatedCounts.Find(Cycle(5000, 257)));
        Assert.NotNull(RepeatedCounts.Find([.. Cycle(40, 2), RepeatedCounts.MaximumCount]));
        Assert.Null(RepeatedCounts.Find([.. Cycle(40, 2), RepeatedCounts.MaximumCount + 1]));

        static int[] Cycle(int rows, int length) => [.. Enumerable.Range(0, rows).Select(i => i % length)];
    }

    [Fact]
    public void RejectingTooManyDifferentCountsAllocatesNothing()
    {
        var counts = Enumerable.Range(0, 16_000).ToArray();
        Assert.Null(RepeatedCounts.Find(counts));
        var before = AllocationCounter.Start();
        var table = RepeatedCounts.Find(counts);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Null(table);
        Assert.Equal(0, allocated);
    }

    // Only a log mean for each row, a common precision and exact counts can use the table.
    [Fact]
    public void AModelUsesTheTableOnlyWhereItApplies()
    {
        const int Rows = 40;
        int[] counts = [.. Enumerable.Range(0, Rows).Select(i => i % 5)];
        var response = Response.Poisson(counts);
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("row", Rows));
        var a = model.FreeParameter("a");
        Assert.NotNull(Terms(new NegativeBinomial(Exp(x), Exp(a))).Repeated);
        Assert.Null(Terms(new NegativeBinomial(Exp(a), 2)).Repeated);
        Assert.Null(Terms(new NegativeBinomial(1 + Exp(x), 2)).Repeated);
        Assert.Null(Terms(new NegativeBinomial(Exp(x), Exp(x))).Repeated);
        Assert.Null(new NegativeBinomial(Exp(x), 2).LogTerms(response, [.. counts.Select(k => k + 1)]).Repeated);

        Expr Terms(NegativeBinomial distribution) => distribution.LogTerms(response);
    }

    [Fact]
    public void ACountModelWithSortedGroupsAllocatesNothing()
    {
        const int Rows = 1200;
        var random = new Philox(3);
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 0.7), new Dimension("group", 100));
        var precision = model.Parameter("precision", new HalfNormal(2));
        int[] groups = [.. Enumerable.Range(0, Rows).Select(i => i / 12)];
        model.Observe("events", new NegativeBinomial(Exp(Gather(effect, groups)), precision),
            Response.Poisson([.. groups.Select(_ => random.NextInt32(0, 300))]));
        var target = model.Compile();
        double[] position = [.. Enumerable.Range(0, target.CoordinateCount).Select(_ => random.NextDouble())];
        GraphTests.CheckGradient(target, position, 1e-4);

        var gradient = new double[position.Length];
        var workspace = new double[target.WorkspaceLength];
        var before = AllocationCounter.Start();
        target.Evaluate(position, gradient, workspace);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static (double[] Terms, double[] MeanSlopes, double PrecisionSlope) Terms(int[] counts, double[] logMeans,
        double precision, int row)
    {
        var weights = new double[counts.Length];
        weights[row] = 1;
        return Terms(counts, logMeans, precision, weights);
    }

    // Fails if the counts or the inputs are left to the other method.
    private static (double[] Terms, double[] MeanSlopes, double PrecisionSlope) Terms(int[] counts, double[] logMeans,
        double precision, double[] weights)
    {
        var values = Array.ConvertAll(counts, k => (double)k);
        var repeated = RepeatedCounts.Find(counts);
        Assert.NotNull(repeated);
        var terms = new double[counts.Length];
        var slopes = new double[counts.Length];
        var precisionSlope = new double[1];
        Assert.True(NegativeBinomialKernels.TryLogProbability(repeated, 0, values, logMeans, precision, terms));
        Assert.True(NegativeBinomialKernels.TryAccumulateDerivatives(weights, repeated, 0, values, logMeans, precision, slopes,
            precisionSlope));
        return (terms, slopes, precisionSlope[0]);
    }

    private static double[] Repeat(double value, int count) => [.. Enumerable.Repeat(value, count)];

    private static void Near(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(actual - expected) <= tolerance, $"{actual:R} is not {expected:R} within {tolerance:R}.");
}
