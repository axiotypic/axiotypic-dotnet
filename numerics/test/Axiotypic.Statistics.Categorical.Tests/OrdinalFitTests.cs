// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.ResponseFitTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class OrdinalFitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AnEmptyProfileCannotRestrictProportionalOdds()
    {
        var spec = Example([[2, 1], [1, 2], [0, 0]], [0, 1, double.MaxValue]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        AllNear([Math.Log(2), Math.Log(4)], fit.Coefficients);
        Assert.Throws<OverflowException>(() => fit.Predict(spec.Design));
    }

    [Fact]
    public void C17APositiveSlopeFavorsHigherAnswersAsInTheBayesianModel()
    {
        // The example yesOrNo in ordered_logistic.json of the Bayesian tests, from no to yes at x = 0 to 9.
        int[] yes = [0, 0, 1, 0, 0, 1, 0, 1, 1, 1];
        var spec = Example([.. yes.Select(y => new[] { 1 - y, y })], [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        AllNear([2.446635211892281, 0.5436967137538403], fit.Coefficients);
        AllNear([2.446635211892281], fit.Thresholds);
        Near(-4.941579983434302, fit.LogLikelihood);
        var p = fit.Predict(spec.Design);
        Near(0.07968495809189456, p[1]);
        Near(0.9203150419081054, p[19]);

        // The separate fits keep the log odds of an answer at or below the cut.
        var separate = CumulativeLogit.Separate(spec, Token)[0].GetFitOrThrow();
        AllNear([2.446635211892281, -0.5436967137538403], separate.Coefficients.AsReadOnlySpan());
    }

    [Fact]
    public void C17ALongFirstStepCannotStopAFitWithAFiniteMaximum()
    {
        // The highest answer overlaps the lowest at x = 1 and 2, so the maximum is finite. The first Newton step goes so
        // far that the fitted probabilities round to zero or one. Maximized separately with 60 digits.
        var spec = Example([[2, 0, 0], [10, 0, 1], [1, 1000, 1]], [0, 1, 2]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        AllNear([10.610303875879395, 23.041548169032456, 8.4129692009746797], fit.Coefficients);
        Near(4.9446379692540772, fit.Covariance[0, 0]);
        Near(2.7227633147356934, fit.Covariance[0, 2]);
        Near(1.6118535610923172, fit.Covariance[2, 2]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    public void C17AStepWithAlmostNoCurvatureCanBeShortenedEnough(double first, double second)
    {
        // Two rows determine the threshold and slope exactly. From x = 0 and 1, the second Newton step
        // would change a logit by about 4e15.
        var spec = Example([[500, 1], [1, 10]], [first, second]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        var slope = Math.Log(5000) / (second - first);
        AllNear([Math.Log(500) + slope * first, slope], fit.Coefficients);
        Near(0, fit.Deviance);
    }

    [Fact]
    public void C17CutLogitsAndTheirCovarianceFollowFromTwoNestedProportions()
    {
        var spec = Example([[2, 3, 5]]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(2, fit.Rank);
        AllNear([-Math.Log(4), 0], fit.Thresholds);
        AllNear([0.2, 0.3, 0.5], fit.Predict(spec.Design));
        Near(1.0 / 2 + 1.0 / 8, fit.Covariance[0, 0]);
        Near(1.0 / 5 + 1.0 / 5, fit.Covariance[1, 1]);
        Near(0.25, fit.Covariance[0, 1]);
        var odds = fit.LogOdds(spec.Design, 0, 1);
        Near(Math.Log(2.0 / 3), odds.Values[0]);
        Near(1.0 / 2 + 1.0 / 3, odds.Covariance[0, 0]);
        var partitions = CumulativeLogit.Separate(spec, Token);
        Near(0.2, partitions[0].GetFitOrThrow().FittedValues[0]);
        Near(0.5, partitions[1].GetFitOrThrow().FittedValues[0]);
    }

    [Fact]
    public void C17ProportionalOddsReachTheGroupedMaximumAndSurviveACodingChange()
    {
        // At x = -1, 0 and 1 the two cumulative odds are (1/4, 1/2), (1/2, 1) and (1, 2).
        int[][] counts = [[3, 2, 10], [2, 1, 3], [3, 1, 2]];
        var spec = Example(counts, [-1, 0, 1]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        AllNear([-Math.Log(2), 0, -Math.Log(2)], fit.Coefficients);
        Near(0, fit.Deviance);
        var without = new DesignMatrixBuilder().Continuous<double>("x", [-2, 0, 2]).Build();
        var recoded = CumulativeLogit.Fit(CategoricalResponseSpec.Create(spec.Classes, spec.Response, without),
            cancellationToken: Token).GetFitOrThrow();
        Near(-Math.Log(2) / 2, recoded.Coefficients[2]);
        Near(fit.Covariance[0, 2] / 2, recoded.Covariance[0, 2]);
        Near(fit.Covariance[2, 2] / 4, recoded.Covariance[2, 2]);

        var singles = new List<int[]>();
        var x = new List<double>();
        for (var i = 0; i < counts.Length; i++)
            for (var c = 0; c < 3; c++)
                for (var j = 0; j < counts[i][c]; j++)
                {
                    var row = new int[3];
                    row[c] = 1;
                    singles.Add(row);
                    x.Add(i - 1);
                }
        var expanded = CumulativeLogit.Fit(Example([.. singles], [.. x]), cancellationToken: Token).GetFitOrThrow();
        AllNear(fit.Coefficients, expanded.Coefficients);
        Near(fit.LogLikelihood - counts.Sum(row => LogFactorial(row.Sum()) - row.Sum(LogFactorial)), expanded.LogLikelihood);
        var tails = fit.Predict(At(spec, -80, 80));
        Assert.All(tails, p => Assert.True(p > 0));
        Near(1, tails[4] / tails[5]);
    }

    [Fact]
    public void C17JointFitsMaximizeTheLikelihoodWhenNoCurveInterpolatesTheData()
    {
        // Perturb the first count by t, -2t and t. Split the remaining counts in the
        // original ratio. The cut scores then sum to zero both alone and times x.
        var shared = Example([[100, 75, 125], [20, 140, 140], [190, 66, 44]], [0, 1, 2]);
        var proportional = CumulativeLogit.Fit(shared, cancellationToken: Token).GetFitOrThrow();
        AllNear([-Math.Log(4), 0, -Math.Log(2)], proportional.Coefficients);
        VerifyLikelihood(proportional, [60, 90, 150, 100, 100, 100, 150, 90, 60]);

        var varying = Example([[1300, 975, 1625], [260, 1456, 2184], [2470, 550, 880]], [0, 1, 2]);
        var rules = OrdinalConstraints.Nonparallel(varying.Design, [1]);
        var nonparallel = CumulativeLogit.Fit(varying, rules, Token).GetFitOrThrow();
        AllNear([-Math.Log(4), 0, -Math.Log(2), -Math.Log(1.5)], nonparallel.Coefficients);
        VerifyLikelihood(nonparallel, [780, 1170, 1950, 1300, 1040, 1560, 1950, 750, 1200]);

        static void VerifyLikelihood(CategoryFit fit, int[] expected)
        {
            var response = fit.Spec.Response;
            var deviance = 0.0;
            for (var i = 0; i < expected.Length; i++)
            {
                var count = response.Counts[i];
                deviance += 2 * count * Math.Log((double)count / expected[i]);
            }
            Near(deviance, fit.Deviance);
        }
    }

    [Fact]
    public void TheSmallestPositiveCutGapHasAFiniteLogProbability()
    {
        var spec = Example([[1, 1, 1]]);
        var row = new CategoryRow(CategoryDesign.Ordered(spec, OrdinalConstraints.Proportional));
        Assert.True(row.Evaluate(spec.Design.RowSpan(0), [0, double.Epsilon]));

        // The logistic density at zero is 1/4. A gap of 2⁻¹⁰⁷⁴ gives probability 2⁻¹⁰⁷⁶ to working precision.
        Assert.Equal(-1076 * Math.Log(2), row.LogMass[1], 1e-12);
    }

    [Fact]
    public void C17SmallStepsMustAlsoResolveNarrowCutGaps()
    {
        const int n = 1_000_000_000;
        foreach (var offset in new[] { 0.0, 1e6 })
        {
            var spec = Example([[n, 1, n], [n, 2, n]], [offset, offset + 1]);
            var fit = CumulativeLogit.Fit(spec, OrdinalConstraints.Nonparallel(spec.Design, [1]), Token).GetFitOrThrow();

            // Separate slopes let each pair of cuts reproduce its row exactly.
            var probabilities = fit.Predict(spec.Design);
            Near(1, probabilities[1] * (2 * n + 1));
            Near(2, probabilities[4] * (2 * n + 2));
            Near(0, fit.Deviance);
        }
    }

    [Fact]
    public void C17AZeroCutGapAtTheDomainEndpointIsNotAnInteriorMaximum()
    {
        // The first cumulative odds double from 1/4 to 1/2. The second stay at 1.
        // The unconstrained maximum reaches equality at x = 2, with no crossing before it.
        var spec = Example([[2, 3, 5], [2, 1, 3]], [0, 1]);
        var boundary = OrdinalConstraints.Nonparallel(At(spec, 2), [1]);
        Assert.IsType<NotConverged>(CumulativeLogit.Fit(spec, boundary, Token).Value);

        var inside = At(spec, 2 - 1e-6);
        var regular = CumulativeLogit.Fit(spec, OrdinalConstraints.Nonparallel(inside, [1]), Token).GetFitOrThrow();
        Near(0.5 - 1 / (1 + Math.Pow(2, 1e-6)), regular.Predict(inside)[1]);

        var empty = Example([[2, 3, 5], [2, 1, 3], [0, 0, 0]], [0, 1, 2]);
        var training = OrdinalConstraints.Nonparallel(At(empty, 1), [1]);
        Assert.IsType<NotConverged>(CumulativeLogit.Fit(empty, training, Token).Value);
    }

    [Fact]
    public void C17ACommonSlopeCannotEraseTheCutGap()
    {
        var spec = Example([[3, 2, 10], [2, 1, 3], [3, 1, 2]], [-1, 0, 1]);
        var fit = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        AllNear([0, 0, 1, 1, 0, 0], fit.Predict(At(spec, -1e17, 1e17)));

        var empty = Example([[3, 2, 10], [2, 1, 3], [3, 1, 2], [0, 0, 0]], [-1, 0, 1, 1e17]);
        var same = CumulativeLogit.Fit(empty, cancellationToken: Token).GetFitOrThrow();
        AllNear(fit.Coefficients, same.Coefficients);
        Near(fit.LogLikelihood, same.LogLikelihood);

        // A gap of log(4) gives limiting odds of 3 for the two vanishing masses in either tail.
        var wider = Example([[1, 1, 1], [5, 3, 2]], [0, 1]);
        var wide = CumulativeLogit.Fit(wider, cancellationToken: Token).GetFitOrThrow();
        var left = wide.LogOdds(At(wider, -1e17), 1, 0);
        var right = wide.LogOdds(At(wider, 1e17), 1, 2);
        Near(Math.Log(3), left.Values[0]);
        Near(Math.Log(3), right.Values[0]);
        var variance = wide.Covariance[0, 0] + wide.Covariance[1, 1] - 2 * wide.Covariance[0, 1];
        Near(16.0 / 9 * variance, left.Covariance[0, 0]);
        Near(16.0 / 9 * variance, right.Covariance[0, 0]);
    }

    [Fact]
    public void C17SeparateSlopesAreOrderedOnTheDeclaredRowsAndCannotBeExtrapolated()
    {
        var spec = Example([[2, 3, 5], [5, 4, 6]], [0, 1]);
        var domain = At(spec, 2, 3);
        var rules = OrdinalConstraints.Nonparallel(domain, [1]);
        var fit = CumulativeLogit.Fit(spec, rules, Token).GetFitOrThrow();
        AllNear([-Math.Log(4), 0, -Math.Log(2), -Math.Log(1.5)], fit.Coefficients);
        Near(0, fit.Deviance);
        var p = fit.Predict(domain);
        Near(0.5, p[0]);
        Near(9.0 / 13, p[0] + p[1]);
        Assert.All(p, mass => Assert.True(mass > 0));
        Assert.Throws<ArgumentException>(() => fit.Predict(At(spec, 4)));
        Assert.Throws<ArgumentException>(() => OrdinalConstraints.Nonparallel(domain, [0]));
        Assert.Throws<ArgumentException>(() => OrdinalConstraints.Nonparallel(domain, [1, 1]));
        var crossing = OrdinalConstraints.Nonparallel(At(spec, 6), [1]);
        Assert.IsType<NotConverged>(CumulativeLogit.Fit(spec, crossing, Token).Value);
    }
}
