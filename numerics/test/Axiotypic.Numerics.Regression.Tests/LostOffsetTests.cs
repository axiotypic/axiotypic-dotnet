// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Gaussian fits whose responses are so large that a response less its offset is not a double.</summary>
/// <remarks>
/// Every model has an intercept, so no test depends on a constant that is added to the responses. The exact statistics come
/// from rational arithmetic in Python on the same doubles.
/// </remarks>
public sealed class LostOffsetTests
{
    // The model with s_time and s_odd for s_score less s_tenths. The tests are of s_odd, and the interval is for 95%.
    private const double ExactF = 2.5013227903329613;
    private const double ExactT = 1.581557077798004;
    private const double ExactFromOne = 0.8393738681050859;
    private const double ExactRobust = 1.3854512970688322;
    private const double ExactOverall = 3.1912825601587698;
    private const double ExactDeviation = 2.3091146749372546;
    private const double ExactRSquared = 0.4149220283090071;
    private const double ExactLower = -0.9170243627912158;
    private const double ExactUpper = 5.178929124695978;

    private static readonly double[] s_time = [.. Enumerable.Range(0, 12).Select(i => (double)i)];
    private static readonly double[] s_odd = [.. s_time.Select(i => i % 2)];
    private static readonly double[] s_score = [3, 3, 4, 3, 5, 11, 2, 8, 5, 5, 5, 10];
    private static readonly double[] s_tenths = [.. s_time.Select(i => 7 * i % 10 / 10)];

    [Theory]
    [InlineData(0)]
    [InlineData(47)]
    [InlineData(50)]
    [InlineData(51)]
    [InlineData(52)]
    public void ANestedComparisonDoesNotDependOnAConstant(int exponent)
    {
        double[] x = [0, 0, 0, 1, 1, 2];
        double[] z = [0, 0, 0, 1, 1, 0];
        var fit = Fit(x, z, Add(exponent, [3, 3, 2, 3, 5, 1]), [.. z.Select(value => 0.375 * value)]);
        Assert.Equal(4.33359375, fit.CompareNested(Reduce(fit)).Statistic, 1e-12);
    }

