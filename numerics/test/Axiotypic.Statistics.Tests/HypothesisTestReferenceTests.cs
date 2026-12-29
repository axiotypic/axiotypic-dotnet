// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the hypothesis tests with the SciPy results in <c>ReferenceValues/hypothesis_tests.json</c>, which
/// <c>generate.py</c> beside it writes.
/// </summary>
public sealed class HypothesisTestReferenceTests
{
    private const double Tolerance = 1e-12;

    // A rounding error in a large statistic changes a small probability by many times as much.
    private const double ProbabilityTolerance = 1e-11;

    private static readonly JsonElement s_reference = ReferenceFile.Load("hypothesis_tests.json");

    public static TheoryData<string> Comparisons => ReferenceFile.Names(s_reference.GetProperty("comparisons"));

    public static TheoryData<string> GoodnessOfFit => ReferenceFile.Names(s_reference.GetProperty("goodnessOfFit"));

    public static TheoryData<string> Independence => ReferenceFile.Names(s_reference.GetProperty("independence"));

    [Theory]
    [MemberData(nameof(Comparisons))]
    public void TTests_MatchSciPy(string name)
    {
        var entry = Find("comparisons", name);
        var x = ReferenceFile.Doubles(entry.GetProperty("x"));
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));
        var (seriesX, seriesY) = (Series.Create(x), Series.Create(y));
        var difference = entry.GetProperty("difference").GetDouble();
        var populationMean = s_reference.GetProperty("populationMean").GetDouble();

        // SciPy has no difference to test, so its samples were moved by it, and so are its intervals.
        Check("oneSample", 0.0, a => TTest.OneSample(x, populationMean, a));
        Check("oneSample", 0.0, a => TTest.OneSample(seriesX, populationMean, a));
        Check("welch", difference, a => TTest.TwoSample(x, y, difference, a));
        Check("welch", difference, a => TTest.TwoSample(seriesX, seriesY, difference, a));
        Check(
            "equalVariances",
            difference,
            a => TTest.TwoSample(x, y, difference, a, equalVariances: true));
        Check("equalVariances", difference, a => TTest.TwoSample(seriesX, seriesY, difference, a, true));
        Check("paired", difference, a => TTest.Paired(x, y, difference, a));
        Check("paired", difference, a => TTest.Paired(seriesX, seriesY, difference, a));

        void Check(string test, double offset, Func<AlternativeHypothesis, TTestResult> run)
        {
            if (!entry.TryGetProperty(test, out var expected))
            {
                return;
            }

            foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
            {
                var result = run(alternative);
                var tail = expected.GetProperty("alternatives").GetProperty(alternative.ToString());

                Assert.Equal(alternative, result.Alternative);
                AssertClose(expected.GetProperty("statistic").GetDouble(), result.Statistic);
                AssertClose(expected.GetProperty("degreesOfFreedom").GetDouble(), result.DegreesOfFreedom);
                AssertProbability(tail.GetProperty("pValue").GetDouble(), result.PValue);

                var levels = s_reference.GetProperty("levels");
                var intervals = tail.GetProperty("intervals");
                Assert.Equal(levels.GetArrayLength(), intervals.GetArrayLength());

                foreach (var (level, interval) in levels.EnumerateArray().Zip(intervals.EnumerateArray()))
                {
                    var (lower, upper) = result.GetConfidenceInterval(level.GetDouble());
                    AssertEnd(interval[0], double.NegativeInfinity, lower - offset);
                    AssertEnd(interval[1], double.PositiveInfinity, upper - offset);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(GoodnessOfFit))]
    public void GoodnessOfFit_MatchesSciPy(string name)
    {
        var entry = Find("goodnessOfFit", name);
        var observed = Array.ConvertAll(ReferenceFile.Doubles(entry.GetProperty("observed")), Convert.ToInt32);
        var expected = entry.GetProperty("expected");
        var estimated = entry.GetProperty("estimatedParameters").GetInt32();
        ChiSquaredTestResult fromSpan;
        ChiSquaredTestResult fromSeries;

        if (expected.ValueKind == JsonValueKind.Null)
        {
            fromSpan = ChiSquaredTest.GoodnessOfFit(observed);
            fromSeries = ChiSquaredTest.GoodnessOfFit(Series.Create(observed));
            Assert.Equal(observed.Average(), fromSpan.SmallestExpectedCount, Tolerance);
        }
        else
        {
            var counts = ReferenceFile.Doubles(expected);
            fromSpan = ChiSquaredTest.GoodnessOfFit(observed, counts, estimated);
            fromSeries = ChiSquaredTest.GoodnessOfFit(Series.Create(observed), Series.Create(counts), estimated);
            Assert.Equal(counts.Min(), fromSpan.SmallestExpectedCount);
        }

        Assert.Equal(fromSpan, fromSeries);
        Assert.Equal(observed.Length - 1 - estimated, fromSpan.DegreesOfFreedom);
        AssertClose(entry.GetProperty("statistic").GetDouble(), fromSpan.Statistic);
        AssertProbability(entry.GetProperty("pValue").GetDouble(), fromSpan.PValue);
    }

    [Theory]
    [MemberData(nameof(Independence))]
    public void Independence_MatchesSciPy(string name)
    {
        var entry = Find("independence", name);
        int[][] rows = [.. entry.GetProperty("observed").EnumerateArray()
            .Select(r => Array.ConvertAll(ReferenceFile.Doubles(r), Convert.ToInt32))];
        var table = new NumericMatrix<int>(rows);

        foreach (var isCorrected in new[] { true, false })
        {
            var expected = entry.GetProperty(isCorrected ? "corrected" : "uncorrected");
            var result = ChiSquaredTest.Independence(table, isCorrected);

            Assert.Equal(result, ChiSquaredTest.Independence((ReadOnlyNumericMatrix<int>)table, isCorrected));
            Assert.Equal(entry.GetProperty("degreesOfFreedom").GetInt32(), result.DegreesOfFreedom);
            AssertClose(entry.GetProperty("smallestExpected").GetDouble(), result.SmallestExpectedCount);

            // SciPy rounds the expected counts, so a small statistic of large counts is less precise there.
            var limit = name == "large_counts" ? 1e-8 : Tolerance;
            var statistic = expected.GetProperty("statistic").GetDouble();
            Assert.Equal(statistic, result.Statistic, limit * Math.Max(1.0, statistic));
            AssertProbability(expected.GetProperty("pValue").GetDouble(), result.PValue, limit * 10.0);
        }
    }

    private static void AssertEnd(JsonElement expected, double infinity, double actual)
    {
        if (expected.ValueKind == JsonValueKind.Null)
        {
            Assert.Equal(infinity, actual);
        }
        else
        {
            AssertClose(expected.GetDouble(), actual);
        }
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.Equal(expected, actual, Tolerance * Math.Max(1.0, Math.Abs(expected)));
    }

    private static void AssertProbability(double expected, double actual, double limit = ProbabilityTolerance)
    {
        Assert.Equal(expected, actual, limit * expected);
    }

    private static JsonElement Find(string property, string name)
    {
        return ReferenceFile.Find(s_reference.GetProperty(property), name);
    }
}
