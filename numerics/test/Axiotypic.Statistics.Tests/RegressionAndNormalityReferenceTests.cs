// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Checks the recorded SciPy results and the separately published NIST results.</summary>
public sealed class RegressionAndNormalityReferenceTests
{
    private static readonly JsonElement s_scipy = ReferenceFile.Load("regression_normality.json");
    private static readonly JsonElement s_nist = ReferenceFile.Load("nist.json");

    public static TheoryData<string> Regressions => ReferenceFile.Names(s_scipy.GetProperty("regression"));

    public static TheoryData<string> Samples => ReferenceFile.Names(s_scipy.GetProperty("shapiroWilk"));

    public static TheoryData<string> Standards => ReferenceFile.Names(s_nist.GetProperty("regression"));

    [Theory]
    [MemberData(nameof(Regressions))]
    public void Fit_MatchesSciPy(string name)
    {
        var reference = ReferenceFile.Find(s_scipy.GetProperty("regression"), name);
        var x = ReferenceFile.Doubles(reference.GetProperty("x"));
        var y = ReferenceFile.Doubles(reference.GetProperty("y"));

        foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
        {
            var fit = LinearRegression.Fit(x, y, alternative);
            Assert.Equal(fit, LinearRegression.Fit(Series.Create(x), Series.Create(y).AsReadOnly(), alternative));
            Assert.Equal(alternative, fit.Alternative);
            Assert.True(fit.HasIntercept);
            Assert.Equal(x.Length - 2, fit.DegreesOfFreedom);
            AssertCoefficients(reference, fit);
            AssertClose(reference.GetProperty("correlation").GetDouble(), fit.Correlation);
            AssertClose(reference.GetProperty("statistic").GetDouble(), fit.Statistic);
            var p = reference.GetProperty("pValues").GetProperty(alternative.ToString()).GetDouble();
            Assert.Equal(p, fit.PValue, 2e-11 * p);

            foreach (var interval in reference.GetProperty("intervals").EnumerateArray())
            {
                var level = interval.GetProperty("level").GetDouble();
                var (left, right) = fit.GetInterceptConfidenceInterval(level);
                AssertClose(interval.GetProperty("intercept")[0].GetDouble(), left);
                AssertClose(interval.GetProperty("intercept")[1].GetDouble(), right);

                var (lower, upper) = fit.GetSlopeConfidenceInterval(level);
                if (alternative == AlternativeHypothesis.Greater)
                {
                    AssertClose(interval.GetProperty("greater").GetDouble(), lower);
                    Assert.Equal(double.PositiveInfinity, upper);
                }
                else if (alternative == AlternativeHypothesis.Less)
                {
                    Assert.Equal(double.NegativeInfinity, lower);
                    AssertClose(interval.GetProperty("less").GetDouble(), upper);
                }
                else
                {
                    AssertClose(interval.GetProperty("slope")[0].GetDouble(), lower);
                    AssertClose(interval.GetProperty("slope")[1].GetDouble(), upper);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Standards))]
    public void Fit_MatchesNistCertifiedLinearLeastSquares(string name)
    {
        var reference = ReferenceFile.Find(s_nist.GetProperty("regression"), name);
        var x = ReferenceFile.Doubles(reference.GetProperty("x"));
        var y = ReferenceFile.Doubles(reference.GetProperty("y"));
        var includeIntercept = reference.TryGetProperty("intercept", out _);
        var fit = LinearRegression.Fit(x, y, includeIntercept: includeIntercept);

        Assert.Equal(includeIntercept, fit.HasIntercept);
        AssertCoefficients(reference, fit);
        Assert.Equal(reference.GetProperty("df").GetInt32(), fit.DegreesOfFreedom);
        AssertClose(reference.GetProperty("rSquared").GetDouble(), fit.RSquared);
        AssertClose(reference.GetProperty("residualStandardDeviation").GetDouble(), fit.ResidualStandardDeviation);
        AssertClose(reference.GetProperty("fStatistic").GetDouble(), fit.Statistic * fit.Statistic);

        var errors = x.Zip(y, (predictor, response) => response - fit.Predict(predictor));
        AssertClose(reference.GetProperty("residualSumOfSquares").GetDouble(), errors.Sum(e => e * e));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void ShapiroWilk_MatchesSciPy(string name)
    {
        var reference = ReferenceFile.Find(s_scipy.GetProperty("shapiroWilk"), name);
        double[] sample = reference.TryGetProperty("rangeLength", out var count)
            ? [.. Enumerable.Range(0, count.GetInt32()).Select(i => (double)i)]
            : ReferenceFile.Doubles(reference.GetProperty("values"));

        var result = ShapiroWilkTest.Normality(sample);
        Assert.Equal(result, ShapiroWilkTest.Normality(Series.Create(sample).AsReadOnly()));
        // SciPy approximates the normal quantiles for the weights. A small change in W has a larger
        // relative effect on a tail probability.
        Assert.Equal(reference.GetProperty("statistic").GetDouble(), result.Statistic, 1e-9);
        var expected = reference.GetProperty("pValue").GetDouble();
        Assert.Equal(expected, result.PValue, 1e-7 * expected);
    }

    [Fact]
    public void ShapiroWilk_MatchesNistDataplot()
    {
        var reference = s_nist.GetProperty("shapiroWilk");
        var sample = ReferenceFile.Doubles(reference.GetProperty("values"));
        Assert.Equal(195, sample.Length);
        var result = ShapiroWilkTest.Normality(sample);

        // NIST publishes five digits after the decimal point for ZARR13.
        Assert.Equal(reference.GetProperty("statistic").GetDouble(), result.Statistic, 0.000005);
        Assert.Equal(reference.GetProperty("pValue").GetDouble(), result.PValue, 0.000005);
    }

    private static void AssertCoefficients(JsonElement reference, LinearRegressionResult fit)
    {
        AssertClose(reference.GetProperty("slope").GetDouble(), fit.Slope);
        AssertClose(reference.GetProperty("slopeStandardError").GetDouble(), fit.SlopeStandardError);
        if (fit.HasIntercept)
        {
            AssertClose(reference.GetProperty("intercept").GetDouble(), fit.Intercept);
            AssertClose(reference.GetProperty("interceptStandardError").GetDouble(), fit.InterceptStandardError);
        }
        else
        {
            Assert.Equal(0.0, fit.Intercept);
            Assert.True(double.IsNaN(fit.InterceptStandardError));
            Assert.Equal((double.NaN, double.NaN), fit.GetInterceptConfidenceInterval());
        }
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.Equal(expected, actual, 1e-12 * Math.Max(1.0, Math.Abs(expected)));
    }
}
