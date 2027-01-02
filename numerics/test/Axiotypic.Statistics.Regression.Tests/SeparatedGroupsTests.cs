// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Gaussian mixed models whose groups differ by far more than the residuals.</summary>
/// <remarks>
/// The further apart the groups are, the less they say about a slope or about the residual variance. Both then come from the
/// regression within the groups, which gives the expected values. The mean of the predictor differs between the groups, because
/// otherwise the coefficients do not depend on them.
/// </remarks>
public sealed class SeparatedGroupsTests
{
    private static readonly double[] s_x = [0, 1, 2, 2, 3, 5, 6, 1, 4, 5, 7, 8];
    private static readonly double[] s_y = [1, 3, 2, 4, 4, 7, 5, 2, 5, 3, 6, 9];
    private static readonly int[] s_groups = [0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 2];

    private static readonly double[] s_far = [1e7, 5e7, 1e8, 5e8, 1e9, 5e9, 1e10, 5e10, 1e11, 3e11, 5e11, 1e12];
    private static readonly double[] s_near = [1e4, 2e4, 1e5, 3e5, 1e6, 3e6, 1e7, 2e7, 3e7, 1e8, 1e9];

    // Within the groups, the squares of x sum to 42, the products of x and y to 32 and the squares of y to 38.
    private const double Slope = 32.0 / 42;
    private const double Residual = 38 - 32 * Slope;

    public static TheoryData<double> Distances => [1e4, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12];

    [Theory]
    [MemberData(nameof(Distances))]
    public void TheResidualsAreThoseWithinTheGroups(double distance)
    {
        double[] meanX = [1, 4, 5];
        double[] meanY = [2, 5, 5];
        // The spacing of doubles near the largest response is about 1e-15 of the distance.
        var tolerance = Math.Max(1e-3, 5e-15 * distance);
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build();
        var between = new DesignMatrixBuilder().Intercept().Continuous("x", s_x)
            .Continuous("z", Array.ConvertAll(s_groups, g => g == 2 ? 5.0 : g)).Build();
        foreach (var (levels, design, method, factorization) in
            from levels in new double[][] { [3, -1, 7], [-8, -3, 7], [-4, -5, 7] }
            from design in new[] { line, between }
            from method in new[] { MixedModelMethod.RestrictedMaximumLikelihood, MixedModelMethod.MaximumLikelihood }
            from factorization in new[] { MixedModelFactorization.Dense, MixedModelFactorization.Sparse }
            select (levels, design, method, factorization))
        {
            var fit = Fit(Specify(design, Spread(distance, levels: levels), Intercept()), method, factorization);
            // One degree of freedom for each group, and one for the slope if the method allows for it.
            var degrees = s_x.Length - 3 - (method == MixedModelMethod.RestrictedMaximumLikelihood ? 1 : 0);
            Assert.Equal(1, Math.Sqrt(fit.Dispersion / (Residual / degrees)), 0.01);
            Assert.Equal(Slope, fit.Coefficients[1], tolerance);
            for (var i = 0; i < s_x.Length; i++)
            {
                var g = s_groups[i];
                Assert.Equal(s_y[i] - meanY[g] - Slope * (s_x[i] - meanX[g]), fit.Residuals[i], tolerance);
            }
        }
    }

    [Theory]
    [InlineData(1e4)]
    [InlineData(1e6)]
    [InlineData(1e7)]
    [InlineData(1e8)]
    [InlineData(1e9)]
    [InlineData(1e10)]
    [InlineData(1e11)]
    public void EachGroupCanHaveItsOwnLine(double distance)
    {
        // The steeper lines are also the higher ones. The two effects of a group then have a correlation of 0.99.
        // The squares of the residuals about the three lines sum to 3/2, 7/2 and 112/15. Each line takes two degrees of freedom.
        const double Variance = (3.0 / 2 + 7.0 / 2 + 112.0 / 15) / 6;
        double[] slopes = [2, -1, 4];
        double[] y = [.. Spread(distance).Select((value, i) => value + distance * slopes[s_groups[i]] * s_x[i])];
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build();
        foreach (var (method, factorization) in
            from method in new[] { MixedModelMethod.RestrictedMaximumLikelihood, MixedModelMethod.MaximumLikelihood }
            from factorization in new[] { MixedModelFactorization.Dense, MixedModelFactorization.Sparse }
            select (method, factorization))
        {
            var result = GeneralizedLinearMixedModel.Fit(Specify(line, y, line), method, factorization: factorization);
            if (distance > 1e10 && result.Value is NotConverged)
            {
                // The response can have too few digits left. This is so for about 2% of simulated data like these.
                continue;
            }

            // The search stops when a relative change of the large factor has little effect, and rounding decides where. About 1% of
            // such fits are off by more than 1%.
            Assert.Equal(1, Math.Sqrt(result.GetFitOrThrow().Dispersion / Variance), 0.02);
        }
    }

