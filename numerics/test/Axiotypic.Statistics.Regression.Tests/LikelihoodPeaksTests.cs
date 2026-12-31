// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Gaussian mixed models whose likelihood has more than one peak or none.</summary>
/// <remarks>
/// Most expected values come from the density of the response under a given covariance of the groups. The tests calculate it from
/// the covariance matrix of the rows, which the solver never forms.
/// </remarks>
public sealed class LikelihoodPeaksTests
{
    private const MixedModelMethod Restricted = MixedModelMethod.RestrictedMaximumLikelihood;
    private const MixedModelMethod Maximum = MixedModelMethod.MaximumLikelihood;
    private static readonly int[] s_pairs = [0, 0, 1, 1, 2, 2];
    private static readonly int[] s_fourPairs = [0, 0, 1, 1, 2, 2, 3, 3];
    private static readonly int[] s_sixPairs = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
    private static readonly int[] s_triples = [0, 0, 0, 1, 1, 1, 2, 2, 2];
    private static readonly int[] s_uneven = [0, 0, 0, 1, 1, 1, 2, 2];
    private static readonly int[] s_parts = [0, 1, 0, 3, 2, 3, 4, 5];

    // Each covariance is near the highest known peak, relative to the residual variance.
    private static readonly Dictionary<string, Example> s_examples = new()
    {
        ["intercept, ML"] = new(Maximum, [14.2, 13.1, -9.2, -9.2, 18.3, 22.7],
            [[6, 8, 6, 2, -4, 7], [1, 1, 2, 1, 0, 1]], new Term(s_pairs, [187.6])),
        ["intercept, REML"] = new(Restricted, [29, 28, -122, -122, 39, 38], [[8, 5, -4, -2, 8, 7]], new Term(s_pairs, [36330])),
        ["line, ML"] = new(Maximum, [-815, -919, -1118, -1669, -1078, -1965, 7546, 5524, -1549],
            [[7, 4, -2, 6, 4, 7, 5, 3, -4], [1, 2, 0, 1, 1, 2, 2, 0, 0]], new Term(s_triples, [1.277e6, 4.041e5, 1.804e5])),
        ["line, REML"] = new(Restricted, [-761, -573, -666, -191, -503, -435, -830, 1238, 1007],
            [[8, 6, 7, -2, 7, 5, -4, 5, 4]], new Term(s_triples, [37940, 21220, 34670])),
        ["independent line, ML"] = new(Maximum, [6.6, 12.4, 3.9, -2.6, -15.1, -10, -10.3, -11.8, -1.4],
            [[-1, 1, -2, 1, 5, 3, 7, 8, -4]], new Term(s_triples, [94.14, 0, 16.02])),
        ["independent line, REML"] = new(Restricted, [-269, 123, 159, -744, -465, -928, -493, 26, 545],
            [[-4, 7, 8, 1, 7, -3, 2, 0, -2]], new Term(s_triples, [559700, 0, 89690])),
        ["crossed, ML"] = new(Maximum, [0.3, 1.1, -0.6, -2.4, 1, 2.8], [[3, -2, 0, -2, 6, 7]],
            new Term(s_pairs, [1311]), new Term([1, 1, 1, 0, 0, 1], [483.2])),
        ["crossed, REML"] = new(Restricted, [-4.5, -8.3, 6.2, 6.4, 6, -3.7], [[8, 5, 1, 1, 3, 3]],
            new Term(s_pairs, [5276]), new Term([2, 2, 1, 1, 0, 1], [2705])),
        ["crossed with a variance of zero, REML"] = new(Restricted, [-207, -196, -189, 184, 170, -399, -397],
            [[5, -4, 1, 1, 8, -1, 2], [0, 1, 1, 2, 1, 0, 0]],
            new Term([0, 0, 0, 1, 1, 2, 2], [83340]), new Term([2, 0, 1, 0, 3, 0, 0], [0])),
        ["nested, ML"] = new(Maximum, [2.6, 1.6, -1.3, 1.6, -0.2, 2.3, 2.8, 0.4], [[1, 5, -4, 6, -1, 7, 5, 3]],
            new Term(s_uneven, [0]), new Term(s_parts, [1861])),
        ["nested, REML"] = new(Restricted, [-10486, -10254, -10485, -6419, -7034, -6421, -6927, -7257],
            [[1, 7, 5, 4, -4, 1, 2, -3]], new Term(s_uneven, [7.97e6]), new Term(s_parts, [1.781e5])),
        // A search from the best of the sizes that the solver tries crosses a low point in its first step.
        ["crossed, across a low point, ML"] = new(Maximum, [49, 52, -40, -38, 28, 31, -12, -10], [[3, 5, -4, -3, 1, 1, -1, 1]],
            new Term(s_fourPairs, [9538.6]), new Term([0, 1, 2, 1, 0, 1, 0, 1], [17.011])),
        // A search that keeps to the sizes next to its start ends at the lower peak.
        ["crossed, far from the start, ML"] = new(Maximum, [34, 49, 10, 35, 1, 2, -24, -23], [[2, 2, 2, 1, -12, -12, -5, -6]],
            new Term(s_fourPairs, [2678]), new Term([0, 1, 2, 1, 1, 1, 0, 0], [490.47])),
        // Neither of the two sizes around the peak is better than the sizes next to it. Only the slopes show that it is there.
        ["intercept, between two sizes, ML"] = new(Maximum, [-12, -11, -5, -7, 11, 10, 12, 13, -14, -10, -8, -7],
            [[-6, -4, 0, -3, 1, 4, 3, 5, -3, -2, -3, -4]], new Term(s_sixPairs, [32.67])),
        ["separate intercept and slope, between two sizes, ML"] = new(Maximum, [-10, -12, -10, 5, 4, -3, 3, -1, 2],
            [[-4, -1, -5, -1, -1, 0, 1, -2, 2]], new Term(s_triples, [36.715, 0, 14.454])),
    };

