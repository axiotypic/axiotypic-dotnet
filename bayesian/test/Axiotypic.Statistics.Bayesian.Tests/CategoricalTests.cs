// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CategoricalTests
{
    private static readonly string[] s_labels = ["home", "school", "clinic"];
    private static readonly JsonElement s_reference = ReferenceFile.Load("categorical.json");
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(1691) { Chains = 2, Warmup = 200, Draws = 200 };

    [Fact]
    public void AnswerPositionsUseTheSuppliedLabelsAndKeepUnusedAnswers()
    {
        string[] labels = [.. s_labels];
        string[] rows = ["school", "home", "school"];
        var answers = new UnorderedAnswers(labels, rows);
        labels[0] = rows[0] = "edited";
        Assert.Equal(s_labels, answers.Labels);
        Assert.Equal([1, 0, 1], answers.Positions.ToArray());
        Assert.Equal(3, answers.Count);
        Assert.Throws<ArgumentNullException>("labels", () => new UnorderedAnswers(null!, rows));
        foreach (var invalid in (string[][])[[], ["a"], ["a", "a"], ["a", " "], ["a", null!]])
        {
            Assert.Throws<ArgumentException>("labels", () => new UnorderedAnswers(invalid, ["a"]));
        }

        Assert.Throws<ArgumentException>("answers", () => new UnorderedAnswers(s_labels, []));
        var error = Assert.Throws<ArgumentException>("answers", () => new UnorderedAnswers(s_labels, ["home", "School"]));
        Assert.Contains("'School' at row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PredictorsMustMatchBeforeTheModelReservesAName()
    {
        Assert.Throws<ArgumentException>("predictors", () => new Categorical());
        Assert.Throws<ArgumentNullException>("predictors", () => new Categorical(null!));
        Assert.Throws<ArgumentNullException>("predictors", () => new Categorical(default(DistributionInput)));
        Assert.Throws<ArgumentOutOfRangeException>("predictors", () => new Categorical(double.NaN));
        var model = new Model();
        var x = model.FreeParameter("x");
        var data = new UnorderedAnswers(s_labels, ["home", "school"]);
        foreach (var law in new[] { new Categorical(x), new Categorical(x, Expr.Constant([1, 2, 3])),
            new Categorical(x, new Model().FreeParameter("y")) })
        {
            Assert.Throws<ArgumentException>("distribution", () => model.Observe("where", law, data));
            Assert.Throws<ArgumentException>("answers", () => law.LogProbabilities(data));
        }

        var valid = new Categorical(x, 0);
        Assert.Throws<ArgumentOutOfRangeException>("count", () => model.Outcome("where", valid, s_labels, 0));
        Assert.Throws<ArgumentException>("labels", () => model.Outcome("where", valid, ["a", "a", "b"], 2));
        model.Observe("where", valid, data);
        Assert.Equal(-2 * Math.Log(3), Density.Evaluate(model, 0)[0], 1e-14);
    }

    [Fact]
    public void TwoAnswersGiveTheBinomialLogProbabilityAndSlope()
    {
        string[] labels = ["no", "yes"];
        foreach (var answer in new[] { 0, 1 })
        {
            var binary = new Model();
            binary.Observe("y", new Binomial(Logistic(binary.FreeParameter("x"))), Response.Binomial([answer], 1));
            var model = new Model();
            model.Observe("y", new Categorical(model.FreeParameter("x")), new UnorderedAnswers(labels, [labels[answer]]));
            foreach (var x in (double[])[-800, -740, -40, -3, -0.25, 0, 0.5, 1, 35, 50, 700, 800])
            {
                Close(Density.Evaluate(binary, x), Density.Evaluate(model, x), $"{answer} at {x}");
            }
        }
    }

    [Fact]
    public void SharedBinaryPredictorAccumulatesHitsAndMissesBeforeScaling()
    {
        int[] hits = [.. Enumerable.Repeat(1, 2001), .. new int[1000]];
        var binary = new Model();
        binary.Observe("y", new Binomial(Logistic(binary.FreeParameter("x"))), Response.Binomial(hits, 1));
        var model = new Model();
        string[] labels = ["no", "yes"];
        model.Observe("y", new Categorical(model.FreeParameter("x")),
            new UnorderedAnswers(labels, [.. hits.Select(i => labels[i])]));
        var x = Math.Log(2);
        Close(Density.Evaluate(binary, x), Density.Evaluate(model, x), "shared log odds");
    }

    [Fact]
    public void TinyWeightsCanHaveARepresentableSumAndSlope()
    {
        var model = new Model();
        var p = model.FreeParameter("p");
        var inputs = new DistributionInput[16];
        Array.Fill<DistributionInput>(inputs, 0);
        inputs[0] = Math.Log(4) - Log(p);
        var labels = Enumerable.Range(0, 17).Select(i => $"answer{i}").ToArray();
        model.Observe("y", new Categorical(inputs), new UnorderedAnswers(labels, [labels[1]]));

        // Each of the 16 other weights is p / 4. Their sum is 4p and the log probability is -log(1 + 4p).
        var result = Density.Evaluate(model, double.Epsilon);
        Assert.Equal(-4 * double.Epsilon, result[0]);
        Assert.Equal(-4, result[1]);
    }

    [Fact]
    public void LogProbabilitiesAndSlopesMatchFortyDigitReferences()
    {
        var cases = s_reference.GetProperty("cases");
        Assert.Equal(363, cases.GetArrayLength());
        foreach (var entry in cases.EnumerateArray())
        {
            var model = new Model();
            var law = new Categorical(model.FreeParameter("a"), model.FreeParameter("b"));
            var data = new UnorderedAnswers(s_labels, [s_labels[entry[2].GetInt32()]]);
            model.Observe("place", law, data);
            Close([entry[3].GetDouble(), entry[4].GetDouble(), entry[5].GetDouble()],
                Density.Evaluate(model, entry[0].GetDouble(), entry[1].GetDouble()), entry.GetRawText());
        }
    }

    // The agreed limit is relative, including for a slope much smaller than 1. Each subnormal exponential may
    // round by half the smallest double. Allow two such units for both terms, their sum and the reference.
    private static void Close(double[] expected, double[] actual, string name)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var limit = (1e-12 * Math.Abs(expected[i])) + (2 * double.Epsilon);
            Assert.True(Math.Abs(actual[i] - expected[i]) <= limit, $"{name}, entry {i}: {actual[i]:R}, expected {expected[i]:R}");
        }
    }

    [Fact]
    public void SubtractingTheNewReferencePreservesEveryLogProbability()
    {
        foreach (var answer in s_labels)
        {
            foreach (var (a, b) in ((double, double)[])[(0.3, 2.4), (-800, 800), (799.5, 800), (-36, -37), (0, 0)])
            {
                var original = Value(s_labels, answer, a, b);
                Assert.Equal(original, Value(["school", "home", "clinic"], answer, -a, b - a), 1e-12);
                Assert.Equal(original, Value(["clinic", "home", "school"], answer, -b, a - b), 1e-12);
            }
        }

        static double Value(string[] labels, string answer, double a, double b)
        {
            var model = new Model();
            var law = new Categorical(model.FreeParameter("a"), model.FreeParameter("b"));
            model.AddLogDensity(Sum(law.LogProbabilities(new UnorderedAnswers(labels, [answer]))));
            return Density.Evaluate(model, a, b)[0];
        }
    }

    [Fact]
    public void TheOrderedExampleGivesTheSameProbabilityOfYes()
    {
        var example = ReferenceFile.Load("ordered_logistic.json").GetProperty("yesOrNo");
        var labels = example.GetProperty("labels").Deserialize<string[]>()!;
        var x = ReferenceFile.Doubles(example.GetProperty("x"));
        var expected = ReferenceFile.Doubles(example.GetProperty("probabilityOfYes"));
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 5));
        var slope = model.Parameter("slope", new Normal(0, 1));
        model.Observe("y", new Categorical(intercept + (slope * x)),
            new UnorderedAnswers(labels, example.GetProperty("answers").Deserialize<string[]>()!));

        // An intercept here is the negative of the ordered model's threshold. Use its fit tolerances.
        var best = model.FitMaximumLikelihood(new BestFitOptions(1691), cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(example.GetProperty("logLikelihood").GetDouble(), best.LogLikelihood, 1e-8);
        Assert.Equal(-example.GetProperty("threshold").GetDouble(), best["intercept"].Value, 1.4e-5);
        Assert.Equal(example.GetProperty("slope").GetDouble(), best["slope"].Value, 3e-6);

        var fixedModel = new Model();
        fixedModel.Parameter("other", new Normal(0, 1));
        var eta = (example.GetProperty("slope").GetDouble() * Expr.Constant(x)) - example.GetProperty("threshold").GetDouble();
        fixedModel.Outcome("y", new Categorical(eta), labels, x.Length);
        var probabilities = fixedModel.PredictExpectedResponse(fixedModel.SamplePrior(1, 1691, Token), Token)["y"];
        for (var i = 0; i < x.Length; i++)
        {
            Assert.Equal(expected[i], probabilities.Draws((2 * i) + 1)[0], 1e-14);
        }
    }

    [Fact]
    public void ALabelThatNobodyChoseStillHasAPrediction()
    {
        var model = new Model();
        var group = model.Scope("survey");
        var school = group.Parameter("school", new Normal(0, 1));
        DistributionInput[] predictors = [school * Expr.Constant([-1, 1]), Math.Log(2)];
        var law = new Categorical(predictors);
        predictors[1] = 800;
        group.Observe("place", law, new UnorderedAnswers(s_labels, ["home", "school"]));
        string[] labels = [.. s_labels];
        group.Outcome("next", law, labels, 2);
        labels[2] = "edited";
        var draws = model.SamplePrior(4000, 1691, Token);
        var expected = model.PredictExpectedResponse(draws, Token);
        var simulated = model.Simulate(draws, 1692, Token);
        foreach (var name in new[] { "survey.place", "survey.next" })
        {
            var chance = expected[name];
            var positions = simulated[name];
            Assert.Equal((6, 2), (chance.Length, positions.Length));
            Assert.Equal(["0, home", "0, school", "0, clinic", "1, home", "1, school", "1, clinic"],
                Enumerable.Range(0, 6).Select(i => chance.Dimension!.ElementLabel(i)!));
            for (var i = 0; i < draws.Draws; i++)
            {
                var slope = draws.GetDraw(0, i)["survey.school"];
                for (var row = 0; row < 2; row++)
                {
                    var weight = Math.Exp(row == 0 ? -slope : slope);
                    var p = chance.Row(0, i).Slice(3 * row, 3);
                    Assert.Equal(1 / (3 + weight), p[0], 1e-14);
                    Assert.Equal(weight / (3 + weight), p[1], 1e-14);
                    Assert.Equal(2 / (3 + weight), p[2], 1e-14);
                }
            }

            // The standard error of a share in 4,000 draws is at most 0.008.
            for (var row = 0; row < 2; row++)
            {
                var answers = positions.Draws(row);
                Assert.All(answers, k => Assert.Contains(k, (double[])[0, 1, 2]));
                for (var k = 0; k < 3; k++)
                {
                    Assert.Equal(chance.Draws((3 * row) + k).Average(), answers.Count(a => a == k) / 4000.0, 0.04);
                }
            }
        }
    }

    [Fact]
    public void ScalarAndRowPredictorsCanShareParameters()
    {
        var model = new Model();
        var a = model.FreeParameter("a");
        var b = model.FreeParameter("b", new Dimension("row", 3));
        var law = new Categorical(a, a + b, -b, 1);
        model.Observe("place", law, new UnorderedAnswers(["a", "b", "c", "d", "e"], ["b", "d", "a"]));
        GraphTests.CheckGradient(model.Compile(), [0.5, -3, 2, 0.4]);
    }

    [Fact]
    public void NewAnswersCanUpdateAnEarlierFit()
    {
        var model = new Model();
        model.Parameter("school", new Normal(0, 1));
        var prior = model.SamplePrior(500, 1691, Token);
        var update = prior.BeginUpdate();
        var law = new Categorical(update.Retain("school"), 0);
        update.Observe("place", law, new UnorderedAnswers(s_labels, ["school", "clinic"]));
        update.Outcome("next", law, s_labels, 1);
        var fit = update.Update(cancellationToken: Token);
        var chance = update.PredictExpectedResponse(fit, Token)["next"];
        var simulated = update.Simulate(fit, 1692, Token)["place"];
        Assert.Equal((3, 2), (chance.Length, simulated.Length));
        for (var i = 0; i < fit.Draws; i++)
        {
            var weight = Math.Exp(fit.GetDraw(0, i)["school"]);
            Assert.Equal(weight / (2 + weight), chance.Row(0, i)[1], 1e-14);
        }
    }

    [Fact]
    public void TheGuideFitsAndScoresOneAnswerPerRow()
    {
        string[] answers = ["home", "school", "clinic", "school", "home", "school", "home", "school"];
        double[] distance = [-2, -1, 0, 1, 2, -1, 0, 1];
        var model = new Model();
        var school = model.Parameter("school", new Normal(0, 1));
        var clinic = model.Parameter("clinic", new Normal(0, 1));
        model.Observe("place", new Categorical(school * distance, clinic * distance), new UnorderedAnswers(s_labels, answers));
        model.Outcome("next", new Categorical(school, clinic), s_labels, count: 1);
        var fit = model.Sample(Short, cancellationToken: Token);
        var chance = model.PredictExpectedResponse(fit, Token)["place"];
        var terms = model.LogLikelihood(fit, "place", Token);
        var loo = terms.Loo(Token);
        Assert.Equal(answers.Length, loo.Pointwise.Count);
        Assert.All(loo.Pointwise, score => Assert.True(score.Elpd < 0));
        var values = terms.AsTensorSpan();
        for (var row = 0; row < answers.Length; row++)
        {
            var k = Array.IndexOf(s_labels, answers[row]);
            Assert.Equal(Math.Log(chance.Draws((3 * row) + k)[0]), values[0, 0, row], 1e-13);
        }

        // Only the row with distance zero names the clinic. Its log probability is always log(1/3).
        var leave = loo.LeaveOut(2);
        var fresh = new Model();
        var first = fresh.Parameter("school", new Normal(0, 1));
        var second = fresh.Parameter("clinic", new Normal(0, 1));
        Categorical Law(double[] x) => new(first * x, second * x);
        var refit = leave.Prepare(fresh, Law(leave.Training(distance)), Law(leave.HeldOut(distance)));
        var training = refit.Training.Sample(Short, cancellationToken: Token);
        Assert.Equal(-Math.Log(3), refit.LogPredictiveDensity(training, Token), 1e-12);
        Assert.Throws<ArgumentException>("heldOut", () =>
            leave.Prepare(fresh, Law(leave.Training(distance)), new Categorical(first)));

        var report = model.CrossValidate("place", [0, 1, 0, 1, 0, 1, 0, 1], Short, rebuild: split =>
            split.Prepare(fresh, Law(split.Training(distance)), Law(split.HeldOut(distance))),
            checks: new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0), cancellationToken: Token);
        Assert.True(report.IsComplete);
        Assert.True(report.Elpd < 0);
    }

    [Fact]
    public void UnlabeledPositionsCannotHideConflictingAnswers()
    {
        var count = new Model();
        count.Observe("place", new Poisson(0.5), Response.Poisson([0, 1, 0, 1]));
        CheckLabelOrder(count, Answers(s_labels), Answers(["school", "home", "clinic"]), ["a", "b", "c", "d"]);

        static Model Answers(string[] labels)
        {
            var model = new Model();
            model.Observe("place", new Categorical(0, 0),
                new UnorderedAnswers(labels, [labels[0], labels[1], labels[0], labels[1]]));
            return model;
        }
    }

    internal static void CheckLabelOrder(Model unlabeled, Model first, Model second, string[] keys)
    {
        var models = new[] { unlabeled, first, second }.Select(model =>
        {
            model.IdentifyObservations(new("place", keys, "answers", "baseline"));
            var level = model.Parameter("level", new Normal(0, 1));
            model.Outcome("next", new Normal(level, 1), 1);
            return model.Compile();
        }).ToArray();
        var scores = models.Select(model => model.LogLikelihood(model.Sample(Short, cancellationToken: Token), "place", Token)
            .Waic(Token)).ToArray();

        // The unlabeled model alone is compatible with either set of labels.
        foreach (var pair in (int[][])[[0, 1], [0, 2]])
        {
            Assert.Equal(2, Rank(pair).Models.Count);
            Assert.NotNull(Average(pair).Predictions);
        }

        foreach (var order in (int[][])[[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]])
        {
            var ranking = Assert.Throws<ArgumentException>(() => Rank(order));
            Assert.Contains("labels of the answers differ", ranking.Message, StringComparison.Ordinal);
            var average = Assert.Throws<ArgumentException>(() => Average(order));
            Assert.Contains("labels of the answers differ", average.Message, StringComparison.Ordinal);
        }

        ModelRanking Rank(int[] order) =>
            ModelRanking.Create(order.Select(i => KeyValuePair.Create($"model{i}", scores[i])));

        // ModelAverage sorts by name. Assign the names in the order under test.
        ModelAverage Average(int[] order) =>
            ModelAverage.Predict(order.Select((i, k) => new ModelCandidate($"model{k}", 1, models[i], (ulong)(29 + i),
                "identity", [new("next", ["tomorrow"], "level", "baseline")])), 256, 28, cancellationToken: Token);
    }

    [Fact]
    public void CommonPredictorsSupportAutomaticRefitsAndScoresKeepTheirLabels()
    {
        var scores = new[] { s_labels, [.. s_labels.Reverse()] }.Select(labels =>
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            model.Observe("place", new Categorical(x, -x), new UnorderedAnswers(labels, [.. labels, labels[1]]));
            var fit = model.Sample(Short, cancellationToken: Token);
            var score = model.LogLikelihood(fit, "place", Token).Loo(Token);
            var refit = model.LeaveOut(score, 3);
            Assert.Equal(4, score.Pointwise.Count);
            Assert.Equal((-3 * Math.Log(3)) - (0.5 * Math.Log(2 * Math.PI)), refit.Training.Evaluate([0], new double[1]), 1e-12);
            return score;
        }).ToArray();
        var error = Assert.Throws<ArgumentException>(() => ModelComparison.Compare(scores[0], scores[1]));
        Assert.Contains("labels", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void MeanProbabilitiesMatchNumericalIntegration()
    {
        var model = new Model();
        var law = new Categorical(model.Parameter("school", new Normal(0, 1.5)), model.Parameter("clinic", new Normal(0, 1.5)));
        var answers = new UnorderedAnswers(s_labels,
            [.. Enumerable.Repeat("home", 50), .. Enumerable.Repeat("school", 30), .. Enumerable.Repeat("clinic", 20)]);
        model.Observe("place", law, answers);
        model.Outcome("next", law, s_labels, 1);
        var fit = model.Sample(new NutsOptions(1691) { Chains = 4, Warmup = 1000, Draws = 4000 }, cancellationToken: Token);
        Assert.Equal(0, fit.Divergences);
        var probability = model.PredictExpectedResponse(fit, Token)["next"];
        for (var k = 0; k < s_labels.Length; k++)
        {
            var expected = s_reference.GetProperty("means")[k].GetDouble();
            var summary = probability.Summary(k, 0.9, Token);
            TestContext.Current.TestOutputHelper?.WriteLine($"{s_labels[k]}, seed 1691: {summary}");
            Assert.True(summary.EffectiveSampleSize >= 2000);
            Assert.True(summary.RHat <= 1.01);
            Assert.InRange((summary.Mean - expected) / summary.MonteCarloStandardError, -5, 5);
        }
    }
}
