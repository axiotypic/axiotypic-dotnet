// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares two models of one bound study, and refuses scores that are not of the same rows.</summary>
public sealed class StudyScoreTests
{
    private const string Wide = "wide";
    private const string Successes = "successes";

    // Few draws make the tests quick. These limits let them pass, because the tests ask which rows are compared.
    private static readonly SamplingCheckOptions s_loose = new(3, 0, 0, 50, 50);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void PlansWithDifferentInputsAreComparedOnTheRowsOfOneStudy()
    {
        var bound = Bind(PlanWith(hasInteraction: false));
        var other = Bind(PlanWith(hasInteraction: true));
        Assert.Equal((4, 6), (bound.Specification.Design.ColumnCount, other.Specification.Design.ColumnCount));
        var (first, second) = (Run(bound), Run(other));
        AssertTerms(bound, first);
        AssertTerms(other, second);

        var (reference, candidate) = (first.LogLikelihood(Token).Loo(Token), second.LogLikelihood(Token).Loo(Token));
        var comparison = ModelComparison.Compare(reference, candidate);
        Assert.Equal(candidate.Elpd - reference.Elpd, comparison.ElpdDifference, 1e-12);
        Assert.Equal(Original.Select(cell => cell.Id), comparison.Target!.RowKeys);
        Assert.Equal((Successes, "'successes' out of 'trials'"), (comparison.Target.Name, comparison.Target.Scale));
        var ages = comparison.ByUnit(Original.ToDictionary(cell => cell.Id, cell => cell.Age));
        Assert.Equal(Original.Select(cell => cell.Age), ages.Select(row => row.Predictor));
        Assert.Equal(2, ModelRanking.Create([new("additive", reference), new("full", candidate)]).Models.Count);

        // Whole groups can be left out instead, whatever the labels are.
        var groups = ModelComparison.Compare(first.LogLikelihood(Token).ByGroup([1, 1, 1, 2, 2, 2, 3, 3, 3]).Loo(Token),
            second.LogLikelihood(Token).ByGroup([9, 9, 9, 4, 4, 4, 6, 6, 6]).Loo(Token));
        Assert.Equal(["o4", "o5", "o6"], groups.ByUnit()[1].RowKeys);
    }

    [Theory]
    [InlineData(null, 9)]
    [InlineData("group", 3)]
    public void ARecordHasTheScoreThatItsPlanAsksFor(string? column, int units)
    {
        var unit = column is null ? HeldOutUnit.Row : HeldOutUnit.Group(column);
        var bound = Bind(PlanWith(hasInteraction: true, heldOut: unit));
        var result = Run(bound);
        var rows = result.LogLikelihood(Token);
        var expected = (column is null ? rows : rows.ByGroup([0, 0, 0, 1, 1, 1, 2, 2, 2])).Loo(Token);
        Assert.Equal(expected.Pointwise, result.Score!.Pointwise);
        Assert.Equal(0, ModelComparison.Compare(expected, result.Score).ElpdDifference);

        // The score changes no draw and no estimate. A plan that asks for none has none.
        var unscored = Run(Bind(PlanWith(hasInteraction: true)));
        Assert.Null(unscored.Score);
        Assert.DoesNotContain(unscored.Outcome.Details.Names, name => name.StartsWith("elpd", StringComparison.Ordinal) || name.StartsWith("heldOut", StringComparison.Ordinal));
        Assert.Equal(unscored.Outcome.Effects[0].Estimate, result.Outcome.Effects[0].Estimate);
        Assert.Equal(unscored.Outcome.Details.Names.Count + 4, result.Outcome.Details.Names.Count);

        var record = Save(bound, result);
        var details = record.Outcomes[0].Details;
        Assert.Equal((expected.Elpd, expected.StandardError, units, expected.WarningCount),
            (Number("elpd"), Number("elpdStandardError"), Number("heldOutUnits"), Number("heldOutWarnings")));
        var settings = record.Plan.Methods[0].Settings;
        Assert.True(settings.TryGetText("heldOut", out var kind) && kind == (column is null ? "row" : "group"));
        Assert.Equal(column, settings.TryGetText("heldOutColumn", out var name) ? name : null);

        // A replay reads the unit from the file.
        var again = Run(record.Plan.Bind(Rows(Original, "original", "v1"), RunRequest.Replay(record)));
        Assert.Equal(expected.Pointwise, again.Score!.Pointwise);

        double Number(string name) => details.TryGetNumber(name, out var value) ? value : throw new InvalidOperationException(name);
    }

