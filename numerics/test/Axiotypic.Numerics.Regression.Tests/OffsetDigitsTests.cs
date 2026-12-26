// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Gaussian fits whose response is so large that it cannot hold a fraction after an offset is subtracted.</summary>
/// <remarks>
/// The responses are whole numbers and the offsets are eighths, so every one is exact. The models contain a constant, so only
/// the intercept depends on the origin. The exact values come from rational arithmetic in Python.
/// </remarks>
public sealed class OffsetDigitsTests
{
    private const double Large = 1L << 52;

    private static readonly double[] _x = [0, 0, 0, 1, 1, 2];
    private static readonly double[] _z = [0, 0, 0, 1, 1, 0];

    [Theory]
    [InlineData(0)]
    [InlineData(1L << 50)]
    [InlineData(Large)]
    [InlineData(-Large)]
    public void AFitKeepsTheFractionsOfAnOffset(double origin)
    {
        var fit = Fit(Specify(origin));
        var reduced = Fit(fit.Specification.Without(fit.Schema.Term("z")));
        Assert.Equal(43.0 / 24, fit.Coefficients[2], 1e-14);
        Assert.Equal(Math.Sqrt(8.0 / 9), fit.ResidualStandardDeviation, 1e-14);
        Assert.Equal(4.33359375, fit.CompareNested(reduced).Statistic, 1e-13);
        Assert.Equal(4.33359375, Math.Pow(fit.GetCoefficientTest(2).Statistic, 2), 1e-13);
        Assert.Equal(Fit(Specify(0)).Residuals.ToArray(), fit.Residuals.ToArray(), (a, b) => Math.Abs(a - b) < 1e-14);
        Assert.False(fit.IsCorrected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Large)]
    public void RoundingDoesNotMakeAFitExact(double origin)
    {
        // At 2⁵², each response less its offset rounds back to the response, which is on a line.
        var fit = Line(origin, [0, 1, 2, 3], [0.375, 0.125, 0.25, 0.125]);
        Assert.Equal(1.0625, fit.Coefficients[1], 1e-14);
        Assert.Equal(3.0 / 128, fit.ResidualSumOfSquares, 1e-14);

        // Without residual degrees of freedom, nothing says how large an error matters.
        Assert.Equal(1.25, Line(origin, [0, 1], [0.375, 0.125]).Coefficients[1], 1e-14);

        static GaussianFit Line(double origin, double[] x, double[] offset) => Fit(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(),
            Response.Gaussian(Array.ConvertAll(x, value => origin + value)), Link.Identity, Offset.Fixed(offset)));
    }

    [Fact]
    public void AnOffsetThatLosesLittleDoesNotChangeTheFit()
    {
        // The rounding of these differences is about 1e-14 residual standard deviations.
        double[] y = [103.1, 102.7, 102.2, 103.3, 105.9, 101.4];
        var offset = Array.ConvertAll(_x, value => 0.137 * (1 + value));
        var design = Design();
        var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(offset)));
        var rounded = Fit(new RegressionSpec(design, Response.Gaussian(y.Zip(offset, (a, b) => a - b).ToArray()), Link.Identity));
        Assert.False(fit.KeepsOffsets);
        Assert.Equal(rounded.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Assert.Equal(rounded.Residuals, fit.Residuals);
        Assert.Equal(rounded.ResidualStandardDeviation, fit.ResidualStandardDeviation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1 << 20)]
    [InlineData(1 << 30)]
    [InlineData(Large)]
    [InlineData(-Large)]
    public void PermutedResponsesKeepTheirTies(double origin)
    {
        // The smaller model and the offset are constant in each block, so all 576 orders are valid. Many have the same F. Near a
        // million, a response less 0.1 already has another rounding for each response, which can break these ties.
        double[] block = [0, 0, 0, 0, 1, 1, 1, 1];
        double[] x = [0, 1, 2, 1, 2, 0, 1, 1];
        double[] y = [0, 2, 1, 3, 1, 1, 3, 0];
        var design = new DesignMatrixBuilder().Intercept().Continuous("block", block).Continuous("x", x).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(y, value => origin + value)), Link.Identity,
            Offset.Fixed(Array.ConvertAll(block, value => 0.1 + 0.2 * value)));
        var test = RegressionPermutationTest.Compare(Fit(spec.Without(design.Schema.Term("x"))), spec, 576, 3,
            Array.ConvertAll(block, value => (int)value), PermutationScheme.ExchangeableResponses,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(test.IsExact);
        Assert.Equal(488, test.Extreme);
    }

    [Fact]
    public void APairsBootstrapKeepsTheFractionsOrRefuses()
    {
        var expected = Resample(0, intercept: true);
        var actual = Resample(Large, intercept: true);
        Assert.Equal(expected.Lower, actual.Lower, 1e-12);
        Assert.Equal(expected.Upper, actual.Upper, 1e-12);
        Assert.Equal(expected.StandardError, actual.StandardError, 1e-12);

        // Without an intercept, the solver subtracts no origin, and each refit has one number for a coefficient.
        Assert.Equal(expected.Lower, Resample(0, intercept: false).Lower, 1e-12);
        Assert.Throws<InvalidOperationException>(() => Resample(Large, intercept: false));

        static BootstrapResult Resample(double origin, bool intercept)
        {
            var x = Enumerable.Range(0, 24).Select(i => (double)(i % 4)).ToArray();
            var builder = new DesignMatrixBuilder();
            var design = (intercept ? builder.Intercept() : builder.Continuous("one", Array.ConvertAll(x, _ => 1.0)))
                .Continuous("x", x).Build();
            var y = Enumerable.Range(0, 24).Select(i => origin + i * 7 % 5).ToArray();
            var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity,
                Offset.Fixed(Array.ConvertAll(x, value => 0.375 * value))));
            return PairsBootstrap.ConfidenceIntervals(fit, 199, 3, cancellationToken: TestContext.Current.CancellationToken).Intervals[1];
        }
    }

    private static GaussianFit Fit(RegressionSpec spec) => GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

    private static DesignMatrix Design() =>
        new DesignMatrixBuilder().Intercept().Continuous("x", _x).Continuous("z", _z).Build();

    private static RegressionSpec Specify(double origin) => new(Design(),
        Response.Gaussian(Array.ConvertAll<double, double>([3, 3, 2, 3, 5, 1], value => origin + value)), Link.Identity,
        Offset.Fixed(Array.ConvertAll(_z, value => 0.375 * value)));
}
