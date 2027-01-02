// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ModelRankingTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("stacking.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheRankingMatchesArviZ(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        double[][] elpd = [.. reference.GetProperty("scores").EnumerateArray().Select(ReferenceFile.Doubles)];
        var order = reference.GetProperty("order").EnumerateArray().Select(k => k.GetInt32()).ToArray();
        var differences = ReferenceFile.Doubles(reference.GetProperty("differences"));
        var errors = ReferenceFile.Doubles(reference.GetProperty("standardErrors"));
        var arviz = ReferenceFile.Doubles(reference.GetProperty("arvizWeights"));
        var exact = ReferenceFile.Doubles(reference.GetProperty("exactWeights"));
        // The script measures the error of the optimizer in ArviZ, and stops if it is above this.
        var tolerance = s_reference.GetProperty("arvizTolerance").GetDouble();

        var ranking = ModelRanking.Create(elpd.Select((values, k) => KeyValuePair.Create($"{k}", Score(values))));

        Assert.Equal(order.Select(k => $"{k}"), ranking.Models.Select(model => model.Name));
        Assert.Equal(1, ranking.Models.Sum(model => model.Weight), 1e-14);
        foreach (var model in ranking.Models)
        {
            var k = int.Parse(model.Name, CultureInfo.InvariantCulture);
            Assert.Equal(differences[k], model.Comparison.ElpdDifference, 1e-12 * (1 + Math.Abs(differences[k])));
            Assert.Equal(errors[k], model.Comparison.StandardError, 1e-12 * (1 + errors[k]));
            Assert.Equal(arviz[k], model.Weight, tolerance);
            Assert.Equal(exact[k], model.Weight, 1e-9);
            Assert.True(model.Weight >= 0);
        }
    }

    [Fact]
    public void EachDifferenceHasTheBitsOfAPairedComparison()
    {
        var rng = new Philox(5);
        var scores = Enumerable.Range(0, 6).ToDictionary(k => $"model {k}", _ => Score(Noise(rng, 17)));
        var ranking = ModelRanking.Create(scores);
        var best = scores.MaxBy(pair => pair.Value.Elpd);
        Assert.Equal(best.Key, ranking.Models[0].Name);
        Assert.Equal(0, ranking.Models[0].Comparison.ElpdDifference);
        Assert.Equal(0, ranking.Models[0].Comparison.StandardError);
        Assert.Equal(scores.Values.Select(score => score.Elpd).OrderDescending(), ranking.Models.Select(m => m.Score.Elpd));
        foreach (var model in ranking.Models)
        {
            Assert.Same(scores[model.Name], model.Score);
            var expected = ModelComparison.Compare(best.Value, model.Score);
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.ElpdDifference),
                BitConverter.DoubleToInt64Bits(model.Comparison.ElpdDifference));
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected.StandardError),
                BitConverter.DoubleToInt64Bits(model.Comparison.StandardError));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e-9)]
    public void TwoCopiesOfAModelShareTheWeightOfOne(double change)
    {
        var elpd = ReferenceFile.Find(s_cases, "two models that both help").GetProperty("scores").EnumerateArray()
            .Select(ReferenceFile.Doubles).ToArray();
        // A small change in some units gives a copy that is only nearly the same.
        double[] copy = [.. elpd[0].Select((value, i) => value + (i % 2 == 0 ? change : -change))];
        var alone = StackingWeights.Solve(elpd);
        var both = StackingWeights.Solve([elpd[0], elpd[1], copy]);
        Assert.InRange(alone[0], 0.1, 0.9);
        Assert.Equal(alone[0], both[0] + both[2], 1e-7);
        Assert.Equal(alone[1], both[1], 1e-7);
        if (change == 0)
        {
            Assert.Equal(both[0], both[2], 1e-3);
        }
    }

    [Fact]
    public void StackingRejectsASquareThatCannotFitInAnArray()
    {
        // 65,536 squared would wrap to zero. The input needs only the references to one score.
        var scores = Enumerable.Repeat<double[]>([0], 65536).ToArray();
        Assert.Throws<OverflowException>(() => StackingWeights.Solve(scores));
    }

    [Fact]
    public void NoOtherWeightsAreMuchBetter()
    {
        var rng = new Philox(686);
        for (var trial = 0; trial < 400; trial++)
        {
            var models = 1 + trial % 12;
            var units = 1 + trial * 7 % 90;
            // From models that hardly differ to models whose densities have a ratio that rounds to zero.
            var spread = Math.Pow(10, trial % 9 - 5);
            var elpd = Enumerable.Range(0, models).Select(_ => Noise(rng, units, spread)).ToArray();
            if (models > 2)
            {
                elpd[1] = [.. elpd[0]];
            }

            var weights = StackingWeights.Solve(elpd);
            Assert.True(StackingWeights.Gap(elpd, weights) <= StackingWeights.LargestGap, $"Seed 686, trial {trial}");
            Assert.All(weights, weight => Assert.InRange(weight, 0, 1));
            Assert.Equal(1, weights.Sum(), 1e-14);
        }

        // The bound must notice weights that are wrong.
        double[][] known = [[0, 0, -3], [-3, -3, 0]];
        Assert.True(StackingWeights.Gap(known, [0.5, 0.5]) > 0.01);
    }

    [Fact]
    public void AModelThatFailsForOneUnitIsStillWeighted()
    {
        // The other model alone has a density of zero for the last unit, once divided by the largest. So the share of each
        // model is the share of units that only it can explain.
        double[] first = [0, 0, 0, -1e4];
        double[] second = [-1e4, -1e4, -1e4, 0];
        var weights = StackingWeights.Solve([first, second]);
        Assert.Equal(0.75, weights[0], 1e-9);
        Assert.Equal(1, StackingWeights.Solve([[-double.MaxValue], [double.MaxValue]])[1], 1e-9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ScoresFromDifferentDataAreRefusedInAnyPosition(int position)
    {
        double[] elpd = [-1, -2, -3];
        var target = Target(3);
        (PredictiveScore Score, string Reason)[] others =
        [
            (Score(elpd, target with { Name = "z" }), "response names"),
            (Score(elpd, target with { Kind = LikelihoodKind.Probability }), "probabilities"),
            (Score(elpd, target with { Data = [0, 2, 1] }), "observed values"),
            (Score(elpd, target with { Trials = [4, 4, 4] }), "trial counts"),
            (Score(elpd, target with { UpperCounts = [4, 4, 4] }), "count ranges"),
            (Score([-1, -2], target with { Groups = [0, 0, 1] }), "grouping"),
            (new PredictiveScore(target, PredictiveCriterion.Waic, Units(elpd), null), "WAIC"),
        ];
        foreach (var (other, reason) in others)
        {
            var scores = Enumerable.Range(0, 4).Select(k => KeyValuePair.Create($"model {k}", k == position ? other : Score(elpd)));
            var error = Assert.Throws<ArgumentException>("scores", () => ModelRanking.Create(scores));
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            Assert.Contains($"'model {position}'", error.Message, StringComparison.Ordinal);
            Assert.Contains($"'model {(position == 0 ? 1 : 0)}'", error.Message, StringComparison.Ordinal);
        }

        var reloaded = Enumerable.Range(0, 4).Select(k => KeyValuePair.Create($"model {k}",
            Score(elpd, k == position ? target with { Data = null } : target)));
        var missing = Assert.Throws<InvalidOperationException>(() => ModelRanking.Create(reloaded));
        Assert.StartsWith("TrainingDataRequired.", missing.Message, StringComparison.Ordinal);
        Assert.Contains($"'model {position}'", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamesMustBePresentAndDistinct()
    {
        var score = Score([-1, -2]);
        Assert.Throws<ArgumentNullException>("scores", () => ModelRanking.Create(null!));
        Assert.Throws<ArgumentException>("scores", () => ModelRanking.Create([]));
        Assert.Throws<ArgumentException>("scores", () => ModelRanking.Create([KeyValuePair.Create(" ", score)]));
        Assert.Throws<ArgumentException>("scores", () => ModelRanking.Create([KeyValuePair.Create("a", (PredictiveScore)null!)]));
        var error = Assert.Throws<ArgumentException>("scores",
            () => ModelRanking.Create([KeyValuePair.Create("a", score), KeyValuePair.Create("a", score)]));
        Assert.Contains("'a' is repeated", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OneModelHasAllTheWeight()
    {
        var ranking = ModelRanking.Create([KeyValuePair.Create("only", Score([-1, -2]))]);
        Assert.Equal(1, Assert.Single(ranking.Models).Weight);
        Assert.True(ranking.HasClearBest);
        Assert.DoesNotContain("chance", ranking.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTableRepeatsWarningsAndDoubts()
    {
        PointwiseScore[] flagged = [new(0, -1.5, 0, 0.93, true), new(1, -1, 0, 0.2, false), new(2, -1, 0, 0.8, true)];
        PointwiseScore[] unknown = [new(0, -9, 0, double.PositiveInfinity, true), new(1, -8, 0, 0.1, false), new(2, -9, 0, 0, false)];
        var ranking = ModelRanking.Create(
        [
            KeyValuePair.Create("far\n", new PredictiveScore(Target(3), PredictiveCriterion.PsisLoo, unknown, null)),
            KeyValuePair.Create("close", new PredictiveScore(Target(3), PredictiveCriterion.PsisLoo, flagged, null)),
            KeyValuePair.Create("best", Score([-1, -1.25, -1])),
        ]);
        Assert.False(ranking.HasClearBest);
        Assert.Equal([false, false, true], ranking.Models.Select(model => model.IsClearlyWorse));
        // The differences are -0.5, 0.25 and 0, and then -8, -6.75 and -8. The best model wins one unit and the second another.
        var expected = """
            Models ranked by PSIS-LOO on 3 units, best first.

            Model    ELPD  Difference  Paired SE  Weight  Warnings
            -----  ------  ----------  ---------  ------  --------
            best    -3.25        0.00       0.00    1.00         0
            close   -3.50       -0.25       0.66    0.00         2
            far\n  -26.00      -22.75       1.25    0.00         1

            Warning: The score of 'close' is unreliable. 2 of 3 units have a Pareto k at or above the limit. The largest is 0.93.

            Warning: The score of 'far\n' is unreliable. 1 of 3 units has a Pareto k at or above the limit. For at least one, it could not be estimated.

            Note: Not clearly worse than 'best': 'close'. Each difference is at most 4 or at most twice its standard error, so it can be due to chance.

            Note: The best of several models tends to look better than it is, because luck helps to decide which one comes first.

            """.ReplaceLineEndings("\n");
        Assert.Equal(expected, ranking.ToString(CultureInfo.InvariantCulture));
        var german = ranking.ToString(CultureInfo.GetCultureInfo("de-DE"));
        Assert.Contains("-3,25", german, StringComparison.Ordinal);
        Assert.Contains("The largest is 0,93.", german, StringComparison.Ordinal);

        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(expected, $"{ranking}");
            Assert.Equal(german, ranking.ToString(null));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void TheContentHoldsEveryNumberAndEveryWarning()
    {
        PredictiveScore Waic(double[] elpd, params int[] flagged) => new(Target(elpd.Length), PredictiveCriterion.Waic,
            [.. elpd.Select((value, i) => new PointwiseScore(i, value, 0, null, flagged.Contains(i)))], null);
        var scores = new Dictionary<string, PredictiveScore>
        {
            ["a"] = Waic([-1, -1.5, -2, -1.25], 2),
            ["b"] = Waic([-1.5, -1.25, -1, -2], 0, 1, 3),
            ["c"] = Waic([-4e10, -1, -1, -1]),
        };
        var ranking = ModelRanking.Create(scores);
        var blocks = ranking.ToContent(new() { MaxDigits = 1, MaxRows = 1 }).Blocks;

        var table = Assert.IsType<TableBlock>(blocks[0]);
        Assert.Equal("Models ranked by WAIC on 4 units, best first.", table.Title!.ToString());
        Assert.Equal(["Model", "ELPD", "Difference", "Paired SE", "Weight", "Warnings"], table.Columns.Select(c => c.Text.ToString()));
        Assert.Equal(ranking.Models.Select(model => string.Join(' ', model.Name, Digits(model.Score.Elpd),
                Digits(model.Comparison.ElpdDifference), Digits(model.Comparison.StandardError), Digits(model.Weight),
                model.Score.WarningCount.ToString(CultureInfo.InvariantCulture))),
            table.Rows.Select(row => string.Join(' ', row)));
        Assert.Contains("-4E+10", table.Rows[2].Select(cell => cell.ToString()));
        Assert.Empty(table.Notes);

        var callouts = blocks.Skip(1).Cast<CalloutBlock>().ToArray();
        foreach (var model in ranking.Models.Where(model => model.Score.WarningCount > 0))
        {
            var count = model.Score.WarningCount;
            Assert.Single(callouts, callout => callout.Kind == CalloutKind.Warning && callout.Text.ToString() ==
                $"The score of '{model.Name}' is unreliable. {count} of 4 units {(count == 1 ? "has" : "have")} " +
                "a log likelihood that varies too much between draws.");
        }

        Assert.Equal(2, callouts.Count(callout => callout.Kind == CalloutKind.Warning));
        Assert.Equal(2, callouts.Count(callout => callout.Kind == CalloutKind.Note));
        Assert.Throws<ArgumentNullException>("options", () => ranking.ToContent(null!));

        static string Digits(double value) =>
            value.ToString(Math.Abs(value) < 1e10 ? "F2" : "G6", CultureInfo.InvariantCulture);
    }

    [Theory]
    // A difference of 3.2 and one of 4.8, both with a standard error of 0.3.
    [InlineData(-0.4, 0.1, false)]
    [InlineData(-0.6, 0.1, true)]
    // A difference of 8 with a standard error of 4.2, and one of 8.8 with the same error.
    [InlineData(-1, 1.4, false)]
    [InlineData(-1.1, 1.4, true)]
    public void AModelIsClearlyWorseOnlyIfTheDifferenceIsLargeAndCertain(double mean, double spread, bool expected)
    {
        double[] other = [.. Enumerable.Range(0, 8).Select(i => mean + (i % 2 == 0 ? spread : -spread))];
        var ranking = ModelRanking.Create([KeyValuePair.Create("a", Score(new double[8])), KeyValuePair.Create("b", Score(other))]);
        Assert.Equal(expected, ranking.Models[1].IsClearlyWorse);
        Assert.Equal(expected, ranking.HasClearBest);
    }

    [Fact]
    public void ARankingOfModelsThatOnlyDifferByLuckSaysSo()
    {
        var rng = new Philox(21);
        for (var trial = 0; trial < 20; trial++)
        {
            var ranking = ModelRanking.Create(
                Enumerable.Range(0, 40).Select(k => KeyValuePair.Create($"{k}", Score(Noise(rng, 50)))));
            Assert.Contains("luck", ranking.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        var clear = ModelRanking.Create([KeyValuePair.Create("a", Score([-1, -1.1, -1])),
            KeyValuePair.Create("b", Score([-5, -5, -5])), KeyValuePair.Create("c", Score([-5, -5, -6]))]);
        Assert.True(clear.HasClearBest);
        Assert.DoesNotContain("luck", clear.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        var single = ModelRanking.Create([KeyValuePair.Create("a", Score([-1])), KeyValuePair.Create("b", Score([-9]))]);
        Assert.False(single.HasClearBest);
        Assert.Contains("A single unit gives no standard error", single.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMixTakesWholeDrawsInProportionToTheWeights()
    {
        var ranking = Ranking();
        var (low, high) = (Predict(-100, 2, 300, "extra"), Predict(100, 1, 500));
        var predictions = new Dictionary<string, Predictions> { ["high"] = high, ["low"] = low };
        var mix = ranking.MixPredictions(predictions, 8, TestContext.Current.CancellationToken);

        Assert.Equal((1, 500, 8UL), (mix.Chains, mix.Draws, mix.Seed));
        Assert.Equal("y", Assert.Single(mix.Variables).Name);
        var weight = ranking.Models.Single(model => model.Name == "low").Weight;
        Assert.InRange(weight, 0.2, 0.8);
        Assert.InRange(mix.Models.Count(name => name == "low") - 500 * weight, -1, 1);
        // The first draws are a mix too.
        Assert.InRange(mix.Models.Take(100).Count(name => name == "low"), 20, 80);

        // Each draw is a complete row of its model, and no row occurs twice.
        var rows = predictions.ToDictionary(pair => pair.Key, pair => Rows(pair.Value).ToHashSet());
        var mixed = Rows(mix).ToArray();
        for (var i = 0; i < mixed.Length; i++)
        {
            Assert.Contains(mixed[i], rows[mix.Models[i]]);
        }

        Assert.Equal(500, mixed.Distinct().Count());
        var summary = mix["y"].Summary(0, 0.9, TestContext.Current.CancellationToken);
        Assert.True(double.IsNaN(summary.RHat) && double.IsNaN(summary.EffectiveSampleSize));
        Assert.Equal(mixed, Rows(ranking.MixPredictions(predictions, 8, TestContext.Current.CancellationToken)));
        Assert.NotEqual(mixed, Rows(ranking.MixPredictions(predictions, 9, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void EveryDrawHasTheSameChanceToEnterAMix()
    {
        var ranking = Ranking();
        var predictions = new Dictionary<string, Predictions> { ["high"] = Predict(100, 1, 10), ["low"] = Predict(-100, 1, 7) };
        var counts = predictions.ToDictionary(pair => pair.Key,
            pair => Rows(pair.Value).ToDictionary(row => row, _ => 0));
        const int mixes = 4000;
        for (var seed = 0UL; seed < mixes; seed++)
        {
            var mix = ranking.MixPredictions(predictions, seed, TestContext.Current.CancellationToken);
            foreach (var (row, name) in Rows(mix).Zip(mix.Models))
            {
                counts[name][row]++;
            }
        }

        foreach (var model in ranking.Models)
        {
            var draws = counts[model.Name];
            var chance = 7 * model.Weight / draws.Count;
            // Five binomial standard errors.
            var allowed = 5 * Math.Sqrt(mixes * chance * (1 - chance));
            Assert.All(draws.Values, count => Assert.InRange(count, mixes * chance - allowed, mixes * chance + allowed));
        }
    }

    [Fact]
    public void AnUnnamedPredictionCannotHideConflictingElementOrders()
    {
        var token = TestContext.Current.CancellationToken;
        var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>
        {
            ["first"] = Score([0, 0]),
            ["second"] = Score([-1, -1]),
            ["third"] = Score([-2, -2]),
        });
        var predictions = new Dictionary<string, Predictions>
        {
            ["first"] = PredictRows(new Dimension("place", 2)),
            ["second"] = PredictRows(new Dimension("place", ["a", "b"])),
            ["third"] = PredictRows(new Dimension("place", ["b", "a"])),
        };

        var error = Assert.Throws<ArgumentException>("predictions", () => ranking.MixPredictions(predictions, 1, token));
        Assert.Contains("'second'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'third'", error.Message, StringComparison.Ordinal);
        predictions["third"] = predictions["second"];
        Assert.Equal(2, ranking.MixPredictions(predictions, 1, token)["z"].Length);

        Predictions PredictRows(Dimension place)
        {
            var model = new Model();
            model.Deterministic("z", model.Parameter("mu", new Normal(0, 1), place) * 2, place);
            return model.PredictExpectedResponse(model.SamplePrior(20, 1, token), token);
        }
    }

    // Standardized coefficients are a calculation, so the expected responses include them and not those of the other form.
    [Theory]
    [InlineData(ParameterCoordinates.Values, false)]
    [InlineData(ParameterCoordinates.Values, true)]
    [InlineData(ParameterCoordinates.Standardized, false)]
    [InlineData(ParameterCoordinates.Standardized, true)]
    public void AMixHasNoCoefficientsOfDifferentPredictors(ParameterCoordinates coordinates, bool oneHasMore)
    {
        var token = TestContext.Current.CancellationToken;
        var low = PredictRegression(new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [-1, 0, 2, 4]));
        var other = new DesignMatrixBuilder().Intercept().Continuous<double>("weight", [3, -1, 0.5, 2]);
        var high = PredictRegression(oneHasMore ? other.Continuous<double>("age", [0.5, -1, 1, 0]) : other);
        Assert.Equal(coordinates == ParameterCoordinates.Standardized, low.Variables.Any(variable => variable.Name == "beta"));
        var mix = Ranking().MixPredictions([KeyValuePair.Create("low", low), KeyValuePair.Create("high", high)], 1, token);
        Assert.Equal(["y"], mix.Variables.Select(variable => variable.Name));
        Assert.Equal(["high", "low"], mix.Models.Distinct().Order());

        Predictions PredictRegression(DesignMatrixBuilder columns)
        {
            var design = columns.Build();
            var model = new Model();
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1), coordinates);
            model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), beta, 1);
            return model.PredictExpectedResponse(model.SamplePrior(20, 1, token), token);
        }
    }

    [Fact]
    public void MixingCategoryPredictionsRequiresTheSameUnitsAndTrialTotals()
    {
        var token = TestContext.Current.CancellationToken;
        var ranking = Ranking();
        var probabilities = PredictAnswers(false);
        var ten = PredictAnswers(false, 10);
        Assert.Throws<ArgumentException>(() => Mix(probabilities, ten));
        Assert.Throws<ArgumentException>(() => Mix(ten, probabilities));
        Assert.Throws<ArgumentException>(() => Mix(ten, PredictAnswers(false, 11)));
        Assert.Equal(5, Mix(ten, PredictAnswers(false, 10))["next"].Row(0, 0)[0]);
        Assert.Equal(0.5, Mix(probabilities, PredictAnswers(false))["next"].Row(0, 0)[0]);
        Assert.Throws<ArgumentException>(() => Mix(probabilities, PredictMultinomial(false, 10)));

        foreach (var simulate in new[] { false, true })
        {
            var counts = PredictAnswers(simulate, 3, 7);
            Assert.Equal(4, Mix(counts, PredictMultinomial(simulate, 3, 7))["next"].Length);

            // The total across rows is the same, but the totals within each row differ.
            Assert.Throws<ArgumentException>(() => Mix(counts, PredictAnswers(simulate, 7, 3)));
            Assert.Throws<ArgumentException>(() => Mix(counts, PredictMultinomial(simulate, 7, 3)));
        }

        MixedPredictions Mix(Predictions first, Predictions second) => ranking.MixPredictions(
            [KeyValuePair.Create("low", first), KeyValuePair.Create("high", second)], 1, token);

        Predictions PredictMultinomial(bool simulate, params int[] trials)
        {
            var model = new Model();
            model.Parameter("level", new Normal(0, 1));
            model.Outcome("next", new Multinomial(Expr.Constant([0.5, 0.5])), trials);
            var prior = model.SamplePrior(20, 1, token);
            return simulate ? model.Simulate(prior, 2, token) : model.PredictExpectedResponse(prior, token);
        }

        Predictions PredictAnswers(bool simulate, params int[] trials)
        {
            var model = new Model();
            model.Parameter("level", new Normal(0, 1));
            string[] labels = ["a", "b"];
            if (trials.Length == 0)
            {
                model.Outcome("next", new Categorical(0), labels, count: 1);
            }
            else
            {
                model.Outcome("next", new Categorical(0), labels, trials);
            }

            var prior = model.SamplePrior(20, 1, token);
            return simulate ? model.Simulate(prior, 2, token) : model.PredictExpectedResponse(prior, token);
        }
    }

    [Fact]
    public void AMixRefusesPredictionsThatDoNotMatch()
    {
        var token = TestContext.Current.CancellationToken;
        var ranking = Ranking();
        var low = Predict(-100, 1, 20);
        Assert.Contains("'high'", Refuse(("low", low)), StringComparison.Ordinal);
        Assert.Contains("'other'", Refuse(("low", low), ("high", low), ("other", low)), StringComparison.Ordinal);
        Assert.Contains("repeated", Refuse(("low", low), ("low", low)), StringComparison.Ordinal);

        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Outcome("y", new Normal(mu, 1), 3);
        var prior = model.SamplePrior(20, 1, token);
        Assert.Contains("3", Refuse(("low", low), ("high", model.Simulate(prior, 2, token))), StringComparison.Ordinal);
        Assert.Contains("simulated", Refuse(("low", low), ("high", Expect(low))), StringComparison.Ordinal);
        Assert.Contains("in common", Refuse(("low", low), ("high", Named("z", "a", "b"))), StringComparison.Ordinal);
        Assert.Contains("element 0", Refuse(("low", Named("z", "a", "b")), ("high", Named("z", "b", "a"))),
            StringComparison.Ordinal);
        Assert.Equal(20, ranking.MixPredictions([KeyValuePair.Create("low", Named("z", "a", "b")),
            KeyValuePair.Create("high", Named("z", "a", "b"))], 1, token).Draws);

        // Both have six elements. The first value of the second row is element 3 in one and element 2 in the other.
        Assert.Contains("each row", Refuse(("low", Counts(2, 3)), ("high", Counts(3, 2))), StringComparison.Ordinal);
        Assert.Contains("each row", Refuse(("low", Counts(2, 3)), ("high", Single(6))), StringComparison.Ordinal);
        Assert.Equal(20, ranking.MixPredictions([KeyValuePair.Create("low", Counts(2, 3)),
            KeyValuePair.Create("high", Counts(2, 3))], 1, token).Draws);

        var weighted = model.Simulate(prior.Reweight(draw => draw["mu"], cancellationToken: token), 2, token);
        Assert.Contains("Resample", Refuse(("low", weighted), ("high", weighted)), StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(() => ranking.MixPredictions(
            [KeyValuePair.Create("low", low), KeyValuePair.Create("high", low)], 1, new CancellationToken(true)));

        string Refuse(params (string Name, Predictions Value)[] items) => Assert.Throws<ArgumentException>("predictions",
            () => ranking.MixPredictions(items.Select(item => KeyValuePair.Create(item.Name, item.Value)), 1, token)).Message;

        Predictions Expect(Predictions simulated)
        {
            var other = new Model();
            var center = other.Parameter("mu", new Normal(0, 1));
            other.Outcome("y", new Normal(center, 1), simulated["y"].Length);
            return other.PredictExpectedResponse(other.SamplePrior(20, 1, token), token);
        }

        Predictions Counts(int rows, int categories)
        {
            var other = new Model();
            var shapes = Enumerable.Range(0, categories)
                .Select(k => (DistributionInput)other.Parameter($"shape {k}", new HalfNormal(1))).ToArray();
            other.Outcome("counts", new DirichletMultinomial(shapes), Enumerable.Repeat(10, rows).ToArray());
            return other.Simulate(other.SamplePrior(20, 1, token), 2, token);
        }

        Predictions Single(int rows)
        {
            var other = new Model();
            other.Outcome("counts", new Poisson(other.Parameter("rate", new HalfNormal(1))), rows);
            return other.Simulate(other.SamplePrior(20, 1, token), 2, token);
        }

        Predictions Named(string name, params string[] elements)
        {
            var other = new Model();
            var place = new Dimension("place", elements);
            other.Deterministic(name, other.Parameter("mu", new Normal(0, 1), place) * 2, place);
            return other.PredictExpectedResponse(other.SamplePrior(20, 1, token), token);
        }
    }

    private static ModelRanking Ranking() => ModelRanking.Create(new Dictionary<string, PredictiveScore>
    {
        ["low"] = Score([0, 0, -3, -1]),
        ["high"] = Score([-3, -2, 0, 0]),
    });

    // The two elements of a draw differ by exactly the noise, so a mixed draw shows whether it is whole.
    private static Predictions Predict(double center, int chains, int draws, string? extra = null)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(center, 1));
        model.Outcome("y", new Normal(mu, 1), 2);
        if (extra is not null)
        {
            model.Outcome(extra, new Normal(mu, 1), 1);
        }

        if (chains == 1)
        {
            return model.Simulate(model.SamplePrior(draws, 4, token), 5, token);
        }

        var fit = model.Sample(new NutsOptions(6) { Chains = chains, Warmup = 100, Draws = draws }, cancellationToken: token);
        return model.Simulate(fit, 5, token);
    }

    private static IEnumerable<(double, double)> Rows(DrawSet draws) => draws["y"].Draws(0).Zip(draws["y"].Draws(1));

    private static double[] Noise(Philox rng, int length, double spread = 1)
        => [.. Enumerable.Range(0, length).Select(_ => spread * NormalDistribution.Standard.Sample(rng))];

    private static ScoringTarget Target(int rows)
        => new("y", LikelihoodKind.Density, [.. Enumerable.Range(0, rows).Select(i => (double)i)], null, null);

    private static PointwiseScore[] Units(double[] elpd) => [.. elpd.Select((value, i) => new PointwiseScore(i, value, 0, 0, false))];

    private static PredictiveScore Score(double[] elpd, ScoringTarget? target = null)
        => new(target ?? Target(elpd.Length), PredictiveCriterion.PsisLoo, Units(elpd), null);
}