    [Theory]
    [InlineData(null, 9)]
    [InlineData("group", 3)]
    public void ARecordDoesNotCountUnitsWithoutTrials(string? column, int units)
    {
        // The new row of group A is a unit of its own, or part of a group that has trials in other rows.
        Cell[] cells = [.. Original, new("empty", "A", 9, 0, 0)];
        var bound = Bind(PlanWith(hasInteraction: true, heldOut: column is null ? HeldOutUnit.Row : HeldOutUnit.Group(column)), cells);
        var result = Run(bound);
        var score = result.Score!;
        Assert.Equal((column is null ? 10 : 3, units), (score.Pointwise.Count, score.UnitCount));
        var values = score.Pointwise.Take(units).Select(unit => unit.Elpd).ToArray();
        var mean = values.Average();
        var expected = Math.Sqrt(units * values.Sum(value => (value - mean) * (value - mean)) / (units - 1));
        var details = Save(bound, result).Outcomes[0].Details;
        Assert.True(details.TryGetNumber("elpdStandardError", out var error) && details.TryGetNumber("heldOutUnits", out var count) && count == units);
        Assert.Equal(expected, error, 1e-12);
    }

    [Fact]
    public void PlannedScoresOfDifferentUnitsAreNotCompared()
    {
        var rows = Run(Bind(PlanWith(hasInteraction: false, heldOut: HeldOutUnit.Row))).Score!;
        var groups = Run(Bind(PlanWith(hasInteraction: true, heldOut: HeldOutUnit.Group("group")))).Score!;
        AssertRefused("The held-out rows differ.", rows, groups);
        Assert.Equal(["o4", "o5", "o6"], ModelComparison.Compare(groups, groups).ByUnit()[1].RowKeys);
    }

    [Fact]
    public void AModelOfTheCallerCannotRefitAPlannedScoreItself()
    {
        var bound = Bind(PlanWith(hasInteraction: true, heldOut: HeldOutUnit.Group("group")));
        var score = Run(bound).Score!;
        var model = new Model();
        model.Observe(Successes, bound.Specification, model.Coefficients("beta", bound.Specification.Design.Schema, new Normal(0, 1)));
        Assert.Throws<ArgumentException>("target",
            () => model.RefitFlagged(score, new NutsOptions(7150), HeldOutInputHandling.KeepAsFitted, cancellationToken: Token));
    }

    [Fact]
    public void APlannedScoreThatDoesNotExistIsSavedAsText()
    {
        // One draw has estimates and no weights. One group has a score and no standard error.
        var bound = Bind(PlanWith(hasInteraction: true, draws: 1, chains: 1, heldOut: HeldOutUnit.Row));
        var result = Run(bound);
        Assert.Null(result.Score);
        AssertText(Save(bound, result), "elpd", "elpdStandardError");
        Assert.DoesNotContain("heldOutUnits", result.Outcome.Details.Names);

        var plan = PlanWith(hasInteraction: false, heldOut: HeldOutUnit.Group("group"));
        bound = Bind(AnalysisPlan.Create("p", plan.Formula).WithSample(plan.Sample!).WithUnit("age", "year")
            .WithEstimand(Estimand.LogOddsRatio(Effect, At(12, "A"), At(8, "A"))).WithMethod(plan.Methods[0]), Original[..3]);
        result = Run(bound);
        Assert.Single(result.Score!.Pointwise);
        AssertText(Save(bound, result), "elpdStandardError");
        Assert.True(result.Outcome.Details.TryGetNumber("elpd", out var elpd) && elpd == result.Score.Elpd);

        static void AssertText(RunRecord record, params string[] names) =>
            Assert.All(names, name => Assert.True(record.Outcomes[0].Details.TryGetText(name, out var text) && text == "undefined", name));
    }

