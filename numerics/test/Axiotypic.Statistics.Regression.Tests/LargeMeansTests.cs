// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Resampling tests of Gaussian models whose means are so large that a double cannot hold their fractions.</summary>
/// <remarks>
/// The responses are whole numbers of about 2⁵², so every one is exact. Both models contain the origin, so no statistic
/// depends on it. But the means of the reduced model are not whole. A response that is made from them rounds them, and the
/// rounded means contain part of the term that is tested. The exact statistics come from rational arithmetic in Python.
/// </remarks>
public sealed class LargeMeansTests
{
    private const int Rows = 1200;
    private const double Large = 1L << 52;

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Large, 0, true)]
    [InlineData(-Large, 0, true)]
    [InlineData(0, Large, true)]
    [InlineData(0, Large, false)]
    [InlineData(Large, 3, true)]
    public void AParametricBootstrapDoesNotDependOnTheOrigin(double shift, double offset, bool intercept)
    {
        const double Exact = 2.16260162601626;
        var expected = Compare(0, 0, true);
        var actual = Compare(shift, offset, intercept);
        Assert.Equal(Exact, actual.Statistic, 1e-9);
        Assert.Equal(0, actual.Failed);
        Assert.Equal(expected.PValue, actual.PValue);
        Assert.All(expected.Replicates.Zip(actual.Replicates),
            pair => Assert.Equal(pair.First.Statistic, pair.Second.Statistic, 1e-9));

        // The F test is exact for this model, so the bootstrap must be near it.
        var p = new FDistribution(1, Rows - 3).UpperProbability(Exact);
        Assert.InRange(Math.Abs(actual.PValue - p), 0, 5 * Math.Sqrt(p * (1 - p) / 199));

        static ParametricBootstrapTest Compare(double shift, double offset, bool intercept)
        {
            var (reduced, full) = Fit(i => i / 400, Score, shift, offset, intercept);
            return ParametricBootstrapTest.Compare(reduced, full, 199, 3, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(41, false)]
    [InlineData(42, true)]
    public void SimulatedResponsesHoldTheMeansUntilRoundingCouldMatter(int exponent, bool lost)
    {
        // The residual standard deviation is 1.13, so the means could move by 0.0068 of it at 2⁴¹ and by twice that at 2⁴².
        var (reduced, full) = Fit(i => i / 400, Score, Math.ScaleB(1, exponent), 0, intercept: true);
        Assert.Equal(lost, reduced.LosesMeans);
        var test = ParametricBootstrapTest.Compare(reduced, full, 5, 3, cancellationToken: TestContext.Current.CancellationToken);
        for (var i = 0; i < 5; i++)
        {
            var rng = new Philox(((UInt128)0x42535450 << 96) | 3, (uint)i);
            var response = Response.Gaussian(Array.ConvertAll(reduced.FittedValues.ToArray(), mean => Math.FusedMultiplyAdd(
                reduced.ResidualStandardDeviation, NormalDistribution.Standard.Sample(rng), lost ? 0 : mean)));
            var small = GeneralizedLinearModel.FitGaussian(reduced.Specification.WithResponse(response)).GetFitOrThrow();
            var large = GeneralizedLinearModel.FitGaussian(full.Specification.WithResponse(response)).GetFitOrThrow();
            Assert.Equal(large.CompareNested(small).Statistic, test.Replicates[i].Statistic);
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Large, 0, true)]
    [InlineData(0, Large, true)]
    [InlineData(0, Large, false)]
    [InlineData(Large, 3, true)]
    public void FreedmanLaneDoesNotDependOnTheOrigin(double shift, double offset, bool intercept)
    {
        // The errors of e[j] - e[i] average out over groups of equal size, but not over these.
        const double Exact = 6.04863669859985;
        var expected = Compare(0, 0, true);
        var actual = Compare(shift, offset, intercept);
        Assert.Equal(Exact, actual.Statistic, 1e-9);
        Assert.Equal(expected.PValue, actual.PValue);
        Assert.All(expected.Statistics.Zip(actual.Statistics), pair => Assert.Equal(pair.First, pair.Second, 1e-9));

        RegressionPermutationTest Compare(double shift, double offset, bool intercept)
        {
            int[] first = [0, 800, 1100];
            int[] often = [0, 6, 8];
            var (reduced, full) = Fit(Group, i => (i % 2 == 0 ? 1 : -1) + ((i - first[Group(i)]) / 2 % 10 < often[Group(i)] ? 1 : 0),
                shift, offset, intercept);
            return RegressionPermutationTest.Compare(reduced, full.Specification, 199, 3, scheme: PermutationScheme.FreedmanLane,
                cancellationToken: TestContext.Current.CancellationToken);
        }

        static int Group(int row) => row < 800 ? 0 : row < 1100 ? 1 : 2;
    }

    [Fact]
    public void TheFractionsOfAnOffsetStayInTheObservedStatistic()
    {
        // A double near 2⁵² cannot hold a response less 0.375.
        double[] y = [3, 3, 2, 3, 5, 1];
        double[] x = [0, 0, 0, 1, 1, 2];
        double[] z = [0, 0, 0, 1, 1, 0];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("z", z).Build();
        var (order, simulated) = Compare(0);
        var (largeOrder, largeSimulated) = Compare(Large);

        Assert.Equal(4.33359375, order.Statistic, 1e-12);
        Assert.Equal(4.33359375, largeOrder.Statistic, 1e-12);
        Assert.Equal(96, order.Extreme);
        Assert.Equal(96, largeOrder.Extreme);
        Assert.Equal(4.33359375, simulated.Statistic, 1e-12);
        Assert.Equal(4.33359375, largeSimulated.Statistic, 1e-12);
        Assert.Equal(simulated.PValue, largeSimulated.PValue);

        (RegressionPermutationTest, ParametricBootstrapTest) Compare(double shift)
        {
            var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(y, value => shift + value)), Link.Identity,
                Offset.Fixed(Array.ConvertAll(z, value => 0.375 * value)));
            var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term("z"))).GetFitOrThrow();
            var full = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
            return (RegressionPermutationTest.Compare(reduced, spec, 720, 3, scheme: PermutationScheme.FreedmanLane,
                    cancellationToken: TestContext.Current.CancellationToken),
                ParametricBootstrapTest.Compare(reduced, full, 999, 3, cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Theory]
    [InlineData(new double[] { 1, 3, 1, 0, 2, 1 }, 0.6 / 7, 600)]
    [InlineData(new double[] { 0, 1, 3, 2, 5, 4 }, 3.0 / 11, 492)]
    [InlineData(new double[] { 0, 0, 0, 2, 2, 1 }, double.PositiveInfinity, 12)]
    public void EveryOrderOfRepeatedResponsesKeepsItsTies(double[] y, double statistic, int extreme)
    {
        // Rounding breaks ties long before it could look like the tested term. The counts come from rational arithmetic.
        foreach (var exponent in new[] { 0, 10, 12, 13, 20, 24, 27, 30, 34, 41, 42, 52 })
        {
            var (reduced, full) = FitSix(y, Math.ScaleB(1, exponent));
            var test = RegressionPermutationTest.Compare(reduced, full.Specification, 720, 3, scheme: PermutationScheme.FreedmanLane,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(test.IsExact);
            Assert.Equal(statistic, test.Statistic, 1e-12);
            Assert.Equal(test.Statistic, test.Statistics[0]);
            Assert.Equal(extreme, test.Extreme);
        }
    }

    [Theory]
    [InlineData(12, false)]
    [InlineData(13, true)]
    public void PermutedResponsesHoldTheMeansUntilRoundingCouldBreakATie(int exponent, bool lost)
    {
        // The residual standard deviation of the full model is 1.25, so the means could move by 8.9e-13 of it at 2¹².
        var (reduced, full) = FitSix([1, 3, 1, 0, 2, 1], Math.ScaleB(1, exponent));
        Assert.Equal(lost, reduced.GetMeanRounding(full.Sigma) > StatisticTies.LargestPermutationError);
        var test = RegressionPermutationTest.Compare(reduced, full.Specification, 720, 3, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        var response = lost ? RegressionFit.SubtractMeans(reduced.Specification, reduced.Coefficients)
            : (GaussianResponse)reduced.Specification.Response;
        var residuals = Refit(reduced, response).Residuals.ToArray();

        // The second order only swaps the first two rows.
        var values = response.Values.ToArray();
        values[0] += residuals[1] - residuals[0];
        values[1] += residuals[0] - residuals[1];
        var swapped = Response.Gaussian(values);
        Assert.Equal(Refit(full, swapped).CompareNested(Refit(reduced, swapped)).Statistic, test.Statistics[1]);

        static GaussianFit Refit(GaussianFit fit, Response response) =>
            GeneralizedLinearModel.FitGaussian(fit.Specification.WithResponse(response)).GetFitOrThrow();
    }

    [Fact]
    public void TheOriginalOrderTiesWithItselfIfItsStatisticIsLarge()
    {
        // Without an intercept, rounding moves each fit by about 0.02 residual standard deviations of the reduced one. The test
        // accepts that because the statistic is so large. A fit to the residuals does not have that rounding.
        const int Count = 40;
        var index = Enumerable.Range(0, Count).ToArray();
        var design = new DesignMatrixBuilder().Continuous("t", Array.ConvertAll(index, i => i + 1.0))
            .Continuous("z", Array.ConvertAll(index, i => i < 3 ? 1.0 : 0)).Build();
        var y = Array.ConvertAll(index, i => 4e14 * (i + 1) + (i < 3 ? 1000 : 0) + 8 * (i % 2));
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term("z"))).GetFitOrThrow();

        // Only the first six rows trade places.
        var test = RegressionPermutationTest.Compare(reduced, spec, 720, 3, Array.ConvertAll(index, i => Math.Max(i, 5)),
            PermutationScheme.FreedmanLane, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(reduced.LosesMeans);
        Assert.True(test.IsExact);
        Assert.Equal(1, test.Statistic / 151964.392974531, 1e-9);
        Assert.Equal(test.Statistic, test.Statistics[0]);
        Assert.Equal(13, test.Extreme);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Large, 0, 0)]
    [InlineData(0, Large, 0)]
    [InlineData(Large, 0, 1)]
    [InlineData(0, Large, 1)]
    public void AMixedBootstrapDoesNotDependOnTheOrigin(double shift, double offset, double effect)
    {
        var expected = Compare(0, 0);
        var actual = Compare(shift, offset);
        Assert.Equal(0, actual.Failed);
        Assert.Equal(expected.Statistic, actual.Statistic, 1e-6);
        Assert.Equal(expected.PValue, actual.PValue);
        Assert.All(expected.Replicates.Zip(actual.Replicates),
            pair => Assert.Equal(pair.First.Statistic, pair.Second.Statistic, 1e-6));
        if (effect == 0)
        {
            // Without group effects, the ratio is n log(a / b). Here a and b are the residual sums of squares of the reduced and
            // full least-squares fits.
            Assert.Equal(2.16606557007619, actual.Statistic, 1e-6);
        }

        ParametricBootstrapTest Compare(double shift, double offset)
        {
            var (_, full) = Fit(Arm, i => Score(i / 60 * 20 % 400 + i % 20 + 400 * Arm(i)) + effect * (i / 60 % 2), shift, offset, intercept: true);
            var rows = new DesignMatrixBuilder(Rows).Intercept().Build();
            var groups = GroupIndex.Create(Series.Create(Enumerable.Range(0, Rows).Select(i => i / 20).ToArray(), name: "group"),
                Enumerable.Range(0, Rows / 20).ToArray());
            var spec = full.Specification.WithVarying(groups, rows);
            return ParametricBootstrapTest.Compare(Maximize(spec.Without(spec.Design.Schema.Term("z"))), Maximize(spec), 19, 3,
                cancellationToken: TestContext.Current.CancellationToken);
        }

        static MixedModelFit Maximize(RegressionSpec spec) =>
            GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();

        static int Arm(int row) => row / 20 % 3;
    }

    [Fact]
    public void AMixedBootstrapKeepsTheDigitsOfAStatisticWithALargeEffect()
    {
        // Only the means of the full model are too large. The five groups are the same, so their variance is zero and the exact
        // ratio is 20 log(1 + M² / 2), which is 2060 log(2) for M = 2⁵².
        var z = Enumerable.Range(0, 20).Select(i => (double)(i % 2)).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("z", z).Build();
        var groups = GroupIndex.Create(Series.Create(Enumerable.Range(0, 20).Select(i => i / 4).ToArray(), name: "group"),
            Enumerable.Range(0, 5).ToArray());
        var y = Array.ConvertAll(Enumerable.Range(0, 20).ToArray(), i => i % 2 == 1 ? Large : i % 4 == 0 ? 1 : -1);
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(groups, new DesignMatrixBuilder(20).Intercept().Build());
        var reduced = GeneralizedLinearMixedModel.Fit(spec.Without(design.Schema.Term("z")), MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
        var full = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
        Assert.False(reduced.LosesMeans());
        Assert.True(full.LosesMeans());

        var test = ParametricBootstrapTest.Compare(reduced, full, 5, 3, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2060 * Math.Log(2), test.Statistic, 1e-9);
        Assert.Equal(0, test.Failed);
        Assert.Equal(0, test.Extreme);
    }

    // Three groups of 400 rows. The full model gives each its own mean, and the reduced one puts the means on a line.
    private static double Score(int row)
    {
        int[] often = [4, 9, 10];
        var group = row / 400;
        return (row % 2 == 0 ? 1 : -1) + (row % 10 < often[group] ? 1 : 0) + (group == 2 && row % 10 < 2 ? 1 : 0);
    }

    private static (GaussianFit Reduced, GaussianFit Full) FitSix(double[] y, double shift)
    {
        int[] group = [0, 0, 0, 1, 1, 2];
        return Fit(i => group[i], i => y[i], shift, 0, intercept: true, rows: 6);
    }

    // Tests whether the mean of the middle group is off the line through the others.
    private static (GaussianFit Reduced, GaussianFit Full) Fit(Func<int, int> group, Func<int, double> score, double shift,
        double offset, bool intercept, int rows = Rows)
    {
        var index = Enumerable.Range(0, rows).ToArray();
        var builder = new DesignMatrixBuilder();
        var design = (intercept ? builder.Intercept() : builder.Continuous("one", Array.ConvertAll(index, _ => 1.0)))
            .Continuous("x", Array.ConvertAll(index, i => (double)group(i)))
            .Continuous("z", Array.ConvertAll(index, i => group(i) == 1 ? 1.0 : 0)).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(index, i => shift + offset + score(i))),
            Link.Identity, offset == 0 ? null : Offset.Fixed(Array.ConvertAll(index, _ => offset)));
        return (GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term("z"))).GetFitOrThrow(),
            GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow());
    }
}
