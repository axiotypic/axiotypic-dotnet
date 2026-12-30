// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class PooledEstimateTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("pooled_estimates.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_reference);

    [Theory]
    [MemberData(nameof(Cases))]
    public void DerSimonianLairdMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_reference, name);
        var result = PooledEstimate.DerSimonianLaird(
            ReferenceFile.Doubles(entry.GetProperty("estimates")),
            ReferenceFile.Doubles(entry.GetProperty("standardErrors")));
        var (lower, upper) = result.GetConfidenceInterval(entry.GetProperty("level").GetDouble());
        Assert.Equal(entry.GetProperty("estimate").GetDouble(), result.Estimate, 1e-11);
        Assert.Equal(entry.GetProperty("standardError").GetDouble(), result.StandardError, 1e-11);
        Assert.Equal(entry.GetProperty("lower").GetDouble(), lower, 1e-11);
        Assert.Equal(entry.GetProperty("upper").GetDouble(), upper, 1e-11);
        Assert.Equal(entry.GetProperty("q").GetDouble(), result.Q, 1e-9);
        Assert.Equal(entry.GetProperty("iSquared").GetDouble(), result.ISquared, 1e-11);
        Assert.Equal(entry.GetProperty("betweenStudyStandardDeviation").GetDouble(),
            result.BetweenStudyStandardDeviation, 1e-11);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void HartungKnappMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_reference, name);
        var estimates = ReferenceFile.Doubles(entry.GetProperty("estimates"));
        var result = PooledEstimate.DerSimonianLaird(
            estimates, ReferenceFile.Doubles(entry.GetProperty("standardErrors")));
        var (lower, upper) = result.GetHartungKnappInterval(entry.GetProperty("level").GetDouble());
        Assert.Equal(estimates.Length - 1, result.DegreesOfFreedom);
        Assert.Equal(
            entry.GetProperty("hartungKnappStandardError").GetDouble(), result.HartungKnappStandardError, 1e-11);
        Assert.Equal(entry.GetProperty("hartungKnappLower").GetDouble(), lower, 1e-11);
        Assert.Equal(entry.GetProperty("hartungKnappUpper").GetDouble(), upper, 1e-11);
    }

    // The weights are then equal, so only the scatter of the estimates matters.
    [Theory]
    [InlineData(1e-6)]
    [InlineData(0.8)]
    [InlineData(300)]
    public void HartungKnappIsTheIntervalOfATTestForEqualStandardErrors(double error)
    {
        double[] estimates = [2, 3, 7, 4, -1.5];
        var result = PooledEstimate.DerSimonianLaird(estimates, [error, error, error, error, error]);
        foreach (var level in new[] { 0.5, 0.95, 0.999 })
        {
            var expected = TTest.OneSample(estimates, 0).GetConfidenceInterval(level);
            var actual = result.GetHartungKnappInterval(level);
            Assert.Equal(expected.Lower, actual.Lower, 1e-12);
            Assert.Equal(expected.Upper, actual.Upper, 1e-12);
        }
    }

    [Fact]
    public void HartungKnappCanBeWiderOrNarrowerThanTheNormalInterval()
    {
        Assert.True(Width(PooledEstimate.DerSimonianLaird([2, 3, 7, 4], [1, 1, 1, 1])) > 1);
        Assert.True(Width(PooledEstimate.DerSimonianLaird([2, 2.1, 2.2, 2.1], [1, 1, 1, 1])) < 1);

        static double Width(PooledEstimateResult result)
        {
            var normal = result.GetConfidenceInterval();
            var other = result.GetHartungKnappInterval();
            return (other.Upper - other.Lower) / (normal.Upper - normal.Lower);
        }
    }

    [Fact]
    public void EqualStandardErrorsGiveThePlainMean()
    {
        // Q is 14, so the variance between studies is (14 - 3) / 3.
        var result = PooledEstimate.DerSimonianLaird([2, 3, 7, 4], [1, 1, 1, 1]);
        Assert.Equal(4, result.Estimate, 1e-14);
        Assert.Equal(14, result.Q, 1e-13);
        Assert.Equal(11.0 / 14, result.ISquared, 1e-14);
        Assert.Equal(Math.Sqrt(11.0 / 3), result.BetweenStudyStandardDeviation, 1e-14);
        Assert.Equal(Math.Sqrt((1 + (11.0 / 3)) / 4), result.StandardError, 1e-14);
        Assert.Equal(1.88, result.GetConfidenceInterval().Lower, 0.005);
        Assert.Equal(6.12, result.GetConfidenceInterval().Upper, 0.005);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-1e300)]
    [InlineData(5e-324)]
    [InlineData(0)]
    public void EqualEstimatesHaveNoSpreadAndPoolToTheirValue(double value)
    {
        var result = PooledEstimate.DerSimonianLaird([value, value, value], [0.3, 0.7, 0.11]);
        Assert.Equal(value, result.Estimate);
        Assert.Equal(0, result.Q);
        Assert.Equal(0, result.ISquared);
        Assert.Equal(0, result.BetweenStudyStandardDeviation);
        var expected = 1 / Math.Sqrt((1 / 0.09) + (1 / 0.49) + (1 / 0.0121));
        Assert.Equal(expected, result.StandardError, 1e-15);
        Assert.Equal(0, result.HartungKnappStandardError);
        Assert.Equal((value, value), result.GetHartungKnappInterval());
    }

    [Fact]
    public void TheOrderOfTheStudiesDoesNotMatter()
    {
        double[] estimates = [0.373, 0.445, 0.191, 0.021, 0.1];
        double[] errors = [0.031, 0.025, 0.039, 0.049, 0.019];
        var expected = PooledEstimate.DerSimonianLaird(estimates, errors);
        for (var shift = 1; shift < estimates.Length; shift++)
        {
            var actual = PooledEstimate.DerSimonianLaird(
                [.. estimates[shift..], .. estimates[..shift]], [.. errors[shift..], .. errors[..shift]]);
            Assert.Equal(expected.Estimate, actual.Estimate, 1e-14);
            Assert.Equal(expected.StandardError, actual.StandardError, 1e-14);
            Assert.Equal(expected.HartungKnappStandardError, actual.HartungKnappStandardError, 1e-14);
            Assert.Equal(expected.BetweenStudyStandardDeviation, actual.BetweenStudyStandardDeviation, 1e-14);
        }
    }

    // Each row holds the estimates and then the standard errors. Below about 1e-300, a double itself holds fewer digits.
    [Theory]
    [InlineData(0.3, 0.5, 1.2, 0.2, 0.3, 0.1)]
    [InlineData(0, 3, 4, 1, 1e9, 2e9)]
    [InlineData(1, 1e10, 5e10, 1e-3, 1e9, 1e9)]
    [InlineData(1e-150, 4e-150, -7e-150, 1e-150, 1e-150, 2e-150)]
    [InlineData(1e299, -5e299, 3e299, 1e298, 2e298, 1e299)]
    [InlineData(0, 1, 2, 1e-200, 1e-3, 1e-3)]
    [InlineData(0, 1, 2, 1e-200, 1, 1e200)]
    [InlineData(0, 0, 1e201, 1, 1, 1e200)]
    [InlineData(0, 1, 5, 1e-160, 1e-160, 1e-160)]
    [InlineData(1e-290, 4e-290, -7e-290, 1e-291, 1e-290, 2e-290)]
    public void ExactFractionsGiveTheSameResults(double a, double b, double c, double sa, double sb, double sc)
    {
        double[] estimates = [a, b, c];
        double[] errors = [sa, sb, sc];
        var result = PooledEstimate.DerSimonianLaird(estimates, errors);

        ExactFraction[] weights = [.. errors.Select(static e => ExactFraction.Zero + 1.0 / Square(e))];
        var (mean, sum) = Average(weights);
        var q = ExactFraction.Zero;
        var squares = ExactFraction.Zero;
        for (var i = 0; i < 3; i++)
        {
            q += weights[i] * Square(estimates[i] - mean);
            squares += Square(weights[i]);
        }

        var variance = ExactFraction.Max(ExactFraction.Zero, (q - 2.0) / (sum - (squares / sum)));
        var share = ExactFraction.Max(ExactFraction.Zero, (q - 2.0) / q);

        // One rounding here keeps the fractions small. It is about a thousand times smaller than the errors that the test allows.
        var deviation = ExactFraction.Sqrt(variance).ToDouble();
        ExactFraction[] pooledWeights = [.. errors.Select(e => 1.0 / (Square(e) + Square(deviation)))];
        var (pooled, total) = Average(pooledWeights);

        // The weighted squares around the average, times the total weight. Pairs of studies give smaller fractions.
        var scatter = (pooledWeights[0] * pooledWeights[1] * Square(ExactFraction.Zero + a - b))
            + (pooledWeights[0] * pooledWeights[2] * Square(ExactFraction.Zero + a - c))
            + (pooledWeights[1] * pooledWeights[2] * Square(ExactFraction.Zero + b - c));

        AssertClose(q, result.Q);
        AssertClose(share, result.ISquared);
        AssertClose(ExactFraction.Zero + deviation, result.BetweenStudyStandardDeviation);
        AssertClose(ExactFraction.Sqrt(1.0 / total), result.StandardError);
        AssertClose(ExactFraction.Sqrt(scatter / (Square(total) * 2.0)), result.HartungKnappStandardError);

        // The average can cancel, so compare it on the scale of the estimates.
        var scale = estimates.Max(Math.Abs);
        Assert.Equal(pooled.ToDouble(), result.Estimate, (1e-14 * scale) + double.Epsilon);

        (ExactFraction Mean, ExactFraction Sum) Average(ExactFraction[] shares)
        {
            var sum = shares[0] + shares[1] + shares[2];
            return (((shares[0] * a) + (shares[1] * b) + (shares[2] * c)) / sum, sum);
        }

        static ExactFraction Square(ExactFraction value) => value * value;

        static void AssertClose(ExactFraction expected, double actual)
        {
            // A subnormal number has too few digits for a relative limit alone.
            var value = expected > double.MaxValue ? double.PositiveInfinity : expected.ToDouble();
            if (double.IsInfinity(value))
                Assert.Equal(value, actual);
            else
                Assert.Equal(value, actual, (1e-13 * value) + (2 * double.Epsilon));
        }
    }

    [Fact]
    public void InvalidStudiesAreNamed()
    {
        Assert.Throws<ArgumentException>("estimates", () => PooledEstimate.DerSimonianLaird([], []));
        Assert.Throws<ArgumentException>("estimates", () => PooledEstimate.DerSimonianLaird([1], [1]));
        Assert.Throws<ArgumentException>("standardErrors", () => PooledEstimate.DerSimonianLaird([1, 2], [1]));
        foreach (var value in new[] { double.NaN, double.NegativeInfinity, double.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "estimates", () => PooledEstimate.DerSimonianLaird([1, value], [1, 1]));
        }

        foreach (var value in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "standardErrors", () => PooledEstimate.DerSimonianLaird([1, 2], [1, value]));
        }

        var result = PooledEstimate.DerSimonianLaird([1, 2], [1, 1]);
        foreach (var level in new[] { 0, 1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => result.GetConfidenceInterval(level));
            Assert.Throws<ArgumentOutOfRangeException>("level", () => result.GetHartungKnappInterval(level));
        }
    }
}