    [Fact]
    public void APlannedScoreNeedsRoomForEachRow()
    {
        // The six coefficients of every draw fit in an array, and the nine rows do not.
        var draws = Array.MaxLength / (4 * 7);
        var result = Run(Bind(PlanWith(hasInteraction: true, draws: draws, heldOut: HeldOutUnit.Row)));
        Assert.Equal((MethodStatus.Failed, "The plan asks for more draws than an array can hold."), (result.Outcome.Status, result.Outcome.Reason));
        Assert.Null(result.Score);
        var bound = Bind(PlanWith(hasInteraction: true, draws: draws));
        Assert.Null(BayesianLogit.CheckDrawCount(bound, bound.Plan.Methods[0], new NutsOptions(1) { Draws = draws }));
    }

    [Fact]
    public void AUnitMustNameACategoryOfTheFormula()
    {
        Assert.Equal(("one row", "all rows with the same 'group'"), (HeldOutUnit.Row.ToString(), HeldOutUnit.Group("group").ToString()));
        Assert.Throws<ArgumentException>("column", () => HeldOutUnit.Group(" "));
        Assert.Throws<ArgumentNullException>("heldOut",
            () => BayesianLogit.PlanWithScore(Nuts, CoefficientPrior.IndependentNormal(0, 1), new(), 0.95, null!, Effect));

        // A number, the row key and a column that is not there are no categories of the formula.
        foreach (var column in new[] { "age", "cell", "absent" })
        {
            AssertUnknown("needs a categorical input of the formula for 'heldOutColumn'", PlanWith(true, heldOut: HeldOutUnit.Group(column)));
        }

        var plan = PlanWith(hasInteraction: true, heldOut: HeldOutUnit.Group("group"));
        var known = plan.Methods[0].Settings;
        AssertUnknown("'heldOut'", With(known.With("heldOut", "row")));
        AssertUnknown("'heldOut'", With(known.With("heldOut", 1)));
        AssertUnknown("'heldOutColumn'", With(known.With("heldOutColumn", 1)));
        var unscored = PlanWith(hasInteraction: true).Methods[0].Settings;
        AssertUnknown("'heldOut'", With(unscored.With("heldOutColumn", "group")));
        AssertUnknown("'heldOut'", With(unscored.With("heldOut", "group")));
        AssertUnknown("'heldOut'", With(unscored.With("heldOut", "trial")));

        AnalysisPlan With(MethodValues settings) => AnalysisPlan.Create("p", plan.Formula).WithSample(plan.Sample!).WithUnit("age", "year")
            .WithEstimand(plan.Estimands[0]).WithMethod(plan.Methods[0].WithSettings(settings));

        static void AssertUnknown(string words, AnalysisPlan plan) =>
            Assert.Contains(words, Assert.Throws<NotSupportedException>(() => Run(Bind(plan))).Message, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void PlannedScoresAgreeWithExactOnesOrHaveAWarning(bool hasInteraction)
    {
        // held_out_logit.py adds up both sides of each ratio on a grid, without random numbers.
        var reference = ReferenceFile.Load("held_out_logit.json").GetProperty("models").EnumerateArray()
            .Single(model => model.GetProperty("hasProduct").GetBoolean() == hasInteraction);
        var rows = Score(HeldOutUnit.Row);
        foreach (var (unit, exact) in rows.Pointwise.Zip(Exact("rows")))
        {
            Assert.True(unit.HasWarning || Math.Abs(unit.Elpd - exact) < 0.3, $"{unit} and {exact}");
        }

        // The draws of the fit to all rows say too little about a group that the fit did not see, and the score says so.
        var groups = Score(HeldOutUnit.Group("group"));
        Assert.NotEqual(0, groups.WarningCount);

        // A fit without such a group gives its exact score, which can still be compared.
        // Analysis-plans.md shows this code.
        var spec = Bind(PlanWith(hasInteraction)).Specification;
        var report = groups.RefitFlagged(new NutsOptions(7150), split =>
        {
            var model = new Model();
            var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
            return split.Prepare(model, Chance(split.TrainingRows), Chance(split.HeldOutRows));

            Binomial Chance(IReadOnlyList<int> rows) => new(Functions.Logistic(Functions.Dot(spec.SelectRows([.. rows]).Design, beta)));
        }, cancellationToken: Token);
        Assert.True(report.IsComplete, report.ToString());
        Assert.Equal(groups.WarningCount, report.Score.ExactRefitCount);
        // A group without a warning keeps its estimate, which has to be as good as that of a row.
        Assert.All(report.Score.Pointwise.Zip(Exact("groups")), pair => Assert.Equal(pair.Second, pair.First.Elpd, pair.First.IsExactRefit ? 0.15 : 0.3));
        Assert.True(ModelComparison.Compare(groups, report.Score).HasExactRefits);

        double[] Exact(string name) => [.. reference.GetProperty(name).EnumerateArray().Select(value => value.GetDouble())];

        PredictiveScore Score(HeldOutUnit unit)
        {
            var result = Run(Bind(PlanWith(hasInteraction, checks: new(), draws: 2000, warmup: 1000, heldOut: unit)));
            Assert.True(result.Check!.Passed, result.Check.ToString());
            return result.Score!;
        }
    }

    [Fact]
    public void OneStudyCanCompareTwoMethodsOfItsPlan()
    {
        var bound = Bind(PlanWith(hasInteraction: true));
        var comparison = ModelComparison.Compare(Loo(Run(bound)), Loo(Run(bound, Wide)));
        Assert.Equal(9, comparison.ByUnit().Count);
        Assert.NotEqual(0, comparison.ElpdDifference);
    }

    [Fact]
    public void TheKeysDoNotChangeTheDrawsAndAModelWithoutAStudyIsRefused()
    {
        var bound = Bind(PlanWith(hasInteraction: true));
        var result = Run(bound);
        var model = new Model();
        var coefficients = model.CoefficientsByColumn("coefficients", bound.Specification.Design.Schema, [], new Normal(0, 1));
        model.Observe(Successes, bound.Specification, coefficients);
        var unkeyed = model.Compile();
        var draws = unkeyed.Sample(new NutsOptions(4101) { Warmup = 50, Draws = 50 }, cancellationToken: Token);
        for (var element = 0; element < 6; element++)
        {
            Assert.Equal(draws["coefficients"].Draws(element), result.Posterior!["coefficients"].Draws(element));
        }

        var byHand = unkeyed.LogLikelihood(draws, Successes, Token).Loo(Token);
        Assert.Equal(byHand.Elpd, Loo(result).Elpd);
        AssertRefused("One score comes from a bound study and the other does not", Loo(result), byHand);

        // The same keys and the same words still leave the study to the caller.
        var target = ModelComparison.Compare(Loo(result), Loo(result)).Target!;
        model.IdentifyObservations(new ObservationTarget(target.Name, [.. target.RowKeys], target.Scale, target.Conditioning));
        var keyed = model.LogLikelihood(model.Sample(new NutsOptions(4101) { Warmup = 50, Draws = 50 }, cancellationToken: Token), Successes, Token);
        AssertRefused("One score comes from a bound study and the other does not", Loo(result), keyed.Loo(Token));
    }

    [Fact]
    public void TheSensitivityOfAMethodIsThatOfItsPriorAndItsRows()
    {
        // The method Wide has a prior with a standard deviation of 3. Build the same model by hand.
        var bound = Bind(PlanWith(hasInteraction: true));
        var result = Run(bound, Wide);
        var model = new Model();
        var coefficients = model.CoefficientsByColumn("coefficients", bound.Specification.Design.Schema, [], new Normal(0, 3));
        model.Observe(Successes, bound.Specification, coefficients);
        var expected = model.Sensitivity(model.Sample(new NutsOptions(4101) { Warmup = 50, Draws = 50 }, cancellationToken: Token), cancellationToken: Token);

        var actual = result.Sensitivity(Token);
        Assert.Equal(expected.PriorNames, actual.PriorNames);
        Assert.Equal(6, expected.Quantities.Count);
        Assert.Equal(expected.Quantities.Select(item => (item.Prior, item.Likelihood)), actual.Quantities.Take(6).Select(item => (item.Prior, item.Likelihood)));

        // The estimands come after the coefficients. The four changes are separate.
        Assert.Equal("estimands[B-A-at-12]", actual.Quantities[6].Name);
        Assert.Equal(7, actual.Quantities.Count);
        Assert.True(actual.Quantities[6].Prior > 0 && actual.Quantities[6].Likelihood > 0);
        foreach (var (first, second) in new[]
        {
            (expected.WeakerPrior, actual.WeakerPrior), (expected.StrongerPrior, actual.StrongerPrior),
            (expected.WeakerLikelihood, actual.WeakerLikelihood), (expected.StrongerLikelihood, actual.StrongerLikelihood),
        })
        {
            Assert.Equal(first.UpdateDiagnostics.WeightCheck.ParetoK, second.UpdateDiagnostics.WeightCheck.ParetoK);
        }
    }

    [Fact]
    public void ScoresOfAnotherStudyOrOfOtherRowsAreRefused()
    {
        var plan = PlanWith(hasInteraction: false);
        var likelihood = Run(Bind(plan)).LogLikelihood(Token);
        var reference = likelihood.Loo(Token);

        // Rows 1 and 3 both have 3 successes in 10 trials, so only their keys show a swap.
        Assert.Equal((Original[1].Successes, Original[1].Trials), (Original[3].Successes, Original[3].Trials));
        AssertRefused("The observation keys differ at row 1.", reference, Refit(plan, [Original[0], Original[3], Original[2], Original[1], .. Original[4..]]));
        AssertRefused("The observation keys differ at row 0.", reference, Refit(plan, [Original[0] with { Id = "x" }, .. Original[1..]]));
        AssertRefused("The trial counts differ.", reference, Refit(plan, [Original[0] with { Trials = 11 }, .. Original[1..]]));
        AssertRefused("The observed values or their order differ.", reference, Refit(plan, [Original[0] with { Successes = 3 }, .. Original[1..]]));
        AssertRefused("The observed values or their order differ.", reference, Refit(plan, Original[..8]));

        // Each of these has the same keys, successes and trials in the same order.
        AssertRefused("different studies, 'original' and 'copy'", reference, Loo(Run(Bind(plan, id: "copy"))));
        AssertRefused("different versions of 'original', 'v1' and 'v2'", reference, Loo(Run(Bind(plan, revision: "v2"))));
        AssertRefused("different columns, 'cell' and 'label'", reference, Loo(Run(Bind(PlanWith(false, key: "label")))));
        AssertRefused("The successes come from different columns, 'successes' and 'hits'.", reference, Loo(Run(Bind(PlanWith(false, successes: "hits")))));
        AssertRefused("The trials come from different columns, 'trials' and 'tries'.", reference, Loo(Run(Bind(PlanWith(false, trials: "tries")))));

        // The names of both pairs give the text 'a' out of 'b' out of 'c'.
        AssertRefused("The successes come from different columns", Loo(Run(Bind(PlanWith(false, successes: "a", trials: "b' out of 'c")))),
            Loo(Run(Bind(PlanWith(false, successes: "a' out of 'b", trials: "c")))));

        AssertRefused("The held-out rows differ.", likelihood.ByGroup([1, 1, 1, 2, 2, 2, 3, 3, 3]).Loo(Token), likelihood.ByGroup([1, 1, 2, 2, 1, 2, 3, 3, 3]).Loo(Token));
        Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, likelihood.Waic(Token)));
        Assert.Equal(0, ModelComparison.Compare(reference, Loo(Run(Bind(plan)))).ElpdDifference);

        static PredictiveScore Refit(AnalysisPlan plan, Cell[] cells) => Loo(Run(Bind(plan, cells)));
    }

