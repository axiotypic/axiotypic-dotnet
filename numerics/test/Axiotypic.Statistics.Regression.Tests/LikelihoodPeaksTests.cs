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
    private static readonly int[] s_fourTriples = [0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3];
    private static readonly int[] s_threeSixes = [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2];
    private static readonly int[] s_fourFives = [0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3];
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
        // The likelihood of effects without a correlation does not lead to the peaks below. In the first, it only falls as the
        // effects grow. In each of the others, only one of the starting points with a correlation leads to the peak.
        ["correlated line, ML"] = new(Maximum, [-18, -2, 1, 5, 13, 12, -1, 0, 6], [[4, 2, 1, 0, -1, -1, 0, 0, 1]],
            new Term(s_triples, [5.41372, -8.31318, 12.7656])),
        ["correlated line, large effects, ML"] = new(Maximum, [87, 90, 89, -70, -72, -71, 233, 234, 233, 115, 114, 115],
            [[8, 5, 6, -8, -2, -3, 12, 15, 15, 8, 7, 7]], new Term(s_fourTriples, [35357.7, 45.1713, 0.431771])),
        ["correlated line, opposite signs, ML"] = new(Maximum, [92, 89, 91, -7, -4, -9, 2, -8, -1, 46, 54, 51],
            [[15, 14, 16, -1, -1, -1, 2, 4, 3, 7, 9, 8]], new Term(s_fourTriples, [0.179961, 0.284591, 0.450055])),
        ["correlated line, large effects with opposite signs, REML"] = new(Restricted,
            [14, 14, 16, -28, -25, -28, -16, -17, -13, 2, -6, 0], [[0, 0, 0, -4, -4, -4, -1, -1, -1, -3, 1, -1]],
            new Term(s_fourTriples, [29.6613, 52.584, 93.222])),
        ["correlated intercept and two slopes, ML"] = new(Maximum, [7, 8, 13, 10, 7, -2, -6, 4, 24, 25, 22, 27],
            [[-1, 0, 0, 1, -3, -1, 2, -2, 1, -2, 1, 1], [-8, -8, -10, -9, -2, -1, -1, -2, 11, 12, 11, 10]],
            new Term([0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2], [2098.87, -26.8539, 0.734769, -5.31292, 0.594925, 0.723275])),
        // With more columns, the solver tries only some patterns of signs. The best of them leads to the peak.
        ["correlated intercept and three slopes, ML"] = new(Maximum,
            [-321, -309, -324, -306, -312, -321, -325, -314, -732, -734, -725, -723, 368, 366, 367, 372, 25, 12, 23, 22],
            [[-3, -11, 2, -12, -4, -2, 10, 1, 5, 3, 2, -7, 0, -1, -4, 8, 9, -2, 6, 4],
                [-41, -33, -38, -42, -30, -40, -35, -30, -70, -67, -70, -82, 36, 37, 41, 42, 4, 10, -3, 8],
                [-1, -7, 8, -2, -2, 7, 1, -11, 8, -3, -10, 12, -4, -3, 5, 6, -8, 6, 5, -8]],
            new Term([0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4],
                [220904.24, 7.4962292, 1.3129223, 355.10235, -0.70007521, 1.0991635, 53.3049, -0.40109823, 0.23846569, 0.1670182])),
        // Rounding decides if a search of this model needs more or fewer than 300 iterations.
        ["correlated intercept and three slopes, many iterations, REML"] = new(Restricted,
            [2, 16, -20, 9, 29, 11, 13, 14, 11, 15, -1, 1, -5, -19, -9],
            [[-5, -6, 4, 3, 0, 3, -6, -4, 7, -1, 4, 1, -1, 4, 6],
                [113, 113, 117, 112, 105, -43, -41, -39, -41, -38, -33, -30, -33, -26, -33],
                [0, 3, -5, 1, 5, -3, -2, -1, -2, -1, 1, 2, -1, -7, -2]],
            new Term([0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2],
                [12312.5431, 2.54318644, 0.59360583, 260.684899, -1.22750584, 8.28765951, -753.844441, 5.8562716, -28.9495109, 107.097335])),
        // Another peak is only 0.076 lower. There, the coefficient of the first predictor is -0.015, not 0.341. If the search remembers
        // 20 steps from the start, some orders of the rows end there.
        ["correlated intercept and three slopes, two close peaks, ML"] = new(Maximum,
            [-23, -9, -25, -23, -18, -11, -71, -65, -74, -75, -71, -65, -74, -79, -71, -74, -79, -81],
            [[-9, -9, -7, -4, -5, -4, -59, -59, -53, -54, -57, -57, -46, -49, -47, -42, -48, -45],
                [0, 0, 5, 5, -4, 6, -5, 4, -3, -3, -6, -6, 2, 1, -3, -1, 5, 3],
                [2, -1, -4, -4, -6, -2, 5, 0, -5, -2, -3, 1, 3, 3, -3, 3, -2, -1]],
            new Term(s_threeSixes, [94.0599151, 1.96022473, 0.0408514188, -0.649539216, -0.0135365084, 0.00448545156, 0.74108479,
                0.0154443339, -0.00511762777, 0.00583890242])),
        // Both effects matter at the peak, but their sizes differ. With equal sizes, or with one effect alone, the likelihood does
        // not lead there.
        ["independent line, different sizes, ML"] = new(Maximum, [3, 4, 1, 1, 0, 1, 7, 10, 8], [[-2, -2, 0, -2, -7, -7, 1, 4, 2]],
            new Term(s_triples, [15.0111, 0, 2.24134])),
        ["crossed, different sizes, REML"] = new(Restricted, [-6, -9, -4, -9, 45, 48, 46, 47, -30, -31, -33, -31],
            [[1, -2, -3, 1, 0, 2, 4, 6, -1, -5, -4, -4]], new Term([0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2], [868.899]),
            new Term([0, 1, 2, 0, 0, 0, 1, 1, 1, 0, 1, 1], [4.2069])),
        ["crossed, very different sizes, ML"] = new(Maximum, [-63, 77, -34, -64, -34, -34, -62, 77], [[3, 6, 1, 4, -4, -1, 2, 1]],
            new Term(s_fourPairs, [10.0132]), new Term([0, 1, 2, 0, 2, 2, 0, 1], [50203.1])),
        // This needs a start where the smaller effect already matters.
        ["crossed, both effects large, REML"] = new(Restricted, [136, 137, 135, 3, 3, 4, 10, 10, 11],
            [[-3, -1, 1, -2, -2, 1, 0, -1, -3]], new Term(s_triples, [201977]), new Term([0, 1, 2, 3, 3, 3, 3, 3, 2], [151.586])),
        // At the lower peak, one effect also holds variation that belongs to the other. The residuals are as small as within the
        // groups, so they do not show it.
        ["independent line, variation in the wrong effect, ML"] = new(Maximum,
            [-12, -11, -14, -18, -13, -10, 50, 54, 48, 20, 45, 39, -8, 1, -10, -42, -9, -3],
            [[-1, -1, -1, -1, -1, -1, 6, 7, 6, 0, 5, 3, 5, 4, 5, 9, 5, 4]], new Term(s_threeSixes, [3.78773, 0, 69.6918])),
        ["independent line, variation in the wrong effect, REML"] = new(Restricted,
            [2, 3, 3, 3, 3, 4, -2, -1, -2, -3, 1, -2, 1, 1, -3, -3, 1, -2],
            [[5, 7, 6, 8, 7, 7, 2, 5, 4, -5, -2, -1, -4, -9, -4, -3, -2, -6]], new Term(s_threeSixes, [0, 0, 0.0731975])),
        ["correlated line, variation in the wrong effect, ML"] = new(Maximum,
            [23, 18, 18, 23, 18, 7, 6, 6, 6, 4, 7, 7, 6, 7, 8, -12, -15, -15, -16, -13],
            [[-27, -21, -22, -25, -22, -10, -9, -8, -9, -8, 19, 20, 19, 18, 21, 22, 24, 22, 24, 22]],
            new Term(s_fourFives, [16.2541, 1.83475, 0.207106])),
        ["correlated line, variation in the wrong effect, REML"] = new(Restricted,
            [-44, -45, -45, -47, -47, 18, 17, 17, 17, 16, 14, 15, 14, 15, 15, -19, -15, -20, -19, -22],
            [[-93, -93, -95, -92, -92, 12, 14, 12, 12, 12, 16, 17, 12, 18, 15, 27, 25, 28, 28, 29]],
            new Term(s_fourFives, [37.445, -5.5503, 0.822695])),
        ["independent line, larger groups, variation in the wrong effect, REML"] = new(Restricted,
            [12, 14, 14, 14, 18, 7, 0, 5, 0, 4, 5, 7, 2, 0, 8, -41, -32, -35, -35, -35],
            [[9, 6, 9, 7, 6, -18, -19, -17, -19, -13, -7, -13, -9, -13, -7, -17, -16, -18, -18, -17]],
            new Term(s_fourFives, [0, 0, 0.13149])),
    };

    // The usual fit stops at a lower peak in each of these.
    private static readonly Dictionary<string, Example> s_manyStarts = new()
    {
        // Many rows are left for the residuals, and they vary less than the rows within a group. The likelihood is also low where only
        // one effect is large. So the usual fit does not try the other starting points.
        ["correlated line, not suggested by the residuals"] = new(Maximum,
            [9, 8, 7, 8, 10, -36, -36, -35, -37, -36, -30, -33, -37, -35, -39, -8, -10, -10, -11, -11],
            [[-28, -25, -22, -24, -24, -49, -49, -47, -48, -48, 12, 14, 17, 17, 18, 0, 1, 2, 1, 1]],
            new Term(s_fourFives, [0.204374, -0.331575, 0.537946])),
        // None of the sizes and correlations that the usual fit tries leads to the peaks below.
        ["independent intercept and two slopes"] = new(Maximum, [-1, 0, 0, 0, 0, 1, 2, 0, -3, 1, -1, 3, -1, 1, 1],
            [[0, -1, -2, 1, -1, 5, 1, 0, -1, -2, -1, 6, 1, 2, 0], [1, 0, -2, -1, 0, 1, 3, 1, -1, 1, 3, -3, -5, 2, 3]],
            new Term([0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2], [0, 0, 0.164181, 0, 0, 0.39445])),
        ["independent line"] = new(Maximum, [148, 146, 146, 276, 277, 277, -345, -345, -344], [[17, 14, 14, 24, 32, 30, -32, -35, -37]],
            new Term(s_triples, [752973, 0, 1.12409])),
        ["correlated line"] = new(Maximum, [0, 2, -2, 0, 7, 8, -5, -6], [[18, 15, 1, -3, 5, 6, -5, -5]],
            new Term(s_fourPairs, [0.735681, 0.650425, 0.57505])),
        // The solver misses the first of these peaks if it evaluates only points with positive covariances, and the second if it
        // evaluates only points with negative ones.
        ["correlated line, negative covariance, REML"] = new(Restricted, [-24, -25, -45, -59, -35, -36, -8, -7],
            [[141, 149, 65, 72, -78, -70, -55, -76]], new Term(s_fourPairs, [2722.13, -53.6428, 1.057098])),
        ["correlated line, positive covariance"] = new(Maximum, [-96, -156, 111, 260, 57, 313, -103, -43, 27, 137],
            [[42, 98, -67, -188, -176, -219, -138, -129, 233, 0]],
            new Term([0, 0, 1, 1, 2, 2, 3, 3, 4, 4], [125.8787, 0.590909, 0.002773895])),
    };

    private static readonly Example s_longStep = new(Restricted, [67, 69, 88, 90, -77, -76, -8, -10, -68, -66],
        [[5, 8, 8, 8, -5, -5, 0, 0, -5, -5]], new Term([0, 0, 1, 1, 2, 2, 3, 3, 4, 4], [3074]));

    public static TheoryData<string> Examples => [.. s_examples.Keys];
    public static TheoryData<string> ManyStarts => [.. s_manyStarts.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void TheFitIsAtTheHighestPeak(string name)
    {
        // At the lower peak, the log likelihood is at least 0.07 smaller.
        var example = s_examples[name];
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), example.Method).GetFitOrThrow();
        var (expected, variance) = example.Evaluate();
        Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
        Assert.Equal(1, fit.Dispersion / variance, 0.02);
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

    [Theory]
    [MemberData(nameof(ManyStarts))]
    public void SeveralStartsReachAPeakThatTheUsualFitMisses(string name)
    {
        var example = s_manyStarts[name];
        var options = new MixedFitOptions { Method = example.Method };
        var expected = example.Evaluate().LogLikelihood;
        var usual = GeneralizedLinearMixedModel.Fit(example.Specify(), options, TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.InRange(usual.LogLikelihood, expected - 2, expected - 0.2);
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

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("correlated intercept and two slopes, ML", false)]
    [InlineData("correlated intercept and two slopes, ML", true)]
    [InlineData("correlated intercept and three slopes, ML", false)]
    [InlineData("correlated intercept and three slopes, many iterations, REML", false)]
    [InlineData("correlated intercept and three slopes, two close peaks, ML", false)]
    public void TheHighestPeakDoesNotDependOnTheOrderOfTheRows(string name, bool useSeveralStarts)
    {
        // The order of the rows decides the signs of the orthonormal columns. So it also decides which starting point leads to the
        // highest peak. Swap each two rows. At the lower peaks, the log likelihoods are 1.07, 0.77 and 0.076 smaller. The order also
        // changes the rounding, and so the number of iterations. Every order of the model with many iterations must finish in time.
        AssertTheSamePeakForEachSwap(s_examples[name], useSeveralStarts);
    }

    [Theory]
    [MemberData(nameof(ManyStarts))]
    public void ThePeakFromSeveralStartsDoesNotDependOnTheOrderOfTheRows(string name)
        => AssertTheSamePeakForEachSwap(s_manyStarts[name], useSeveralStarts: true);

    [Theory]
    [MemberData(nameof(ManyStarts))]
    public void ThePeakFromSeveralStartsDoesNotDependOnTheSignsOfThePredictors(string name)
    {
        // The opposite of a predictor only changes the signs of its coefficient and covariances. Try each set of predictors.
        var example = s_manyStarts[name];
        var options = new MixedFitOptions { Method = example.Method, UseSeveralStarts = true };
        var expected = example.Evaluate().LogLikelihood;
        for (var set = 1; set < 1 << example.Columns.Length; set++)
        {
            double[][] columns = [.. example.Columns.Select((column, j) => (set >> j & 1) == 0 ? column : [.. column.Select(x => -x)])];
            var fit = GeneralizedLinearMixedModel.Fit((example with { Columns = columns }).Specify(), options,
                TestContext.Current.CancellationToken).GetFitOrThrow();
            Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
        }
    }

    [Fact]
    public void TheBetterSignsOfAPointDoNotDependOnTheSignsOfTheColumns()
    {
        var design = FourAndTwoColumns();
        foreach (var start in design.Spread().Take(10))
        {
            var (point, value) = design.ChooseSigns(start, Evaluate);
            Assert.Equal(start.Select(Math.Abs), point.Select(Math.Abs));
            Assert.Equal(Evaluate(point), value);
            for (var signs = 0; signs < 1 << 6; signs++)
            {
                var changed = design.ChooseSigns(start, next => Evaluate(Change(next, signs)));
                Assert.Equal(point, Change(changed.Point, signs));
                Assert.Equal(value, changed.Value);
            }
        }
    }

    [Fact]
    public void TheCorrelatedStartsDoNotDependOnTheSignsOfTheColumns()
    {
        // For each of two sizes, the first term has the better signs and a change of each of three columns. The second has two patterns.
        var design = FourAndTwoColumns();
        double[][] points = [.. design.Correlated(Evaluate)];
        Assert.Equal(12, points.Length);
        Assert.Equal(12, points.Select(point => string.Join(" ", point)).Distinct().Count());
        for (var signs = 0; signs < 1 << 6; signs++)
        {
            double[][] changed = [.. design.Correlated(next => Evaluate(Change(next, signs))).Select(point => Change(point, signs))];
            Assert.Equal(12, changed.Length);
            Assert.All(points, point => Assert.Contains(changed, point.SequenceEqual));
        }
    }

    [Fact]
    public void TheCorrelatedStartsDoNotDependOnTheOrderOfTheRowsIfBothSignsAreEquallyGood()
    {
        // The predictors are balanced, so both signs of the first slope give the same likelihood.
        static double[] Repeat(params double[] values) => [.. values, .. values, .. values, .. values];
        var example = new Example(Maximum, [4, 0, 0, 0, 2, -2, -2, -2, -3, 5, 3, -1, -3, -3, -1, 3],
            [Repeat(1, -1, 1, -1), Repeat(1, 1, -1, -1), Repeat(1, -1, -1, 1)],
            new Term([0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2], new double[10]));
        var (expected, ties) = Covariances(example);
        Assert.InRange(ties, 1, int.MaxValue);
        for (var i = 0; i < example.Y.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var covariances = Covariances(example.Swap(i, j)).Points;
                Assert.Equal(expected.Length, covariances.Length);
                for (var k = 0; k < expected.Length; k++)
                {
                    Assert.Equal(expected[k], covariances[k], (a, b) => Math.Abs(a - b) < 1e-6);
                }
            }
        }

        // The covariance of the original columns at each point, and the number of pairs of signs with the same likelihood.
        static (double[][] Points, int Ties) Covariances(Example example)
        {
            var design = new MixedDesign(example.Specify(), orthonormal: true);
            var values = new List<double>();
            double[][] points = [.. design.Correlated(point =>
            {
                values.Add(-(example with { Terms = [example.Terms[0] with { Covariance = Covariance(point) }] }).Evaluate().LogLikelihood);
                return values[^1];
            }).Select(Covariance)];
            return (points, values.Chunk(2).Count(pair => Math.Abs(pair[0] - pair[1]) < 1e-9));

            double[] Covariance(double[] point)
            {
                var factor = design.RestoreFactors(point);
                return [.. from row in Enumerable.Range(0, 4)
                           from column in Enumerable.Range(0, row + 1)
                           select Enumerable.Range(0, column + 1).Sum(k => factor[row * (row + 1) / 2 + k] * factor[column * (column + 1) / 2 + k])];
            }
        }
    }

    // Four columns of one term and two of another have correlations. The entries of their factors follow each other by rows.
    private static readonly (int Row, int Column)[] s_entries =
        [(0, 0), (1, 0), (1, 1), (2, 0), (2, 1), (2, 2), (3, 0), (3, 1), (3, 2), (3, 3), (4, 4), (5, 4), (5, 5)];

    private static MixedDesign FourAndTwoColumns()
    {
        int[] groups = [.. Enumerable.Range(0, 24).Select(i => i / 6)];
        int[] others = [.. Enumerable.Range(0, 24).Select(i => i % 5)];
        double[][] columns = [.. Enumerable.Range(1, 3).Select(j => groups.Select((_, i) => Math.Cos(j * i * i)).ToArray())];
        var design = new MixedDesign(new Example(Maximum, columns[0], columns, new Term(groups, [1, 1, 2, 1, 1, 3, 1, 1, 1, 4]),
            new Term(others, [1, 1, 2])).Specify());
        Assert.Equal(s_entries.Length, design.ParameterCount);
        return design;
    }

    // An arbitrary function of the signs. If the columns change their signs, it has the same value at the point that also changes.
    private static double Evaluate(double[] point) => point.Select((entry, j) => Math.Sin(5 * j + 1) * entry).Sum();

    private static double[] Change(double[] point, int signs) =>
        [.. point.Select((entry, j) => ((signs >> s_entries[j].Row ^ signs >> s_entries[j].Column) & 1) == 0 ? entry : -entry)];

    private static void AssertTheSamePeakForEachSwap(Example example, bool useSeveralStarts)
    {
        var options = new MixedFitOptions { Method = example.Method, UseSeveralStarts = useSeveralStarts };
        var expected = example.Evaluate().LogLikelihood;
        for (var i = 0; i < example.Y.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var fit = GeneralizedLinearMixedModel.Fit(example.Swap(i, j).Specify(), options,
                    TestContext.Current.CancellationToken).GetFitOrThrow();
                Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 1e-3);
            }
        }
    }

    [Fact]
    public void CorrelatedStartsNeedAClearExcessOfTheResidualVariance()
    {
        // The variance of the residuals at the first peak is 1.036 times the one within the groups in the first example, and 1.091
        // times in the second. All searches end at the same peak, so count the evaluations. There are about 30 without the searches
        // from correlated effects, and more than 100 with them.
        int[] groups = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2];
        double[] x = [-5, -1, -3, -4, -6, -5, -3, -2, 17, 15, 18, 18, 18, 16, -15, -16, -17, -15, -16, -15];
        RegressionSpec At(double[] y) => new Example(Maximum, y, [x], new Term(groups, [1, 1, 1])).Specify();
        var small = At([-4, 2, 3, 4, -3, -5, 4, 0, -1, 2, -5, -5, -1, 4, 5, 0, -3, -1, -3, -5]);
        var clear = At([-1, -3, -4, -1, 2, 0, -3, 0, 5, -5, 4, -1, 1, -4, -1, -5, -2, 4, 0, 2]);
        Assert.InRange(CountEvaluations(small), 1, 60);
        Assert.InRange(CountEvaluations(clear), 100, 300);
    }

    private static int CountEvaluations(RegressionSpec spec)
    {
        var count = 0;
        var cancellation = new FitCancellation(TestContext.Current.CancellationToken, trial => count += trial == FitTrial.Objective ? 1 : 0);
        GeneralizedLinearMixedModel.FitCore(spec, Maximum, 300, 1e-6, MixedModelFactorization.Automatic, 25, null, cancellation)
            .GetFitOrThrow();
        return count;
    }

    // The covariance of a term is its lower triangle by rows. The first row is for the intercept and each other row for the slope of
    // a column. If all covariances are zero, the intercept and the slopes are independent.
    private sealed record Term(int[] Keys, double[] Covariance)
    {
        // The order in which the keys first appear. A swap of rows keeps it, so only the rows change.
        public int[] Levels { get; init; } = [.. Keys.Distinct()];

        public int Order => Covariance.Length switch { 1 => 1, 3 => 2, 6 => 3, _ => 4 };
    }

    private sealed record Example(MixedModelMethod Method, double[] Y, double[][] Columns, params Term[] Terms)
    {
        public RegressionSpec Specify()
        {
            return Terms.Select((term, j) => (term, j)).Aggregate(
                new RegressionSpec(Design(Columns.Length), Response.Gaussian(Y), Link.Identity),
                (spec, item) => spec.WithVarying(
                    GroupIndex.Create(Series.Create(item.term.Keys, name: $"g{item.j}"), item.term.Levels),
                    Design(item.term.Order - 1),
                    item.term.Covariance is [_, 0, _] or [_, 0, _, 0, 0, _] ? Covariance.Diagonal : Covariance.Unstructured));

            DesignMatrix Design(int slopes) => Columns.Take(slopes).Select((column, j) => (column, j)).Aggregate(
                new DesignMatrixBuilder(Y.Length).Intercept(),
                (builder, item) => builder.Continuous<double>($"x{item.j}", item.column)).Build();
        }

        public Example Swap(int i, int j)
        {
            return new(Method, Swapped(Y), [.. Columns.Select(Swapped)],
                [.. Terms.Select(term => term with { Keys = Swapped(term.Keys) })]);

            T[] Swapped<T>(T[] values)
            {
                T[] copy = [.. values];
                (copy[i], copy[j]) = (copy[j], copy[i]);
                return copy;
            }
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
                foreach (var term in Terms)
                {
                    for (var j = 0; j < n; j++)
                    {
                        for (var k = 0; k < term.Order * term.Order && term.Keys[i] == term.Keys[j]; k++)
                        {
                            var (a, b) = (k / term.Order, k % term.Order);
                            var (row, column) = (Math.Max(a, b), Math.Min(a, b));
                            matrix[i][j] += term.Covariance[row * (row + 1) / 2 + column] * Local(a, i) * Local(b, j);
                        }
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

            double Local(int column, int row) => column == 0 ? 1 : Columns[column - 1][row];
        }
    }
}