    [Theory]
    [MemberData(nameof(Distances))]
    public void FarGroupsActAsFixedEffectsForAnotherGrouping(double distance)
    {
        double[] effects = [3, -2, 4, -5];
        double[] y = [.. s_y.Select((value, i) => value + effects[i % 4])];
        double[] Indicator(int group) => Array.ConvertAll(s_groups, g => g == group ? 1.0 : 0);
        var separate = new DesignMatrixBuilder().Intercept().Continuous("x", s_x)
            .Continuous("b", Indicator(1)).Continuous("c", Indicator(2)).Build();
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build();
        var expected = Fit(Cross(new RegressionSpec(separate, Response.Gaussian(y), Link.Identity)));
        var result = GeneralizedLinearMixedModel.Fit(Cross(Specify(line, Spread(distance, y), Intercept())));
        if (distance > 1e7 && result.Value is NotConverged)
        {
            // The response has too few digits left to find the variance of the other grouping to the tolerance.
            return;
        }

        var actual = result.GetFitOrThrow();
        Assert.Equal(1, actual.Dispersion / expected.Dispersion, 0.01);
        Assert.Equal(expected.Coefficients[1], actual.Coefficients[1], 1e-3);
        Assert.Equal(1, actual.Varying[1].Covariance[0, 0] / expected.Varying[0].Covariance[0, 0], 0.01);
    }

    [Fact]
    public void TwoFarGroupingsAreRightOrRefused()
    {
        // Take both groupings out of x and y as fixed effects. Of what is left, the squares of x sum to 1042 / 39, the products of
        // x and y to 28 and the squares of y to 36. Twelve rows less three and three effects and a slope give five degrees of
        // freedom.
        const double CommonSlope = 28 * 39.0 / 1042;
        const double Variance = (36 - 28 * CommonSlope) / 5;
        foreach (var (first, second, factorization) in
            from first in s_far
            from second in s_near
            where second <= first
            from factorization in new[] { MixedModelFactorization.Dense, MixedModelFactorization.Sparse }
            select (first, second, factorization))
        {
            var result = GeneralizedLinearMixedModel.Fit(Specify(first, second), factorization: factorization);
            if (first <= 1e8 && second <= 1e5)
            {
                Assert.IsType<MixedModelFit>(result.Value);
            }

            if (result.Value is MixedModelFit fit)
            {
                Assert.Equal(1, Math.Sqrt(fit.Dispersion / Variance), 0.02);
                Assert.Equal(CommonSlope, fit.Coefficients[1], 1e-3);
            }
        }
    }

    private static MixedModelFit Fit(RegressionSpec spec, MixedModelMethod method = MixedModelMethod.Automatic,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic) =>
        GeneralizedLinearMixedModel.Fit(spec, method, factorization: factorization).GetFitOrThrow();

    // Whole numbers of this size are exact.
    private static double[] Spread(double distance, double[]? y = null, double[]? levels = null)
    {
        levels ??= [3, -1, 7];
        return [.. (y ?? s_y).Select((value, i) => value + distance * levels[s_groups[i]])];
    }

    private static DesignMatrix Intercept() => new DesignMatrixBuilder(s_x.Length).Intercept().Build();

    private static RegressionSpec Specify(DesignMatrix design, double[] y, DesignMatrix varying) =>
        new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(GroupIndex.Create(Series.Create(s_groups, name: "g"), [0, 1, 2]), varying);

    private static RegressionSpec Specify(double first, double second)
    {
        double[] effects = [3, -2, 4, -5];
        double[] y = [.. Spread(first).Select((value, i) => value + second * effects[i % 4])];
        return Cross(Specify(new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build(), y, Intercept()));
    }

    private static RegressionSpec Cross(RegressionSpec spec) =>
        spec.WithVarying(GroupIndex.Create(Series.Create(Enumerable.Range(0, s_x.Length).Select(i => i % 4).ToArray(), name: "h"),
            [0, 1, 2, 3]), Intercept());
}