    [Fact]
    public void AScoreWithReplacedValuesIsNoLongerThatOfItsStudy()
    {
        const string Reason = "A score has values from WithExactRefits, and nothing shows that they are for the rows of its study.";
        var plan = PlanWith(hasInteraction: false);
        var first = Loo(Run(Bind(plan)));
        var other = Loo(Run(Bind(plan, [Original[0] with { Successes = 3 }, .. Original[1..]])));
        AssertRefused("The observed values or their order differ.", first, other);

        // One value of the other study would change the comparison.
        var mixed = first.WithExactRefits(new Dictionary<int, double> { [0] = other.Pointwise[0].Elpd });
        Assert.NotEqual(first.Elpd, mixed.Elpd);
        AssertRefused(Reason, first, mixed);
        AssertRefused(Reason, mixed, mixed.WithExactRefits(new Dictionary<int, double> { [1] = -1 }));
        Assert.Equal(0, ModelComparison.Compare(first, first.WithExactRefits(new Dictionary<int, double>())).ElpdDifference);
    }

    [Fact]
    public void AScoreWithCheckedRefitsIsStillThatOfItsStudy()
    {
        var bound = Bind(PlanWith(hasInteraction: true));
        var wide = Loo(Run(bound, Wide));
        Assert.NotEqual(0, wide.WarningCount);
        var design = bound.Specification.Design;
        var report = wide.RefitFlagged(new NutsOptions(7150) { Warmup = 50, Draws = 50 }, split =>
        {
            var model = new Model();
            var coefficients = model.Parameter("coefficients", new Normal(0, 3), new Dimension("column", design.ColumnCount));
            return split.Prepare(model, Chance(split.TrainingRows), Chance(split.HeldOutRows));

            Binomial Chance(IReadOnlyList<int> rows)
            {
                var values = rows.SelectMany(row => Enumerable.Range(0, design.ColumnCount).Select(column => design[row, column])).ToArray();
                return new(Functions.Logistic(Functions.Dot(new ReadOnlyTensorSpan<double>(values, [rows.Count, design.ColumnCount]), coefficients)));
            }
        }, checks: s_loose, cancellationToken: Token);
        Assert.True(report.IsComplete, report.ToString());

        var reference = Loo(Run(bound));
        var comparison = ModelComparison.Compare(reference, report.Score);
        Assert.True(comparison.HasExactRefits);
        Assert.Equal(report.Score.Elpd - reference.Elpd, comparison.ElpdDifference, 1e-12);
        AssertRefused("different versions of 'original'", Loo(Run(Bind(PlanWith(true), revision: "v2"))), report.Score);
        AssertRefused("values from WithExactRefits", reference, report.Score.WithExactRefits(new Dictionary<int, double> { [0] = -1 }));
    }

