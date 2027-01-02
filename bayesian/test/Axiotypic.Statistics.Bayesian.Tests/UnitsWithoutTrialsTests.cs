// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A unit whose rows have no trials at all predicts nothing, so no standard error counts it.</summary>
public sealed class UnitsWithoutTrialsTests
{
    // The rows without trials are first, last and between the others. Groups 7 and 3 have trials in one row, and 9 in none.
    private static readonly int[] s_hits = [0, 3, 0, 9, 2, 0];
    private static readonly int[] s_trials = [0, 5, 0, 9, 4, 0];
    private static readonly int[] s_groups = [7, 7, 9, 3, 7, 9];
    private static readonly int[] s_kept = [1, 3, 4];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("rows", 18)]
    [InlineData("groups", 6)]
    public void StandardErrorsAgreeWithExactScores(string name, int units)
    {
        // rows_without_trials.py gives the scores as ratios of beta functions, and never sees a row without trials.
        var file = ReferenceFile.Load("rows_without_trials.json");
        var exact = file.GetProperty("cases").EnumerateArray().Single(item => item.GetProperty("name").GetString() == name);
        int[] hits = [.. Whole("successes").SelectMany(count => new[] { 0, count })];
        int[] trials = [.. Whole("trials").SelectMany(count => new[] { 0, count })];
        int[] groups = [.. Whole("emptyRowGroups").Zip(Whole("groups"), (empty, full) => new[] { empty, full }).SelectMany(pair => pair)];
        var (reference, candidate) = (Score("reference"), Score("candidate"));
        AssertError(exact.GetProperty("reference"), reference.Elpd, reference.StandardError);
        AssertError(exact.GetProperty("candidate"), candidate.Elpd, candidate.StandardError);
        var comparison = ModelComparison.Compare(reference, candidate);
        AssertError(exact.GetProperty("difference"), comparison.ElpdDifference, comparison.StandardError);

        PredictiveScore Score(string prior)
        {
            var shapes = file.GetProperty("priors").GetProperty(prior);
            var model = new Model();
            var rate = model.Parameter("rate", new Beta(shapes[0].GetDouble(), shapes[1].GetDouble()));
            model.Observe("hits", new Binomial(rate), Response.Binomial(hits, trials));
            var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: Token);
            var rows = model.LogLikelihood(fit, "hits", Token);
            var estimate = (name == "rows" ? rows : rows.ByGroup(groups)).Loo(Token);

            // The exact score of each unit with trials replaces its estimate. The others keep the score of this library.
            var scores = Numbers(exact.GetProperty(prior).GetProperty("scores"));
            int[] keys = name == "rows" ? [.. Enumerable.Range(0, scores.Length).Select(i => (2 * i) + 1)] : [1, 2, 3];
            var score = estimate.WithExactRefits(keys.Zip(scores).ToDictionary());
            Assert.Equal((units, scores.Length), (score.Pointwise.Count, score.UnitCount));
            Assert.Equal(units - scores.Length, exact.GetProperty("emptyUnits").GetInt32());
            return score;
        }

        int[] Whole(string field) => [.. file.GetProperty(field).EnumerateArray().Select(item => item.GetInt32())];

        static double[] Numbers(JsonElement array) => [.. array.EnumerateArray().Select(item => item.GetDouble())];

        static void AssertError(JsonElement expected, double total, double error)
        {
            Assert.Equal(expected.GetProperty("total").GetDouble(), total, 1e-12);
            Assert.Equal(expected.GetProperty("standardError").GetDouble(), error, 1e-12);
            Assert.NotEqual(expected.GetProperty("standardErrorWithEmptyUnits").GetDouble(), error, 0.01);
        }
    }

    [Theory]
    [InlineData(false, PredictiveCriterion.PsisLoo)]
    [InlineData(false, PredictiveCriterion.Waic)]
    [InlineData(true, PredictiveCriterion.PsisLoo)]
    [InlineData(true, PredictiveCriterion.Waic)]
    public void TheyChangeNoErrorAndNoWeight(bool grouped, PredictiveCriterion criterion)
    {
        // Both pairs of scores use the same draws and the same terms, so every result has to have the same bits.
        var (first, second) = (Likelihood(-1, grouped), Likelihood(0.5, grouped));
        var (all, other) = (Score(first), Score(second));
        var (some, otherSome) = (Score(WithoutEmptyRows(first, grouped)), Score(WithoutEmptyRows(second, grouped)));
        Assert.Equal(grouped ? (3, 2) : (6, 3), (all.Pointwise.Count, all.UnitCount));
        Assert.Equal(some.Pointwise.Count, some.UnitCount);
        Assert.Equal((some.Elpd, some.StandardError, some.EffectiveParameters, some.UnitCount),
            (all.Elpd, all.StandardError, all.EffectiveParameters, all.UnitCount));
        var (expected, actual) = (ModelComparison.Compare(some, otherSome), ModelComparison.Compare(all, other));
        Assert.Equal((expected.ElpdDifference, expected.StandardError), (actual.ElpdDifference, actual.StandardError));
        Assert.Equal(all.Pointwise.Count, actual.PointwiseDifferences.Count);
        Assert.Equal(Rank(some, otherSome).Models.Select(model => (model.Name, model.Weight)),
            Rank(all, other).Models.Select(model => (model.Name, model.Weight)));

        // The two scores still need the same rows, also if the rows that differ have no trials.
        Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(all, otherSome));
        Assert.Throws<ArgumentException>("scores", () => Rank(all, otherSome));

        PredictiveScore Score(PointwiseLogLikelihood terms) =>
            criterion == PredictiveCriterion.Waic ? terms.Waic(Token) : terms.Loo(Token);
    }

    [Fact]
    public void TheTablesSayHowManyUnitsAreLeftOut()
    {
        var (reference, candidate) = (Likelihood(-1, false).Loo(Token), Likelihood(0.5, false).Loo(Token));
        const string note = "This leaves out 3 units that have no trials.";
        Assert.Contains(note, reference.ToString(), StringComparison.Ordinal);
        Assert.Contains(note, ModelComparison.Compare(reference, candidate).ToString(), StringComparison.Ordinal);
        var ranking = Rank(reference, candidate).ToString(CultureInfo.InvariantCulture);
        Assert.Contains("on 3 units, best first.", ranking, StringComparison.Ordinal);
        Assert.Contains(note, ranking, StringComparison.Ordinal);
        Assert.Contains("This leaves out 1 unit that has no trials.", Likelihood(-1, true).Loo(Token).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("leaves out", WithoutEmptyRows(Likelihood(-1, false), false).Loo(Token).ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "No unit has trials, so there is no", "No unit has trials, so the scores say nothing")]
    [InlineData(4, "A single unit gives no", "A single unit gives no standard error, so")]
    public void FewerThanTwoUnitsWithTrialsGiveNoStandardError(int trials, string note, string doubt)
    {
        var score = Sample(new Normal(-1, 1), [0, trials / 2, 0], [0, trials, 0]).Loo(Token);
        var comparison = ModelComparison.Compare(score, score);
        Assert.Equal((trials == 0 ? 0 : 1, double.NaN, double.NaN), (score.UnitCount, score.StandardError, comparison.StandardError));
        Assert.Contains($"{note} standard error.", score.ToString(), StringComparison.Ordinal);
        Assert.Contains($"{note} paired standard error.", comparison.ToString(), StringComparison.Ordinal);
        var ranking = Rank(score, score);
        Assert.Equal(1, ranking.Models.Sum(model => model.Weight), 1e-12);
        Assert.Contains(doubt, ranking.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AnAverageOverTheEffectsOfAGroupGivesThemAnExactZero(int effects)
    {
        // The integral of the prior of an effect is 1 apart from rounding, which PSIS would take for a varying likelihood.
        int[] person = [0, 0, 1, 2, 2];
        double[] time = [-1, 1, 0, -1, 1];
        var model = new Model();
        var center = model.Parameter("mu", new Normal(0, 1)) + model.Parameter("level", new Normal(0, 0.6), new Dimension("person", 3))[person];
        if (effects == 2)
        {
            center += time * model.Parameter("slope", new Normal(0, 0.4), new Dimension("person", 3))[person];
        }

        model.Observe("hits", new Binomial(Functions.Logistic(center)), Response.Binomial([0, 0, 1, 2, 0], [0, 0, 2, 3, 0]));
        var fit = model.Sample(new NutsOptions(42) { Chains = 2, Warmup = 100, Draws = 10 }, cancellationToken: Token);
        string[] names = ["level", "slope"];
        var terms = model.LogLikelihood(fit, "hits", names[..effects], cancellationToken: Token);
        for (var draw = 0; draw < 20; draw++)
        {
            Assert.Equal(0, terms.AsTensorSpan()[draw / 10, draw % 10, 0]);
        }

        // So few draws give a warning for every likelihood that varies.
        var score = terms.Loo(Token);
        Assert.Equal((2, 2, false), (score.UnitCount, score.WarningCount, score.Pointwise[0].HasWarning));
        Assert.Contains("Unreliable estimates for 2 of 2 units.", score.ToString(), StringComparison.Ordinal);
        Assert.Contains("2 of 2 units have", Rank(score, score).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PredictiveCriterion.PsisLoo)]
    [InlineData(PredictiveCriterion.Waic)]
    public void TheyHaveNoWarningIfTheirSuppliedTermsVary(PredictiveCriterion criterion)
    {
        // Both rows have terms that give a warning. Only the second row has trials.
        var score = Supply(0, 3);
        Assert.Equal((1, 1), (score.UnitCount, score.WarningCount));
        Assert.Equal([false, true], score.Pointwise.Select(unit => unit.HasWarning));
        Assert.Contains("Unreliable estimates for 1 of 1 units.", score.ToString(), StringComparison.Ordinal);
        var empty = Supply(0, 0);
        Assert.Equal((0, 0), (empty.UnitCount, empty.WarningCount));
        Assert.False(ModelComparison.Compare(empty, empty).HasWarnings);
        Assert.DoesNotContain("Unreliable", empty.ToString(), StringComparison.Ordinal);

        PredictiveScore Supply(params int[] trials)
        {
            var source = Likelihood(-1, false).Source;
            var values = Enumerable.Range(0, 400).Select(i => i / 2 % 10 == 0 ? -20.0 : -1).ToArray();
            var terms = PointwiseLogLikelihood.FromValues(source, "hits", LikelihoodKind.Probability,
                new ReadOnlyTensorSpan<double>(values, [2, 100, 2]), [0, 0], trials);
            return criterion == PredictiveCriterion.Waic ? terms.Waic(Token) : terms.Loo(Token);
        }
    }

    [Fact]
    public void ModelsHaveEqualWeightsIfNoUnitHasTrials()
    {
        var score = Sample(new Normal(-1, 1), [0, 0], [0, 0]).Loo(Token);
        // A supplied term can differ from 0, but it still says nothing about the model.
        var supplied = score.WithExactRefits(new Dictionary<int, double> { [1] = -50 });
        Assert.All(Rank(score, supplied).Models, model => Assert.Equal(0.5, model.Weight));
    }

    [Fact]
    public void RowsOfCategoryCountsCountInTheSameWay()
    {
        var model = new Model();
        var shape = model.Parameter("shape", new Gamma(2, 1));
        model.Observe("counts", new DirichletMultinomial(shape, 2, 3), Response.Multinomial([[1, 2, 3], [0, 0, 0], [4, 0, 1]]));
        var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "counts", Token).Loo(Token);
        Assert.Equal((3, 2), (score.Pointwise.Count, score.UnitCount));
        Assert.Equal(Math.Abs(score.Pointwise[0].Elpd - score.Pointwise[2].Elpd), score.StandardError, 1e-12);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReloadedScoreLeavesThemOutToo(bool grouped)
    {
        var terms = Likelihood(-1, grouped);
        var bytes = Save(terms.Source.WithLogLikelihoods(terms));
        var loaded = Load<Posterior>(bytes).LogLikelihood("hits");
        AssertSame(terms, loaded);
        if (!grouped)
        {
            AssertSame(terms.ByGroup(s_groups), loaded.ByGroup(s_groups));
        }

        // A second save keeps the marks, and a file without such units has none.
        AssertSame(terms, Load<Posterior>(Save(loaded.Source)).LogLikelihood("hits"));
        var (manifest, arrays) = Parts(bytes);
        var item = manifest["content"]!["logLikelihoods"]![0]!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "array": "logLikelihoods.withoutTrials.0" }"""), item["withoutTrials"]));
        Assert.Equal(grouped ? [0, 1, 0] : [1, 0, 1, 0, 0, 1], arrays["logLikelihoods.withoutTrials.0"].Bytes);
        var full = Sample(new Normal(-1, 1), [1, 2], [3, 4]);
        Assert.Null(Parts(Save(full.Source.WithLogLikelihoods(full))).Manifest["content"]!["logLikelihoods"]![0]!["withoutTrials"]);

        AssertWord("InvalidValue", Change(bytes, (_, changed) => changed["logLikelihoods.withoutTrials.0"].Bytes[0] = 2));
        AssertWord("InvalidValue", Change(bytes, (_, changed) => changed["logLikelihoods.withoutTrials.0"].Bytes.AsSpan().Clear()));
        AssertWord("InvalidValue", Change(bytes, (content, _) => content["content"]!["logLikelihoods"]![0]!["kind"] = "density"));

        static void AssertSame(PointwiseLogLikelihood expected, PointwiseLogLikelihood actual)
        {
            foreach (var (one, two) in new[] { (expected.Loo(Token), actual.Loo(Token)), (expected.Waic(Token), actual.Waic(Token)) })
            {
                Assert.Equal((one.Elpd, one.StandardError, one.UnitCount, one.Pointwise.Count),
                    (two.Elpd, two.StandardError, two.UnitCount, two.Pointwise.Count));
                Assert.NotEqual(two.Pointwise.Count, two.UnitCount);
                Assert.Equal(one.ToString(), two.ToString());
            }
        }
    }

    private static PointwiseLogLikelihood Likelihood(double center, bool grouped)
    {
        var rows = Sample(new Normal(center, 0.5), s_hits, s_trials);
        return grouped ? rows.ByGroup(s_groups) : rows;
    }

    private static PointwiseLogLikelihood Sample(Normal prior, int[] hits, int[] trials)
    {
        var model = new Model();
        model.Observe("hits", new Binomial(Functions.Logistic(model.Parameter("x", prior))), Response.Binomial(hits, trials));
        var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: Token);
        return model.LogLikelihood(fit, "hits", Token);
    }

    /// <summary>Gives the terms of the same draws to data that never had a row without trials.</summary>
    private static PointwiseLogLikelihood WithoutEmptyRows(PointwiseLogLikelihood terms, bool grouped)
    {
        int[] units = grouped ? [0, 2] : s_kept;
        var all = terms.AsTensorSpan();
        var values = new double[2 * 100 * units.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var draw = i / units.Length;
            values[i] = all[draw / 100, draw % 100, units[i % units.Length]];
        }

        return PointwiseLogLikelihood.FromValues(terms.Source, "hits", LikelihoodKind.Probability,
            new ReadOnlyTensorSpan<double>(values, [2, 100, units.Length]), [.. s_kept.Select(row => (double)s_hits[row])],
            [.. s_kept.Select(row => s_trials[row])], grouped ? [.. s_kept.Select(row => s_groups[row])] : []);
    }

    private static ModelRanking Rank(PredictiveScore first, PredictiveScore second) =>
        ModelRanking.Create([new("first", first), new("second", second)]);
}