    private static readonly Example s_longStep = new(Restricted, [67, 69, 88, 90, -77, -76, -8, -10, -68, -66],
        [[5, 8, 8, 8, -5, -5, 0, 0, -5, -5]], new Term([0, 0, 1, 1, 2, 2, 3, 3, 4, 4], [3074]));

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void TheFitIsAtTheHighestPeak(string name)
    {
        // At the lower peak, the log likelihood is at least 0.2 smaller and the residual variance at least 7 times as large.
        var example = s_examples[name];
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), example.Method).GetFitOrThrow();
        var (expected, variance) = example.Evaluate();
        Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
        Assert.Equal(1, fit.Dispersion / variance, 0.02);
    }

    [Fact]
    public void APeakAtACorrelationOfMinusOneIsFound()
    {
        // Without group effects, the log likelihood is -24.7100. It only falls from there as the variances of an uncorrelated
        // intercept and slope grow together. A search that does not use the library gave the expected values.
        var example = new Example(Maximum, [-18, -2, 1, 5, 13, 12, -1, 0, 6], [[4, 2, 1, 0, -1, -1, 0, 0, 1]], Line(s_triples, 2.327, -3.573));
        Assert.Equal(-22.5681, example.Evaluate().LogLikelihood, 1e-3);
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), example.Method).GetFitOrThrow();
        Assert.Equal(-22.5681, fit.LogLikelihood, 1e-3);
        Assert.Equal(1.520, Math.Sqrt(fit.Dispersion), 0.001);
        Assert.Equal(-1.854, fit.Coefficients[1], 0.001);
        var covariance = fit.Varying[0].Covariance;
        var (intercept, slope) = (Math.Sqrt(covariance[0, 0]), Math.Sqrt(covariance[1, 1]));
        Assert.Equal(3.537, intercept, 0.001);
        Assert.Equal(5.432, slope, 0.001);
        Assert.Equal(-1, covariance[0, 1] / (intercept * slope), 1e-3);
    }

    [Fact]
    public void EachCorrelatedStartFindsAPeakThatTheOthersMiss()
    {
        // The log likelihood of the best peak that the other starts find is at least 0.25 lower.
        int[] triples = [.. s_triples, 3, 3, 3];
        int[] fours = [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2];
        Example[] examples =
        [
            new(Maximum, [-32, -30, -35, -34, 2, 5, 4, 4, -134, -149, -143, -135], [[-7, -7, -9, -8, 1, 1, 1, 1, -28, -31, -29, -28]],
                Line(fours, 0.094488, -0.1874)),
            new(Restricted, [3, 13, 13, -2, -7, -4, 2, -1, 2, 9, 23, -11], [[0, 3, 2, -1, -2, -1, -1, 0, 0, 1, 1, 0]],
                Line(triples, 1.1557, -2.2511)),
            new(Maximum, [167, 165, 182, 24, 4, 0, 168, 172, 165, 85, 87, 87], [[-21, -21, -23, -1, 0, 0, -12, -12, -11, 11, 12, 12]],
                Line(triples, 7.72666, 3.02098)),
            new(Maximum, [94, 92, 92, 152, 147, 143, -87, -88, -90, 72, 75, 72], [[13, 13, 13, -5, -4, -3, 3, 3, 3, -11, -12, -12]],
                Line(triples, 83.164, -6.4001)),
        ];
        foreach (var example in examples)
        {
            var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), example.Method).GetFitOrThrow();
            var expected = example.Evaluate().LogLikelihood;
            Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
        }
    }

    [Fact]
    public void SeveralStartsReachAPeakAtAStrongCorrelation()
    {
        // The residuals vary hardly more than the rows within a group, so the usual fit does not search again.
        int[] groups = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2];
        var example = new Example(Maximum, [3, 14, 7, 4, -3, 3, 9, 12, 7, 8, 8, 10, 10, 9, -44, -47, -51, -45, -49, -46],
            [[-5, -1, -3, -4, -6, -5, -3, -2, 17, 15, 18, 18, 18, 16, -15, -16, -17, -15, -16, -15]], Line(groups, 5.1871, 1.44738));
        var options = new MixedFitOptions { Method = example.Method, UseSeveralStarts = true };
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), options, TestContext.Current.CancellationToken).GetFitOrThrow();
        var expected = example.Evaluate().LogLikelihood;
        Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
    }

    [Fact]
    public void CorrelatedStartsNeedAClearExcessOfTheResidualVariance()
    {
        // The variance of the residuals at the first peak is 1.036 times the one within the groups in the first example, and 1.091
        // times in the second. All searches end at the same peak, so count the evaluations.
        int[] groups = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2];
        double[] x = [-5, -1, -3, -4, -6, -5, -3, -2, 17, 15, 18, 18, 18, 16, -15, -16, -17, -15, -16, -15];
        RegressionSpec At(double[] y) => new Example(Maximum, y, [x], Line(groups, 1, 1)).Specify();
        var small = At([-4, 2, 3, 4, -3, -5, 4, 0, -1, 2, -5, -5, -1, 4, 5, 0, -3, -1, -3, -5]);
        var clear = At([-1, -3, -4, -1, 2, 0, -3, 0, 5, -5, 4, -1, 1, -4, -1, -5, -2, 4, 0, 2]);

        // The check itself takes one evaluation.
        Assert.InRange(CountEvaluations(small, Maximum), 1, CountEvaluations(small, Maximum, useSeveralStarts: true) - 4);
        Assert.Equal(CountEvaluations(clear, Maximum, useSeveralStarts: true) + 1, CountEvaluations(clear, Maximum));
    }

    [Fact]
    public void TheResidualVarianceIsCheckedOnce()
    {
        int[] groups = [0, .. Enumerable.Repeat(1, 10), .. Enumerable.Repeat(2, 10)];
        double[] y = [2, .. Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 1.0 : -1)];
        var one = new DesignMatrixBuilder(y.Length).Intercept().Build();
        var spec = new RegressionSpec(one, Response.Gaussian(y), Link.Identity).WithVarying(
            GroupIndex.Create(Series.Create(groups, name: "g"), [0, 1, 2]), one);
        Assert.Equal(CountEvaluations(spec, Restricted, useSeveralStarts: true) + 1, CountEvaluations(spec, Restricted));
    }

    [Fact]
    public void AWideTermAddsFewStarts()
    {
        // Six columns have 15 pairs, but the usual fit tries only the first. Few rows are left, so it does not skip that one.
        var random = new Philox(42);
        var groups = Enumerable.Range(0, 70).Select(i => i / 7).ToArray();
        double[] Draw() => [.. groups.Select(_ => random.NextDouble() - 0.5)];
        var y = Draw();
        var design = Enumerable.Range(0, 5).Aggregate(new DesignMatrixBuilder(y.Length).Intercept(),
            (builder, j) => builder.Continuous<double>($"x{j}", Draw())).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(
            GroupIndex.Create(Series.Create(groups, name: "g"), [.. Enumerable.Range(0, 10)]), design, Covariance.Unstructured);
        Assert.InRange(CountEvaluations(spec, Restricted), 1, CountEvaluations(spec, Restricted, useSeveralStarts: true) / 5);
    }

    [Fact]
    public void TheUsualFitHasCorrelatedStartsForEachTerm()
    {
        // Both terms have two columns and few rows are left, so the usual fit makes the same searches as one with several starts.
        var example = new Example(Maximum, [3, 13, 13, -2, -7, -4, 2, -1, 2, 9, 23, -11], [[0, 3, 2, -1, -2, -1, -1, 0, 0, 1, 1, 0]],
            Line([.. s_triples, 3, 3, 3], 1, 1), Line([0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2], 1, 1));
        Assert.Equal(CountEvaluations(example.Specify(), Maximum, useSeveralStarts: true), CountEvaluations(example.Specify(), Maximum));
    }

    [Theory]
    [InlineData(1e-6)]
    [InlineData(0.01)]
    public void ALongStepDoesNotCrossToALowerPeak(double tolerance)
    {
        // The log likelihood is -33.277 without group effects and -33.328 with effects of 100 residual standard deviations, where a
        // search starts. The peak is at 55.4. A calculation with exact fractions gives the expected values.
        var fit = GeneralizedLinearMixedModel.Fit(s_longStep.Specify(), s_longStep.Method, tolerance: tolerance).GetFitOrThrow();
        Assert.Equal(-32.6837, fit.LogLikelihood, 1e-4);
        Assert.Equal(70.97, Math.Sqrt(fit.Varying[0].Covariance[0, 0]), 0.5);
        Assert.Equal(1.2800, Math.Sqrt(fit.Dispersion), 0.001);
        Assert.Equal(0.7929, fit.Coefficients[1], 0.001);
    }

    [Fact]
    public void ALooseToleranceDoesNotLeadToALowerPeak()
    {
        // The search from the better side of the low point must come close to its peak before it can leave that side.
        var example = new Example(Restricted, [67, 66, -38, -41, -21, -21], [[12, 11, -6, -4, -2, -2]], new Term(s_pairs, [3296.9]));
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), tolerance: 0.01).GetFitOrThrow();
        var (expected, variance) = example.Evaluate();
        Assert.InRange(fit.LogLikelihood, expected - 1e-3, expected + 0.01);
        Assert.Equal(1, fit.Dispersion / variance, 0.05);
    }

    [Fact]
    public void AFewStepsGiveTheHighestPeakOrNoFit()
    {
        // Two steps are enough to see that the likelihood is higher elsewhere than at the lower peak.
        const int Enough = 12;
        for (var limit = 2; limit <= Enough; limit++)
        {
            var result = GeneralizedLinearMixedModel.Fit(s_longStep.Specify(), s_longStep.Method, maxIterations: limit);
            if (limit < Enough && result.Value is NotConverged stopped)
            {
                Assert.InRange(stopped.Iterations, 1, limit);
                continue;
            }

            var fit = result.GetFitOrThrow();
            Assert.InRange(fit.Iterations, 1, limit);
            Assert.Equal(-32.6837, fit.LogLikelihood, 1e-4);
        }
    }

    [Fact]
    public void ASearchThatRunsOutOfStepsDoesNotHideAFit()
    {
        // With five steps, one search stops near the peak and a later one ends at it. Their log likelihoods differ by about 1e-6.
        var example = s_examples["nested, ML"];
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), example.Method, maxIterations: 5).GetFitOrThrow();
        Assert.InRange(fit.LogLikelihood, example.Evaluate().LogLikelihood - 0.01, example.Evaluate().LogLikelihood + 0.01);
        Assert.InRange(fit.Iterations, 1, 5);
    }

    [Fact]
    public void SeveralStartsReachAPeakThatTheResidualsDoNotSuggest()
    {
        // Many rows are left for the residuals, and they vary less than the rows within a group. So the usual fit is one search.
        int[] groups = [.. Enumerable.Range(0, 20).Select(i => i / 5)];
        var example = new Example(Restricted, [12, 14, 14, 14, 18, 7, 0, 5, 0, 4, 5, 7, 2, 0, 8, -41, -32, -35, -35, -35],
            [[9, 6, 9, 7, 6, -18, -19, -17, -19, -13, -7, -13, -9, -13, -7, -17, -16, -18, -18, -17]],
            new Term(groups, [0, 0, 0.13149]));
        var options = new MixedFitOptions { Method = example.Method };
        var expected = example.Evaluate().LogLikelihood;
        var usual = GeneralizedLinearMixedModel.Fit(example.Specify(), options, TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.InRange(usual.LogLikelihood, expected - 1, expected - 0.2);
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), options with { UseSeveralStarts = true },
            TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Maximum)]
    [InlineData(Restricted)]
    public void NoFitOfAFewPairsIsBelowAnotherPeak(MixedModelMethod method)
    {
        // One variance is enough for a grid to find every peak.
        double[] grid = [0, .. Enumerable.Range(-8, 57).Select(k => Math.Pow(10, k / 4.0))];
        var random = new Philox(20);
        var several = 0;
        for (var model = 0; model < 1000; model++)
        {
            double[] effects = [Draw(1000), Draw(1000), Draw(1000)];
            double[][] columns = [[.. s_pairs.Select(_ => Draw(8))], [.. s_pairs.Select(_ => Draw(8))]];
            double[] y = [.. s_pairs.Select((group, i) => effects[group] + columns[0][i] + Draw(2))];
            Example At(double variance) => new(method, y, columns, new Term(s_pairs, [variance]));
            var values = Array.ConvertAll(grid, variance => At(variance).Evaluate().LogLikelihood);
            several += Enumerable.Range(0, grid.Length).Count(k => (k == 0 || values[k] > values[k - 1])
                && (k == grid.Length - 1 || values[k] > values[k + 1])) > 1 ? 1 : 0;
            var fit = GeneralizedLinearMixedModel.Fit(At(0).Specify(), method).GetFitOrThrow();
            Assert.True(fit.LogLikelihood > values.Max() - 0.01, $"Model {model}: {fit.LogLikelihood:R} is below {values.Max():R}.");
        }

        Assert.InRange(several, 50, 1000);

        double Draw(double width) => width * (random.NextDouble() - 0.5);
    }

    [Theory]
    [InlineData(1e3, 30)]
    [InlineData(1e5, 30)]
    [InlineData(1e5, 10000)]
    [InlineData(1e7, 30)]
    [InlineData(1e7, 10000)]
    [InlineData(1e10, 30)]
    public void MoreRowsDoNotRuleOutALowerPeak(double distance, double spacing)
    {
        // The means of x and the levels of the groups are in proportion. One steep line through all groups then explains the levels,
        // and leaves large residuals within the groups. Large group effects and a slope of about 1 give much smaller ones.
        double[] steps = [-2, -1, 0, 1, 2, -2, -1, 0, 1, 2];
        double[] noise = [1, -2, 1, 1, -1, 0, 2, -1, -2, 1];
        int[] groups = [.. Enumerable.Range(0, 40).Select(i => i / 10)];
        double[] x = [.. groups.Select((group, i) => spacing * group + steps[i % 10])];
        double[] y = [.. groups.Select((group, i) => distance * group + steps[i % 10] + noise[i % 10])];
        // Within a group, the squares of the steps sum to 20, the products with the noise to -3 and the squares of the noise to 18.
        const double Slope = 1 - 3 / 20.0;
        const double Variance = 4 * (18 - 9 / 20.0) / (40 - 4 - 1);
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var spec = new RegressionSpec(line, Response.Gaussian(y), Link.Identity).WithVarying(
            GroupIndex.Create(Series.Create(groups, name: "g"), [0, 1, 2, 3]), new DesignMatrixBuilder(40).Intercept().Build());
        var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
        Assert.Equal(1, fit.Dispersion / Variance, 0.01);
        Assert.Equal(Slope, fit.Coefficients[1], 0.01);
    }

    [Fact]
    public void ALikelihoodWithoutAMaximumHasNoFit()
    {
        // The line and the two groupings together can match every response. The groupings alone cannot, so the density has no limit
        // as the residual variance goes to zero.
        double[] y = [-0.7, -0.6, -1.3, -3.4, -3.7, -1.4];
        int[] other = [0, 1, 1, 2, 2, 0];
        Example At(double variance, MixedModelMethod method) => new(method, y, [[-4, -3, 1, -3, 2, 6]],
            new Term(s_pairs, [variance]), new Term(other, [variance]));
        var values = Array.ConvertAll([1e4, 1e6, 1e8, 1e10], variance => At(variance, Maximum).Evaluate().LogLikelihood);
        for (var k = 1; k < values.Length; k++)
        {
            Assert.InRange(values[k], values[k - 1] + 1, double.MaxValue);
        }

        Assert.IsType<NotConverged>(GeneralizedLinearMixedModel.Fit(At(1, Maximum).Specify(), Maximum).Value);
        Assert.IsType<MixedModelFit>(GeneralizedLinearMixedModel.Fit(At(1, Restricted).Specify(), Restricted).Value);
    }

    private static int CountEvaluations(RegressionSpec spec, MixedModelMethod method, bool useSeveralStarts = false)
    {
        var count = 0;
        var cancellation = new FitCancellation(TestContext.Current.CancellationToken, trial => count += trial == FitTrial.Objective ? 1 : 0);
        GeneralizedLinearMixedModel.FitCore(spec, method, 300, 1e-6, MixedModelFactorization.Automatic, 25, null, cancellation,
            useSeveralStarts: useSeveralStarts).GetFitOrThrow();
        return count;
    }

    // The covariance of a term holds the variance of the intercept. For a line, the covariance and the variance of the slope follow.
    private sealed record Term(int[] Keys, double[] Covariance);

    // An intercept and a slope with a correlation of 1, or of -1 if one of the standard deviations is negative.
    private static Term Line(int[] keys, double intercept, double slope) =>
        new(keys, [intercept * intercept, intercept * slope, slope * slope]);

    private sealed record Example(MixedModelMethod Method, double[] Y, double[][] Columns, params Term[] Terms)
    {
        public RegressionSpec Specify()
        {
            var one = new DesignMatrixBuilder(Y.Length).Intercept().Build();
            var line = new DesignMatrixBuilder().Intercept().Continuous("x", Columns[0]).Build();
            var design = Columns.Select((column, j) => (column, j)).Aggregate(new DesignMatrixBuilder(Y.Length).Intercept(),
                (builder, item) => builder.Continuous<double>($"x{item.j}", item.column)).Build();
            return Terms.Select((term, j) => (term, j)).Aggregate(new RegressionSpec(design, Response.Gaussian(Y), Link.Identity),
                (spec, item) => spec.WithVarying(
                    GroupIndex.Create(Series.Create(item.term.Keys, name: $"g{item.j}"), item.term.Keys.Distinct().ToArray()),
                    item.term.Covariance.Length == 1 ? one : line,
                    item.term.Covariance is [_, 0, _] ? Covariance.Diagonal : Covariance.Unstructured));
        }

        // The highest log likelihood over the coefficients and the residual variance, which it also returns.
        public (double LogLikelihood, double Variance) Evaluate()
        {
            // Border the covariance of the rows with the design and the response. Elimination of the rows then leaves the
            // generalized least squares problem, and elimination of the coefficients leaves the sum of squares.
            var n = Y.Length;
            var p = Columns.Length + 1;
            var matrix = Enumerable.Range(0, n + p + 1).Select(_ => new double[n + p + 1]).ToArray();
            for (var i = 0; i < n; i++)
            {
                matrix[i][i] = 1;
                foreach (var (keys, covariance) in Terms)
                {
                    for (var j = 0; j < n; j++)
                    {
                        var (a, b) = (Columns[0][i], Columns[0][j]);
                        matrix[i][j] += keys[i] != keys[j] ? 0 : covariance.Length == 1 ? covariance[0]
                            : covariance[0] + covariance[1] * (a + b) + covariance[2] * a * b;
                    }
                }

                for (var j = 0; j <= p; j++)
                {
                    matrix[i][n + j] = matrix[n + j][i] = j == 0 ? 1 : j == p ? Y[i] : Columns[j - 1][i];
                }
            }

            var restricted = Method == MixedModelMethod.RestrictedMaximumLikelihood;
            var logDeterminants = 0.0;
            for (var k = 0; k < n + p; k++)
            {
                logDeterminants += k < n || restricted ? Math.Log(Math.Abs(matrix[k][k])) : 0;
                for (var i = k + 1; i <= n + p; i++)
                {
                    for (var j = n + p; j > k; j--)
                    {
                        matrix[i][j] -= matrix[i][k] / matrix[k][k] * matrix[k][j];
                    }
                }
            }

            var degrees = restricted ? n - p : n;
            var variance = -matrix[n + p][n + p] / degrees;
            return (-0.5 * (degrees * (Math.Log(2 * Math.PI * variance) + 1) + logDeterminants), variance);
        }
    }
}