    [Fact]
    public void DrawsThatDidNotPassTheirCheckHaveAScoreButNoComparison()
    {
        var passed = Loo(Run(Bind(PlanWith(hasInteraction: true))));
        foreach (var draws in new[] { 50, 3 })
        {
            // Three draws are too few for some measures. A measure that could not run is no pass.
            var result = Run(Bind(PlanWith(true, checks: draws == 50 ? new SamplingCheckOptions(minEssPerChain: 1000) : new SamplingCheckOptions(1e6, 0, 0, 50, 50), draws: draws)));
            Assert.Equal((MethodStatus.Succeeded, false), (result.Outcome.Status, result.Check!.Passed));
            Assert.Equal(draws == 3, result.Check.Findings.Count == 0 && result.Check.Unavailable.Count > 0);
            var score = Loo(result);
            Assert.True(double.IsFinite(score.Elpd));
            AssertRefused("The draws of 'nuts' did not pass the check in their plan", passed, score);
        }
    }

    [Fact]
    public void OneChainHasAScoreButNoComparison()
    {
        var result = Run(Bind(PlanWith(hasInteraction: true, chains: 1)));
        Assert.Equal(MethodStatus.Succeeded, result.Outcome.Status);
        Assert.Empty(result.Check!.Findings);
        Assert.True(result.Outcome.Details.TryGetText("samplingCheck", out var status));
        Assert.True(result.Outcome.Details.TryGetText("samplingProblems", out var problems));
        Assert.Equal("failed", status);
        Assert.Equal(Assert.Single(result.Check.Unavailable).ToString(), problems);
        Assert.StartsWith("rank R-hat incomplete. One chain", problems, StringComparison.Ordinal);
        var score = Loo(result);
        Assert.True(double.IsFinite(score.Elpd));
        AssertRefused("The draws of 'nuts' did not pass the check in their plan", Loo(Run(Bind(PlanWith(hasInteraction: true)))), score);
    }

