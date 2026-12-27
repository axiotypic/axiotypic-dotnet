// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using static Axiotypic.Bayesian.BatchComparisonReference;

namespace Axiotypic.Bayesian;

/// <summary>Checks the references for the Workflow sample against a second calculation, without any sampling.</summary>
public sealed class BatchComparisonTests
{
    // The issue and the guide show four decimals.
    private const double Displayed = 0.00005;

    // Both calculations use doubles. This allows for the rounding in a few hundred logarithms.
    private const double Rounding = 1e-11;

    private static readonly double[] s_common = ConjugateScores(new int[Successes.Length]);

    private static readonly double[] s_varying = VaryingScores(60, 140, 7);

    [Fact]
    public void TheReferenceFileUsesTheseBatches()
    {
        Assert.Equal(Trials, Results.GetProperty("trials").GetInt32());
        Assert.Equal(Successes, Results.GetProperty("successes").EnumerateArray().Select(value => value.GetInt32()));
        Assert.All(["original", "balanced"], name => Assert.Equal(
            string.Concat(Processes(name).Select(process => "AB"[process])), Assignment(name).GetProperty("labels").GetString()));
    }

    [Theory]
    [InlineData("original", 30, 74, 440 / 104.0, -36.6503)]
    [InlineData("balanced", 52, 52, 0, -58.5605)]
    public void BetaPosteriorsGiveTheSeparateRates(string name, int a, int b, double difference, double total)
    {
        var processes = Processes(name);
        Assert.Equal((a, b), Shapes(i => processes[i] == 0));
        Assert.Equal((b, a), Shapes(i => processes[i] == 1));
        var expected = Assignment(name);
        Assert.Equal(difference, Trials * (b - a) / (double)(a + b), 1e-14);
        Assert.Equal(difference, expected.GetProperty("expectedDifference").GetDouble(), 1e-14);

        var scores = ConjugateScores(processes);
        Assert.Equal(total, scores.Sum(), Displayed);
        AssertClose(ReferenceFile.Doubles(expected.GetProperty("separate")), scores, Rounding);
    }

    [Fact]
    public void ABetaPosteriorGivesTheCommonRate()
    {
        Assert.Equal((102, 102), Shapes(_ => true));
        Assert.Equal(-56.5307, s_common.Sum(), Displayed);
        AssertClose(ReferenceFile.Doubles(Results.GetProperty("common")), s_common, Rounding);
    }

    [Fact]
    public void MidpointsGiveTheVaryingRate()
    {
        Assert.Equal(-47.6267, s_varying.Sum(), Displayed);
        AssertClose(ReferenceFile.Doubles(Results.GetProperty("varying")), s_varying, 1e-9);
    }

    /// <summary>Changes one choice at a time. The wider limits keep the distance between midpoints.</summary>
    [Theory]
    [InlineData(120, 140, 7)]
    [InlineData(60, 280, 7)]
    [InlineData(60, 160, 8)]
    public void AFinerOrWiderGridDoesNotMoveTheVaryingRate(int meanPoints, int logPoints, double limit) =>
        AssertClose(s_varying, VaryingScores(meanPoints, logPoints, limit), 1e-9);

    [Theory]
    [InlineData("original", 10.9764)]
    [InlineData("balanced", -10.9338)]
    public void TheLabelsReverseTheSignOfSeparateMinusVarying(string name, double difference)
    {
        var expected = Assignment(name);
        var separate = Paired(ConjugateScores(Processes(name)), s_varying);
        Assert.Equal(difference, separate.Difference, Displayed);
        AssertPair("separateMinusVarying", separate);
        // Neither of these models uses the labels, so this pair is the same in both experiments.
        AssertPair("varyingMinusCommon", Paired(s_varying, s_common));

        void AssertPair(string pair, (double Difference, double StandardError) actual)
        {
            Assert.Equal(expected.GetProperty(pair).GetProperty("difference").GetDouble(), actual.Difference, 1e-8);
            Assert.Equal(expected.GetProperty(pair).GetProperty("standardError").GetDouble(), actual.StandardError, 1e-8);
        }
    }

    private static void AssertClose(double[] expected, double[] actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, tolerance));
    }
}
