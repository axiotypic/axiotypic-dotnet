// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks predictions whose outcomes, or priors, use the same calculations.</summary>
public sealed class SharedPredictionTests
{
    private const int Steps = 1000;

    // A plan for each step needs about 854 MB in all. One plan for all the steps needs about 2 MB.
    private const long Limit = 50_000_000;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ALongChainOfOutcomesNeedsOnePlan()
    {
        var model = Chain((model, i, x) => model.Observe($"y{i}", new Normal(x, 1), [0.3]));
        var source = model.SamplePrior(2, 5, Token);
        var start = GC.GetAllocatedBytesForCurrentThread();
        var simulated = model.Simulate(source, 7, Token);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, Limit);
        Assert.Equal(Steps, simulated.Variables.Count);
    }

    [Fact]
    public void ALongChainOfPriorsNeedsOnePlan()
    {
        var model = Chain((model, i, x) => model.Parameter($"y{i}", new Normal(x, 1)));
        var start = GC.GetAllocatedBytesForCurrentThread();
        var prior = model.SamplePrior(2, 5, Token);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, Limit);
        Assert.Equal(Steps + 1, prior.Parameters.Count);
    }

    // Each prior reads the draws of earlier parameters, so its share of the plan must not run before they are drawn.
    [Fact]
    public void APriorReadsTheParametersDrawnBeforeIt()
    {
        var model = new Model();
        var first = model.Parameter("first", new Normal(0, 1));
        var shared = first * 3;
        var second = model.Parameter("second", new Uniform(-1, 1));
        model.Parameter("third", new Normal(shared, 1e-9));
        model.Parameter("fourth", new Normal(shared + (1000 * second), 1e-9));
        var draws = model.SamplePrior(50, 9, Token);
        for (var i = 0; i < draws.Draws; i++)
        {
            var draw = draws.GetDraw(0, i);
            Assert.Equal(3 * draw["first", 0], draw["third", 0], 6);
            Assert.Equal(3 * draw["first", 0] + (1000 * draw["second", 0]), draw["fourth", 0], 6);
        }
    }

    [Fact]
    public void OutcomesOnOneCurveMatchModelsWithOneOutcomeEach()
    {
        string[] names = ["value", "count", "successes", "again"];
        var all = Curve(names);
        var source = all.SamplePrior(20, 11, Token);
        var together = all.PredictExpectedResponse(source, Token);
        foreach (var name in names)
        {
            var alone = Curve(name);
            var expected = alone.PredictExpectedResponse(alone.SamplePrior(20, 11, Token), Token);
            Assert.All(Enumerable.Range(0, expected[name].Length),
                i => Assert.Equal(expected[name].Draws(i), together[name].Draws(i)));
        }

        static Model Curve(params string[] names)
        {
            var model = new Model();
            double[] x = [0, 0.5, 1.2, 2];
            var scale = model.Parameter("scale", new HalfNormal(1));
            var curve = model.GaussianProcess("curve", x, lengthScale: 1, variance: scale + 0.5).Values;
            var rate = Functions.Exp(curve);
            foreach (var name in names)
            {
                switch (name)
                {
                    case "value": model.Outcome(name, new Normal(curve, 1), x.Length); break;
                    case "count": model.Outcome(name, new Poisson(rate), x.Length); break;
                    case "successes": model.Outcome(name, new Binomial(Functions.Logistic(curve)), [3, 4, 5, 6]); break;
                    default: model.Outcome(name, new Normal(rate, scale), x.Length); break;
                }
            }

            return model;
        }
    }

    [Fact]
    public void EveryOutcomeThatSharesNewGroupsRecordsThem()
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity).WithVarying(groups, design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var effect = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var mapping = effect.ForPrediction<string>(design, ["new", "a", "new"]);
        model.OutcomeWithNewGroups("first", spec, design, beta, [mapping], standardDeviation: 1);
        model.OutcomeWithNewGroups("second", spec, design, beta, [mapping], standardDeviation: 1);
        model.Outcome("other", new Normal(beta.Values, 1), 1);

        var simulated = model.Simulate(model.SamplePrior(5, 3, Token), 13, Token);
        Assert.True(simulated["first"].Simulation!.UsesNewGroups);
        Assert.True(simulated["second"].Simulation!.UsesNewGroups);
        Assert.False(simulated["other"].Simulation!.UsesNewGroups);
    }

    private static Model Chain(Action<Model, int, Expr> declare)
    {
        var model = new Model();
        var start = model.Parameter("start", new Normal(0, 1));
        var x = start;
        for (var i = 0; i < Steps; i++)
        {
            x = (0.9 * x) + (0.1 * start);
            declare(model, i, x);
        }

        return model;
    }
}
