// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.Statistics;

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

    [Theory]
    [InlineData(31, 0, true, double.NaN)]
    [InlineData(31, 2, true, double.PositiveInfinity)]
    [InlineData(0, 2, false, double.PositiveInfinity)]
    public void DecimalOffsetsLeaveAnExactFitExact(double level, double slope, bool intercept, double statistic)
    {
        // Each response less its offset rounds to the mean of the model. The digits lost there are only the rounding of decimals.
        // If the other term had no effect, its estimate could be about 1e-32, depending on the processor.
        double[] x = [1, 2, 3, 4, 5, 6];
        double[] z = [0, 1, 0, 1, 0, 1];
        double[] offset = [0.4, 0.1, 0.3, 0.3, 0.2, 0.4];
        var means = x.Zip(z, (a, b) => level + slope * (a + b)).ToArray();
        var y = means.Zip(offset, (a, b) => a + b).ToArray();
        Assert.Equal(means, y.Zip(offset, (a, b) => a - b));
        Assert.Contains(y.Zip(offset, GeneralizedLinearModel.SubtractOffset), value => value.Removed != 0);

        var builder = new DesignMatrixBuilder();
        var design = (intercept ? builder.Intercept() : builder).Continuous("x", x).Continuous("z", z).Build();
        var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(offset)));
        Assert.False(fit.KeepsOffsets);
        Assert.Equal(0, fit.ResidualStandardDeviation);
        Assert.Equal(statistic, fit.GetCoefficientTest(intercept ? 1 : 0).Statistic);
        var reduced = Fit(fit.Specification.Without(design.Schema.Term("z")));
        Assert.Throws<InvalidOperationException>(() => fit.CompareNested(reduced));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DecimalOffsetsLeaveAnExactMeanExact(bool constant)
    {
        double[] offset = constant ? [0.1, 0.1, 0.1, 0.1] : [0.1, 0.4, 0.2, 0.3];
        var y = Array.ConvertAll(offset, value => 31 + value);
        Assert.Contains(y.Zip(offset, GeneralizedLinearModel.SubtractOffset), value => value.Removed != 0);
        var fit = Fit(new RegressionSpec(new DesignMatrixBuilder(4).Intercept().Build(), Response.Gaussian(y), Link.Identity,
            Offset.Fixed(offset)));
        Assert.Equal(31, fit.Coefficients[0]);
        Assert.Equal(0, fit.ResidualStandardDeviation);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1L << 52)]
    public void AConstantOffsetCanHideDifferencesBetweenResponses(double offset)
    {
        // The sum of 2⁵² + 1 and 2⁵² rounds to 2⁵³, so the responses then all look the same.
        var fit = Fit(new RegressionSpec(new DesignMatrixBuilder().Intercept().Continuous("x", [0, 0, 1, 1]).Build(),
            Response.Gaussian([Large, Large + 1, Large, Large + 1]), Link.Identity,
            Offset.Fixed([-offset, -offset, -offset, -offset])));
        Assert.Equal(1, fit.ResidualSumOfSquares, 1e-14);
        Assert.Equal(offset != 1, fit.KeepsOffsets);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1L << 53)]
    public void ALargePartOfEveryOffsetDoesNotHideAnEffect(double shared)
    {
        // The step cancels in each row, but makes the ranges of the responses and the offsets 2²⁶ times as large as the effect.
        const double Step = 1 << 26;
        var response = Response.Gaussian([0, 0.125, Step, Step + 0.375]);
        var offset = Offset.Fixed([shared, shared, shared + Step, shared + Step]);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0, 1, 0, 1]).Build();
        var fit = Fit(new RegressionSpec(design, response, Link.Identity, offset));
        Assert.Equal(0.25, fit.Coefficients[1], 1e-14);
        Assert.Equal(1.0 / 32, fit.ResidualSumOfSquares, 1e-15);
        Assert.Equal(2, fit.GetCoefficientTest(1).Statistic, 1e-13);
        var reduced = Fit(fit.Specification.Without(design.Schema.Term("x")));
        Assert.Equal(3.0 / 32, reduced.ResidualSumOfSquares, 1e-15);
        Assert.Equal(4, fit.CompareNested(reduced).Statistic, 1e-13);
    }

    [Fact]
    public void TypedDecimalsLeaveAnExactFitExact()
    {
        // Typed numbers need not be the sums that a program calculates. The double -0.3 is not the rounded sum of -1 and 0.7.
        double[] x = [0, 0.5, -1, 1, 1.5, 2];
        double[] y = [1.2, 2.1, -0.3, 3.4, 4.3, 5.6];
        double[] offset = [0.2, 0.1, 0.7, 0.4, 0.3, 0.6];
        var means = Array.ConvertAll(x, value => 1 + 2 * value);
        Assert.Equal(means, y.Zip(offset, (a, b) => a - b));
        Assert.NotEqual(y, means.Zip(offset, (a, b) => a + b));
        var fit = Fit(new RegressionSpec(new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(),
            Response.Gaussian(y), Link.Identity, Offset.Fixed(offset)));
        Assert.Equal(0, fit.ResidualStandardDeviation);
        Assert.Equal(double.PositiveInfinity, fit.GetCoefficientTest(1).Statistic);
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

    [Theory]
    [InlineData(0)]
    [InlineData(0.375)]
    [InlineData(1L << 48)]
    [InlineData(Large)]
    [InlineData(1L << 56)]
    public void AConstantOffsetDoesNotChangeAComparisonWithAnIntercept(double offset)
    {
        // A double near 2⁵⁶ is a multiple of 16, so each response less the offset has the same double.
        var fit = Fit(new RegressionSpec(new DesignMatrixBuilder().Intercept().Continuous("x", [0, 0, 1, 1]).Build(),
            Response.Gaussian([0, 1, 2, 3]), Link.Identity, Offset.Fixed([offset, offset, offset, offset])));
        var reduced = Fit(fit.Specification.Without(fit.Schema.Term("x")));
        Assert.Equal(5, reduced.ResidualSumOfSquares, 1e-13);
        Assert.Equal(8, fit.CompareNested(reduced).Statistic, 1e-12);
        foreach (var scheme in Enum.GetValues<PermutationScheme>())
        {
            var test = RegressionPermutationTest.Compare(reduced, fit.Specification, 24, 3, scheme: scheme,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(8, test.Statistic, 1e-12);
            Assert.Equal(8, test.Extreme);
        }

        var simulated = ParametricBootstrapTest.Compare(reduced, fit, 99, 3, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(8, simulated.Statistic, 1e-12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Large + 8)]
    public void BothFitsOfAComparisonKeepTheSameDigits(double origin)
    {
        // The residuals of the smaller model are 13 times as long, so the lost digits matter only to the larger one.
        double[] x = [0, 0, 1, 1];
        var design = new DesignMatrixBuilder().Intercept().Continuous("z", [0, 1, 1, 0]).Continuous("x", x).Build();
        var fit = Fit(new RegressionSpec(design, Response.Gaussian([origin + 2, origin - 2, origin + 53, origin + 49]),
            Link.Identity, Offset.Fixed(Array.ConvertAll(x, value => 0.25 * value))));
        var reduced = Fit(fit.Specification.Without(design.Schema.Term("x")));
        Assert.False(reduced.KeepsOffsets);
        Assert.Equal(origin != 0, fit.KeepsOffsets);
        Assert.Equal(160.97265625, fit.CompareNested(reduced).Statistic, 1e-10);
        Assert.Equal(160.97265625, Math.Pow(fit.GetCoefficientTest(2).Statistic, 2), 1e-10);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APairsBootstrapKeepsTheFractionsOfAnOffset(bool intercept)
    {
        // Without an intercept, the rounding of the responses is nearly as large as the standard error.
        var expected = Resample(0);
        var actual = Resample(Large);
        Assert.Equal(expected.Estimate, actual.Estimate, 1e-12);
        Assert.Equal(expected.Lower, actual.Lower, 1e-12);
        Assert.Equal(expected.Upper, actual.Upper, 1e-12);
        Assert.Equal(expected.StandardError, actual.StandardError, 1e-12);

        BootstrapResult Resample(double origin)
        {
            var index = Enumerable.Range(0, 24).ToArray();
            var builder = new DesignMatrixBuilder();
            var design = (intercept ? builder.Intercept() : builder.Continuous("one", Array.ConvertAll(index, _ => 1.0)))
                .Continuous("x", Array.ConvertAll(index, i => i % 2.0)).Build();
            var fit = Fit(new RegressionSpec(design,
                Response.Gaussian(Array.ConvertAll(index, i => origin + 8 + i % 2 + (i < 4 ? 1 : 0))), Link.Identity,
                Offset.Fixed(Array.ConvertAll(index, i => (i < 4 ? 0.375 : -0.125) - 0.25 * (i % 2)))));
            return PairsBootstrap.ConfidenceIntervals(fit, 199, 3, cancellationToken: TestContext.Current.CancellationToken).Intervals[1];
        }
    }

    [Fact]
    public void AFitWithoutAnInterceptKeepsTheFractionsOfAnOffset()
    {
        // The response less the offset is on a line. A double can hold 2⁵⁰ - 0.375 but not 2⁵² - 0.375, and there the residuals
        // are only the rounding of the coefficients.
        double[] x = [0, 1, 2, 3, 0, 1, 2, 3];
        var exact = FitLine(1L << 50);
        Assert.Equal(5, exact.Coefficients[1], 1e-12);
        Assert.Equal(0, exact.ResidualSumOfSquares);
        var rounded = FitLine(Large);
        Assert.Equal(5, rounded.Coefficients[1], 1e-12);
        Assert.Throws<InvalidOperationException>(() => rounded.GetCoefficientTest(1));

        // Two rows leave no residual degrees of freedom.
        var saturated = Fit(new RegressionSpec(Ones([0, 1]), Response.Gaussian([Large, Large + 1]), Link.Identity,
            Offset.Fixed([0.375, 0.125])));
        Assert.Equal(1.25, saturated.Coefficients[1], 1e-12);

        GaussianFit FitLine(double origin) => Fit(new RegressionSpec(Ones(x),
            Response.Gaussian(Array.ConvertAll(x, value => origin + 5 * value)), Link.Identity,
            Offset.Fixed(Array.ConvertAll(x, _ => 0.375))));

        static DesignMatrix Ones(double[] x) =>
            new DesignMatrixBuilder().Continuous("one", Array.ConvertAll(x, _ => 1.0)).Continuous("x", x).Build();
    }

    private static GaussianFit Fit(RegressionSpec spec) => GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

    private static DesignMatrix Design() =>
        new DesignMatrixBuilder().Intercept().Continuous("x", _x).Continuous("z", _z).Build();

    private static RegressionSpec Specify(double origin) => new(Design(),
        Response.Gaussian(Array.ConvertAll<double, double>([3, 3, 2, 3, 5, 1], value => origin + value)), Link.Identity,
        Offset.Fixed(Array.ConvertAll(_z, value => 0.375 * value)));
}
