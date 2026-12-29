// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class LogLinearConsumerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DesignMatrix AllPairs() => new DesignMatrixBuilder()
        .Intercept()
        .Categorical<int>("a", [0, 0, 0, 0, 1, 1, 1, 1], [0, 1])
        .Categorical<int>("b", [0, 0, 1, 1, 0, 0, 1, 1], [0, 1])
        .Categorical<int>("c", [0, 1, 0, 1, 0, 1, 0, 1], [0, 1])
        .Interaction("a", "b")
        .Interaction("a", "c")
        .Interaction("b", "c")
        .Build();

    [Fact]
    public void ConditioningOnEachProfileGivesTheGroupedLogit()
    {
        // In each pair the second mean divided by the first is 1/2, 1, 3/2 or 3.
        // These odds multiply across factors. Adding one to even parity cells and subtracting one
        // from odd parity cells preserves every pair margin, so the original means solve the score equations.
        double[] means = [12, 6, 10, 10, 8, 12, 6, 18];
        int[] observed = [13, 5, 9, 11, 7, 13, 7, 17];
        var joint = new RegressionSpec(AllPairs(), Response.Poisson(observed), Link.Log);
        var options = new CountFitOptions { RankTolerance = 1e-13 };
        var recorded = GeneralizedLinearModel.FitPoisson(joint, options, Token);
        var poisson = recorded.GetFitOrThrow();
        Assert.Equal(options, recorded.Record.Count);
        Assert.Equal(7, poisson.Rank);
        Assert.Equal(1, poisson.DegreesOfFreedom);
        for (var i = 0; i < means.Length; i++)
            Assert.Equal(means[i], poisson.FittedValues[i], 1e-8);

        // Sum over C, B and A in turn. A single bit identifies the level of the axis being summed out.
        for (var bit = 1; bit <= 4; bit *= 2)
        {
            for (var i = 0; i < observed.Length; i++)
            {
                if ((i & bit) != 0)
                    continue;

                var total = observed[i] + observed[i + bit];
                Assert.Equal((double)total, means[i] + means[i + bit]);
                var fitted = poisson.FittedValues[i] + poisson.FittedValues[i + bit];
                Assert.Equal((double)total, fitted, 1e-9 * total);
            }
        }

        var profiles = new DesignMatrixBuilder()
            .Intercept()
            .Categorical<int>("a", [0, 0, 1, 1], [0, 1])
            .Categorical<int>("b", [0, 1, 0, 1], [0, 1])
            .Build();
        var grouped = new RegressionSpec(profiles, Response.Binomial([5, 11, 13, 17], [18, 20, 20, 24]), Link.Logit);
        var binomial = GeneralizedLinearModel.FitBinomial(grouped, Token).GetFitOrThrow();
        Assert.Equal(3, binomial.Rank);
        Assert.Equal(1, binomial.DegreesOfFreedom);
        // Twice the sum of observed times log(observed / fitted). The two likelihoods differ
        // by the sum of N log(N) - N - log(N!) for the four profile totals.
        Assert.Equal(0.884623855219, poisson.Deviance, 1e-9);
        Assert.Equal(-9.722133015011, poisson.LogLikelihood - binomial.LogLikelihood, 1e-9);
        Assert.Equal(poisson.Deviance, binomial.Deviance, 1e-9);
        for (var i = 0; i < profiles.RowCount; i++)
        {
            var pair = poisson.FittedValues.Slice(2 * i, 2);
            Assert.Equal(pair[1] / (pair[0] + pair[1]), binomial.FittedValues[i], 1e-9);
        }

        // A saved regression keeps its prediction schema. Recovering the original table needs more information.
        using var stream = new MemoryStream();
        poisson.Save(stream);
        stream.Position = 0;
        var saved = GeneralizedLinearModel.Load<PoissonFit>(stream);
        Assert.False(saved.HasTrainingRows);
        Assert.Null(saved.Record);
        Assert.Throws<ArgumentException>("rows", () => saved.PredictMean(joint.Design));
        ReadOnlyDataFrame corners =
        [
            ReadOnlySeries.Create([0, 1], name: "a"),
            ReadOnlySeries.Create([0, 1], name: "b"),
            ReadOnlySeries.Create([0, 1], name: "c"),
        ];
        var prediction = saved.PredictMean(saved.Schema.Transform(corners));
        Assert.Equal(means[0], prediction[0], 1e-8);
        Assert.Equal(means[^1], prediction[1], 1e-8);
    }

    [Fact]
    public void PositivePairMarginsDoNotGuaranteeAFiniteFit()
    {
        // The sum of the two corner indicators is 1 - a - b - c + ab + ac + bc.
        // Its observed total is zero. Both means must vanish on the fitted face.
        var spec = new RegressionSpec(AllPairs(), Response.Poisson([0, 1, 1, 1, 1, 1, 1, 0]), Link.Log);
        var result = GeneralizedLinearModel.FitPoisson(spec, Token);
        Assert.IsType<Separated>(result.Value);
    }

    [Fact]
    public void AZeroTrialProfileRequiresAnExplicitDecision()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 0], [2, 0]), Link.Logit);
        Assert.Throws<ArgumentException>("spec", () => GeneralizedLinearModel.FitBinomial(spec, Token));
    }
}