    [Fact]
    public void ASavedScoreIsRefusedUntilItsStudyIsBoundAgain()
    {
        var bound = Bind(PlanWith(hasInteraction: false));
        var result = Run(bound);
        var likelihood = result.LogLikelihood(Token);
        var candidate = Loo(Run(Bind(PlanWith(hasInteraction: true))));
        var expected = ModelComparison.Compare(likelihood.Loo(Token), candidate);

        var saved = SavedPosteriorFiles.Reload(result.Posterior!.WithLogLikelihoods(likelihood)).LogLikelihood(Successes).Loo(Token);
        Assert.Equal(likelihood.Loo(Token).Elpd, saved.Elpd);
        foreach (var (one, two) in new[] { (saved, candidate), (candidate, saved) })
        {
            Assert.StartsWith("TrainingDataRequired.", Assert.Throws<InvalidOperationException>(() => ModelComparison.Compare(one, two)).Message, StringComparison.Ordinal);
        }

        var record = Save(bound, result);
        var again = Run(record.Plan.Bind(Rows(Original, "original", "v1"), RunRequest.Replay(record)));
        var actual = ModelComparison.Compare(Loo(again), candidate);
        Assert.Equal(expected.PointwiseDifferences, actual.PointwiseDifferences);
        Assert.Equal((expected.ElpdDifference, expected.StandardError), (actual.ElpdDifference, actual.StandardError));
    }

