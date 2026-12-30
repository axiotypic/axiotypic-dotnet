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
        AllNear([-Math.Log(2), 0, Math.Log(2)], fit.Coefficients);
        Near(0, fit.Deviance);
        var without = new DesignMatrixBuilder().Continuous<double>("x", [-2, 0, 2]).Build();
        var recoded = CumulativeLogit.Fit(CategoricalResponseSpec.Create(spec.Classes, spec.Response, without),
            cancellationToken: Token).GetFitOrThrow();
        Near(Math.Log(2) / 2, recoded.Coefficients[2]);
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
        AllNear([-Math.Log(4), 0, Math.Log(2)], proportional.Coefficients);
        VerifyLikelihood(proportional, [60, 90, 150, 100, 100, 100, 150, 90, 60]);

        var varying = Example([[1300, 975, 1625], [260, 1456, 2184], [2470, 550, 880]], [0, 1, 2]);
        var rules = OrdinalConstraints.Nonparallel(varying.Design, [1]);
        var nonparallel = CumulativeLogit.Fit(varying, rules, Token).GetFitOrThrow();
        AllNear([-Math.Log(4), 0, Math.Log(2), Math.Log(1.5)], nonparallel.Coefficients);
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
    public void C17SeparateSlopesAreOrderedOnTheDeclaredRowsAndCannotBeExtrapolated()
    {
        var spec = Example([[2, 3, 5], [5, 4, 6]], [0, 1]);
        var domain = At(spec, 2, 3);
        var rules = OrdinalConstraints.Nonparallel(domain, [1]);
        var fit = CumulativeLogit.Fit(spec, rules, Token).GetFitOrThrow();
        AllNear([-Math.Log(4), 0, Math.Log(2), Math.Log(1.5)], fit.Coefficients);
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
