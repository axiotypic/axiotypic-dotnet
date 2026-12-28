// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PopulationPredictionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AnalysisPlan Plan(PopulationPrediction prediction = PopulationPrediction.ProbabilityPerTrial,
        PopulationGroup first = PopulationGroup.Fitted, PopulationGroup second = PopulationGroup.Fitted)
    {
        var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B"]);
        var target = PopulationTarget.Create("rate", "Census 2025", "visit", prediction,
            new PopulationCell(Profile.Empty.With("group", "A"), 1, first),
            new PopulationCell(Profile.Empty.With("group", "B"), 3, second));
        return AnalysisPlan.Create("visits", Formula.Binomial("successes", "trials").On(Formula.Intercept + group))
            .WithSample(SampleRule.RequireComplete("cell")).WithPopulation(target);
    }

    private static BoundPopulation Bind(AnalysisPlan plan)
    {
        DataFrame frame =
        [
            Series.Create<string>(["b", "a"], name: "cell"),
            Series.Create<string>(["B", "A"], name: "group"),
            Series.Create<int>([32, 2], name: "successes"),
            Series.Create<int>([40, 10], name: "trials"),
        ];
        return plan.Bind(StudyData.FromFrame("second", "v1", frame), RunRequest.Original(1)).Population!;
    }

    internal static void SavePlan(string folder)
    {
        using var file = File.Create(Path.Combine(folder, "population.plan.json"));
        Plan().Save(file);
    }

    internal static void CheckPlan(string folder)
    {
        using var file = File.OpenRead(Path.Combine(folder, "population.plan.json"));
        var plan = AnalysisPlan.Load(file);
        using var expected = new MemoryStream();
        Plan().Save(expected);
        Assert.Equal(expected.ToArray(), File.ReadAllBytes(file.Name));
        var population = Bind(plan);
        var fit = GeneralizedLinearModel.FitBinomial(population.Specification, 50, 1e-10).GetFitOrThrow();
        Assert.Equal(0.65, fit.EstimatePopulation(population).Estimate, 1e-9);
        CheckDraws(population, 0.65, 0.35, 0.575);
    }

    [Fact]
    public void ExpectedSuccessesUseTheTotalTrialCount() =>
        CheckDraws(Bind(Plan(PopulationPrediction.ExpectedSuccesses)), 2.6, 1.4, 2.3);

    private static void CheckDraws(BoundPopulation population, double first, double second, double mean)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(2, seed: 1, cancellationToken: Token);
        var x = prior["x"].Draws();
        var next = prior.Reweight(draw => draw.Draw == 0 ? Math.Log(3) : 0, smooth: false, cancellationToken: Token).BeginUpdate();
        var index = (next.Fitted("x") - x[0]) / (x[1] - x[0]);
        var logits = (1 - 2 * index) * Expr.Constant([-Math.Log(4), Math.Log(4)]);
        next.Deterministic("rate", population.PopulationMeanFromLogits(logits));
        var rate = next.Update(cancellationToken: Token)["rate"];
        Assert.Equal([first, second], rate.Draws(), (x, y) => Math.Abs(x - y) < 1e-12);
        Assert.Equal(mean, rate.Summary().Mean, 1e-12);
    }

    [Fact]
    public void EachJointDrawUsesTheStudyDesignAndItsOwnCoefficients()
    {
        var population = Bind(Plan());
        var model = new Model();
        model.Coefficients("beta", population.Design.Schema, new Normal(0, 1));
        var draws = model.SamplePrior(16, seed: 41, cancellationToken: Token);
        var next = draws.BeginUpdate();
        var beta = next.FittedCoefficients("beta");
        Assert.Throws<ArgumentException>(() => Bind(Plan()).PopulationMean(beta));
        next.Deterministic("rate", population.PopulationMean(beta));
        var rates = next.Update(cancellationToken: Token)["rate"].Draws();
        var intercepts = draws["beta"].Draws(0);
        var slopes = draws["beta"].Draws(1);
        for (var i = 0; i < rates.Length; i++)
        {
            var a = 1 / (1 + Math.Exp(-intercepts[i]));
            var b = 1 / (1 + Math.Exp(-intercepts[i] - slopes[i]));
            Assert.Equal((a + 3 * b) / 4, rates[i], 1e-12);
        }
    }

    [Fact]
    public void IntegrateOverFreshEffectsWithinEachDrawAndKeepOneNewGroupSeparate()
    {
        var population = Bind(Plan(first: PopulationGroup.NewGroup, second: PopulationGroup.AverageOverGroups));
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var draws = model.SamplePrior(8, seed: 7, cancellationToken: Token);
        var next = draws.BeginUpdate();
        var x = next.Fitted("x");
        var logits = Expr.Constant([0, Math.Log(4)]);
        Assert.Throws<ArgumentException>(() => population.PopulationMeanFromLogits(logits));
        Assert.Throws<ArgumentException>(() => population.PopulationMeanFromLogits(logits, x, x));
        Assert.Throws<ArgumentException>(() => population.PopulationMeanFromLogits(x, x, logits));

        // A symmetric two-point distribution with draw-specific scale |x|. Its mean is zero.
        // Averaging the two probabilities integrates over it exactly. Plugging in zero would give 0.8.
        var fresh = Functions.Concat(x, -x);
        next.Deterministic("rate", population.PopulationMeanFromLogits(logits, x, fresh));
        var rates = next.Update(cancellationToken: Token)["rate"].Draws();
        var effects = draws["x"].Draws();
        for (var i = 0; i < rates.Length; i++)
        {
            var odds = Math.Exp(effects[i]);
            var one = odds / (1 + odds);
            var average = (4 * odds / (1 + 4 * odds) + 4 / (4 + odds)) / 2;
            Assert.Equal((one + 3 * average) / 4, rates[i], 1e-12);
        }
    }
}