    [Fact]
    public void AMethodThatDidNotSucceedHasNothingToScore()
    {
        var bound = Bind(PlanWith(hasInteraction: true));
        AssertNothing("Canceled", BayesianLogit.Run(bound, Nuts, cancellationToken: new CancellationToken(canceled: true)));
        AssertNothing("Failed. The plan asks for more draws than an array can hold.", Run(Bind(PlanWith(true, draws: int.MaxValue))));

        var run = bound.StartRun();
        run.Record(Run(bound).Outcome);
        var sameSeed = RunRequest.Replicate(run.Finish(), bound.Request.Seed, "Other schools");
        AssertNothing("Blocked. StreamOverlap: ", Run(PlanWith(true).Bind(Rows(Replication, "other", "v1"), sameSeed)));

        static void AssertNothing(string status, BayesianLogitResult result)
        {
            var error = Assert.Throws<InvalidOperationException>(() => result.LogLikelihood(Token));
            Assert.StartsWith($"The method 'nuts' did not succeed, so there is nothing to score. Its status is {status}", error.Message, StringComparison.Ordinal);
            error = Assert.Throws<InvalidOperationException>(() => result.Sensitivity(Token));
            Assert.StartsWith($"The method 'nuts' did not succeed, so there is nothing to measure. Its status is {status}", error.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Checks each term against the binomial probability at the drawn coefficients.</summary>
    private static void AssertTerms(BoundAnalysis bound, BayesianLogitResult result)
    {
        var design = bound.Specification.Design;
        var coefficients = Enumerable.Range(0, design.ColumnCount).Select(result.Posterior!["coefficients"].Draws).ToArray();
        var terms = result.LogLikelihood(Token).AsTensorSpan();
        for (var draw = 0; draw < coefficients[0].Length; draw += 37)
        {
            for (var row = 0; row < Original.Length; row++)
            {
                var logOdds = coefficients.Select((values, column) => values[draw] * design[row, column]).Sum();
                var (successes, trials) = (Original[row].Successes, Original[row].Trials);
                var ways = Enumerable.Range(1, successes).Aggregate(1d, (total, i) => total * (trials - successes + i) / i);
                var chance = 1 / (1 + Math.Exp(-logOdds));
                var expected = Math.Log(ways) + (successes * Math.Log(chance)) + ((trials - successes) * Math.Log(1 - chance));
                Assert.Equal(expected, terms[draw / 50, draw % 50, row], 1e-10);
            }
        }
    }

    private static void AssertRefused(string reason, PredictiveScore reference, PredictiveScore candidate)
    {
        Assert.Contains(reason, Assert.Throws<ArgumentException>(nameof(candidate), () => ModelComparison.Compare(reference, candidate)).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(nameof(candidate), () => ModelComparison.Compare(candidate, reference));
        for (var position = 0; position < 3; position++)
        {
            KeyValuePair<string, PredictiveScore>[] models = [new("a", reference), new("b", reference), new("c", reference)];
            models[position] = new("other", candidate);
            Assert.Throws<ArgumentException>("scores", () => ModelRanking.Create(models));
        }
    }

    private static AnalysisPlan PlanWith(bool hasInteraction, string key = "cell", string successes = Successes, string trials = "trials",
        SamplingCheckOptions? checks = null, int draws = 50, int warmup = 50, int chains = 4, HeldOutUnit? heldOut = null)
    {
        var age = Modeling.Formula.Continuous<double>("age", Center.At(10));
        var group = Modeling.Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        var formula = Modeling.Formula.Binomial(successes, trials)
            .On(hasInteraction ? Modeling.Formula.Intercept + (age * group) : Modeling.Formula.Intercept + age + group);
        return AnalysisPlan.Create("p", formula).WithSample(SampleRule.RequireComplete(key)).WithUnit("age", "year")
            .WithEstimand(ReplicationStudy.Plan().Estimands[0]).WithMethod(Method(Nuts, 1)).WithMethod(Method(Wide, 3));

        MethodSpec Method(string id, double deviation)
        {
            var prior = CoefficientPrior.IndependentNormal(0, deviation);
            NutsRecipe recipe = new() { Chains = chains, Warmup = warmup, Draws = draws, Checks = checks ?? s_loose };
            return heldOut is null ? BayesianLogit.Plan(id, prior, recipe, 0.95, Effect) : BayesianLogit.PlanWithScore(id, prior, recipe, 0.95, heldOut, Effect);
        }
    }

    /// <summary>Records one method of a study and no other, and reads the record from its file.</summary>
    private static RunRecord Save(BoundAnalysis bound, BayesianLogitResult result)
    {
        var run = bound.StartRun();
        run.Record(result.Outcome);
        using var stream = new MemoryStream();
        run.Finish().Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }

    private static BoundAnalysis Bind(AnalysisPlan plan, Cell[]? cells = null, string id = "original", string revision = "v1") =>
        plan.Bind(Rows(cells ?? Original, id, revision), RunRequest.Original(4101));

    /// <summary>The rows of a study, with a copy of each column that a plan can name instead.</summary>
    private static StudyData Rows(Cell[] cells, string id, string revision)
    {
        var frame = Frame(cells);
        frame.Add(Series.Create(cells.Select(cell => cell.Id).ToArray(), name: "label"));
        foreach (var name in new[] { "hits", "a", "a' out of 'b" })
        {
            frame.Add(Series.Create(cells.Select(cell => cell.Successes).ToArray(), name: name));
        }

        foreach (var name in new[] { "tries", "c", "b' out of 'c" })
        {
            frame.Add(Series.Create(cells.Select(cell => cell.Trials).ToArray(), name: name));
        }

        return StudyData.FromFrame(id, revision, frame).WithUnit("age", "year");
    }

    private static BayesianLogitResult Run(BoundAnalysis bound, string method = Nuts) => BayesianLogit.Run(bound, method, cancellationToken: Token);

    private static PredictiveScore Loo(BayesianLogitResult result) => result.LogLikelihood(Token).Loo(Token);
}