    [Theory]
    [InlineData(47, 1)]
    [InlineData(48, 1)]
    [InlineData(50, 1)]
    [InlineData(52, 1)]
    [InlineData(52, -1)]
    public void EveryTestUsesTheLostDigits(int exponent, int sign)
    {
        var fit = Fit(s_time, s_odd, [.. s_score.Select(value => (sign * Math.ScaleB(1, exponent)) + value)], s_tenths);
        Assert.True(fit.RestoresOffset);
        AssertExact(fit);
        AssertExact(Reload(fit));
        Assert.Equal(ExactF, fit.CompareNested(Reduce(fit)).Statistic, 1e-9);
        if (exponent == 47)
        {
            // HC3 has a check of its own, which refuses larger responses whether or not they have an offset.
            Assert.Equal(ExactRobust, fit.WithErrors(ErrorMethod.UnequalVariance()).GetCoefficientTest(2).Statistic, 1e-9);
        }

        static void AssertExact(GaussianFit fit)
        {
            var odd = Contrast.ForTerm(fit.Schema.Term("z"));
            Assert.Equal(ExactT, fit.GetCoefficientTest(2).Statistic, 1e-9);
            Assert.Equal(ExactF, fit.WaldTest(odd.EqualTo()).Statistic, 1e-9);
            Assert.Equal(ExactFromOne, fit.TTest(odd.EqualTo([1])).Statistic, 1e-9);
            Assert.Equal(ExactOverall, fit.OverallTest!.Value.Statistic, 1e-9);
            Assert.Equal(ExactDeviation, fit.ResidualStandardDeviation, 1e-9);
            Assert.Equal(ExactRSquared, fit.RSquared, 1e-9);
            var interval = fit.Estimate(odd)[0].GetConfidenceInterval();
            Assert.Equal(ExactLower, interval.Lower, 1e-9);
            Assert.Equal(ExactUpper, interval.Upper, 1e-9);
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(46)]
    public void AFitKeepsItsBitsIfTheLostDigitsAreShort(int exponent)
    {
        // Without the lost digits, a fit has the same bits as one to the rounded differences.
        var y = Add(exponent, s_score);
        var fit = Fit(s_time, s_odd, y, s_tenths);
        var plain = Fit(s_time, s_odd, [.. y.Zip(s_tenths, (value, offset) => value - offset)]);
        Assert.InRange(fit.LostOffset, double.Epsilon, RegressionFit.LargestMovement);
        Assert.False(fit.RestoresOffset);
        Assert.All(Enumerable.Range(0, 3), j => Assert.Equal(plain.Coefficients[j], fit.Coefficients[j]));
        Assert.Equal(plain.GetCoefficientTest(2), fit.GetCoefficientTest(2));
        Assert.Equal(plain.OverallTest, fit.OverallTest);
        Assert.Equal(plain.CompareNested(Reduce(plain)), fit.CompareNested(Reduce(fit)));
        Assert.Equal(ExactT, fit.GetCoefficientTest(2).Statistic, 0.01);
    }

    [Theory]
    [InlineData(1 << 20, 50)]
    [InlineData(1 << 24, 50)]
    [InlineData(1 << 24, 52)]
    public void ASteepSlopeDoesNotHideTheLostDigits(double slope, int exponent)
    {
        var fit = Fit(s_time, s_odd, Add(exponent, [.. s_score.Select((value, i) => (slope * i) + value)]), s_tenths);
        Assert.Equal(ExactT, fit.GetCoefficientTest(2).Statistic, 1e-6);
        Assert.Equal(ExactF, fit.CompareNested(Reduce(fit)).Statistic, 1e-6);
    }

    [Fact]
    public void RoundingDoesNotMakeANoisyFitPerfect()
    {
        // Doubles of this size are one apart, so each response less its offset is on the line again.
        double[] x = [0, 1, 2, 3, 4, 5];
        double[] z = [0, 1, 0, 1, 0, 1];
        double[] offset = [0.1, 0.4, 0.2, 0.3, 0.4, 0.1];
        var y = Add(52, [.. x.Select(value => 2 * value)]);
        Assert.Equal(y, y.Zip(offset, (value, part) => value - part));

        var fit = Fit(z, x, y, offset);
        Assert.Equal(0.17638342073763938, fit.ResidualStandardDeviation, 1e-9);
        Assert.Equal(45.355736761107266, fit.GetCoefficientTest(2).Statistic, 1e-6);
        Assert.Equal(-0.2213133340689952, fit.GetCoefficientTest(1).Statistic, 1e-9);
    }

    [Theory]
    [InlineData(0, double.NaN)]
    [InlineData(2, double.PositiveInfinity)]
    public void APerfectFitStaysPerfect(double slope, double statistic)
    {
        // The digits that the subtraction loses are only the rounding of the decimal numbers.
        double[] x = [0, 1, 2, 3, 4, 5];
        double[] offset = [0.1, 0.4, 0.2, 0.3, 0.4, 0.1];
        var trend = x.Select(value => 31 + (slope * value)).ToArray();
        var y = trend.Zip(offset, (value, part) => value + part).ToArray();
        Assert.Equal(trend, y.Zip(offset, (value, part) => value - part));
        Assert.Contains(y.Zip(offset, GeneralizedLinearModel.GetRemoved), value => value != 0);

        var fit = Fit(x, [0, 1, 0, 1, 0, 1], y, offset);
        Assert.Equal(0, fit.ResidualStandardDeviation);
        Assert.Equal(statistic, fit.GetCoefficientTest(1).Statistic);
    }

    [Fact]
    public void ErrorsOfQuietRowsUseTheLostDigits()
    {
        // Ten noisy rows set the residual variance, so the lost digits are short for the fit. They are not short for the
        // forty quiet rows, which alone decide the slope and its robust error.
        var rows = Enumerable.Range(0, 50).ToArray();
        var noisy = rows.Select(i => i < 40 ? 0.0 : 1).ToArray();
        var time = rows.Select(i => i < 40 ? (double)i : 0).ToArray();
        var offset = rows.Select(i => 7 * i % 10 / 10.0).ToArray();
        var y = Add(46, [.. rows.Select(i => i < 40 ? ((((i * i * 7) + (3 * i)) % 5) + (i / 4.0)) / 8 : 100.0 * (((i * i * 3) + i) % 7))]);
        var fit = Fit(noisy, time, y, offset);
        Assert.False(fit.RestoresOffset);

        const double Exact = 7.358915327261943;
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance());
        var slope = Contrast.ForTerm(fit.Schema.Term("z"));
        Assert.Equal(Exact, errors.GetCoefficientTest(2).Statistic, 1e-9);
        Assert.Equal(Exact, errors.TTest(slope.EqualTo()).Statistic, 1e-9);
        Assert.Equal(Exact * Exact, errors.WaldTest(slope.EqualTo()).Statistic, 1e-8);
    }

    [Theory]
    [InlineData(47)]
    [InlineData(50)]
    [InlineData(52)]
    public void APairsBootstrapDoesNotDependOnAnOffsetThatTheModelContains(int exponent)
    {
        // The model contains time, so the offset changes only its coefficient. Each response is exact, so the fit without the
        // offset has no lost digits.
        var y = Add(exponent, s_score);
        var expected = Resample(Fit(s_time, s_odd, y));
        var actual = Resample(Fit(s_time, s_odd, y, [.. s_time.Select(i => 0.3 * i)]));
        Assert.Equal(expected.Lower, actual.Lower, 1e-9);
        Assert.Equal(expected.Upper, actual.Upper, 1e-9);
        Assert.Equal(expected.StandardError, actual.StandardError, 1e-9);
    }

    [Theory]
    [InlineData(47)]
    [InlineData(50)]
    public void AParametricBootstrapUsesTheLostDigits(int exponent)
    {
        var fit = Fit(s_time, s_odd, Add(exponent, s_score), s_tenths);
        var test = ParametricBootstrapTest.Compare(Reduce(fit), fit, 999, 3, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(ExactF, test.Statistic, 1e-9);
        Assert.Equal(0, test.Failed);

        // The F test is exact for this model, so the bootstrap must be near it.
        var p = new FDistribution(1, 9).UpperProbability(ExactF);
        Assert.InRange(test.PValue, p - (4 * Math.Sqrt(p * (1 - p) / 999)), p + (4 * Math.Sqrt(p * (1 - p) / 999)));
    }

    [Theory]
    [InlineData(44, false)]
    [InlineData(50, true)]
    public void APairsBootstrapWithoutAnInterceptRefusesLostDigits(int exponent, bool refused)
    {
        // Without an origin, the coefficients of a refit have no room for the lost digits.
        var design = new DesignMatrixBuilder().Continuous("constant", [.. s_time.Select(_ => 1.0)])
            .Continuous("x", s_time).Continuous("z", s_odd).Build();
        var fit = Fit(design, Add(exponent, s_score), s_tenths);
        Assert.Equal(ExactT, fit.GetCoefficientTest(2).Statistic, 0.01);
        if (refused)
        {
            Assert.Throws<InvalidOperationException>(() => Resample(fit));
            return;
        }

        var near = Resample(Fit(s_time, s_odd, s_score, s_tenths));
        Assert.Equal(near.Lower, Resample(fit).Lower, 0.01 * near.StandardError);
    }

    [Theory]
    [InlineData(PermutationScheme.FreedmanLane, 47)]
    [InlineData(PermutationScheme.FreedmanLane, 52)]
    [InlineData(PermutationScheme.ExchangeableResponses, 30)]
    [InlineData(PermutationScheme.ExchangeableResponses, 40)]
    [InlineData(PermutationScheme.ExchangeableResponses, 52)]
    public void APermutationTestCountsTies(PermutationScheme scheme, int exponent)
    {
        // Of the 216 orders, 176 have at least the observed statistic, and 48 of those equal it. Far fewer lost digits than
        // would change the statistic can break such a tie.
        double[] block = [0, 0, 0, 1, 1, 1, 3, 3, 3];
        double[] last = [0, 0, 1, 0, 0, 1, 0, 0, 1];
        double[] offset = [0.1, 0.1, 0.1, 0.3, 0.3, 0.3, 0.7, 0.7, 0.7];
        var fit = Fit(block, last, Add(exponent, [4, 0, 2, 5, 2, 3, 3, 1, 4]), offset);
        var test = RegressionPermutationTest.Compare(Reduce(fit), fit.Specification, 216, 1, [0, 0, 0, 1, 1, 1, 2, 2, 2], scheme,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(test.IsExact);
        Assert.Equal(0.15613382899628253, test.Statistic, 1e-9);
        Assert.Equal(176, test.Extreme);
    }

    private static double[] Add(int exponent, double[] values) => [.. values.Select(value => Math.ScaleB(1, exponent) + value)];

    private static GaussianFit Fit(double[] x, double[] z, double[] y, double[]? offset = null) =>
        Fit(new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("z", z).Build(), y, offset);

    private static GaussianFit Fit(DesignMatrix design, double[] y, double[]? offset) => GeneralizedLinearModel.FitGaussian(
        new RegressionSpec(design, Response.Gaussian(y), Link.Identity, offset is null ? null : Offset.Fixed(offset))).GetFitOrThrow();

    private static GaussianFit Reduce(GaussianFit fit) =>
        GeneralizedLinearModel.FitGaussian(fit.Specification.Without(fit.Schema.Term("z"))).GetFitOrThrow();

    private static BootstrapResult Resample(GaussianFit fit) => PairsBootstrap.ConfidenceIntervals(fit, 199, 3,
        Contrast.ForTerm(fit.Schema.Term("z")), cancellationToken: TestContext.Current.CancellationToken).Intervals[0];

    private static GaussianFit Reload(GaussianFit fit)
    {
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        return GeneralizedLinearModel.Load<GaussianFit>(stream);
    }
}
