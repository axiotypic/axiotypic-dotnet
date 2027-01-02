// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Bayesian;

public sealed class BayesianComparisonTests
{
    private const string Evidence = "Other schools";
    private const string Other = "C-A-at-12";

    // Few draws, and limits that they pass.
    private static readonly SamplingCheckOptions s_loose = new(3, 0, 0, 1000, 1000);

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheExampleGivesTheReferenceChange()
    {
        // replication.R integrates over a grid without random numbers. The columns are the mean, P(> 0) and the interval.
        var reference = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "replication.csv"))
            .Select(line => line.Split(',')).Single(cells => cells[0] == "main-change")
            .Skip(1).Select(cell => double.Parse(cell, CultureInfo.InvariantCulture)).ToArray();
        var plan = PlanWith(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1), new() { Warmup = 1000, Draws = 2000 }, 0.95, Effect));
        var original = Fit(plan, Original, OriginalRequest, "original");
        var comparison = Compare(original, Fit(plan, Replication, Replicate(original.Record), "replication"));
        var change = comparison.Change!;
        Assert.Empty(comparison.Issues);
        Assert.Equal((EstimateKind.PosteriorMean, 0.95, Effect), (change.Kind, change.Level, change.EstimandId));
        Near(reference[0], change.Estimate, "estimateSimulationError");
        Near(reference[1], Number(change, "probabilityPositive"), "probabilitySimulationError");
        Near(reference[2], change.Lower, "lowerSimulationError");
        Near(reference[3], change.Upper, "upperSimulationError");

        // Five standard errors. The upper limit keeps a wrong error from hiding a wrong change.
        void Near(double expected, double actual, string error)
        {
            var size = Number(change, error);
            Assert.InRange(size, 1e-5, 0.1);
            Assert.InRange(actual, expected - (5 * size), expected + (5 * size));
        }
    }

    [Fact]
    public void EveryPairOfDrawsCountsForTheEstimandThatWasAskedFor()
    {
        var original = First();
        var replication = Second(original.Record);
        var a = original.Draws!["estimands"];
        var b = replication.Draws!["estimands"];
        foreach (var (element, id) in new[] { Other, Effect }.Index())
        {
            var comparison = BayesianComparison.Independent(original.Record, original.Draws, replication.Record, replication.Draws, Nuts, id);
            var change = comparison.Change!;
            var pairs = (from x in a.Draws(element) from y in b.Draws(element) select y - x).ToArray();
            Assert.Equal(pairs.Average(), change.Estimate, 1e-12);
            Assert.Equal(pairs.Count(value => value > 0) / (double)pairs.Length, Number(change, "probabilityPositive"), 1e-12);
            Assert.Equal((0.8, id), (change.Level, change.EstimandId));
            Assert.Equal(Stats.Quantile<double>(pairs, 0.1), change.Lower, 1e-12);
            Assert.Equal(Stats.Quantile<double>(pairs, 0.9), change.Upper, 1e-12);

            // The two studies are independent, so their variances add.
            var token = TestContext.Current.CancellationToken;
            var (first, second) = (a.Summary(element, 0.8, token), b.Summary(element, 0.8, token));
            Assert.Equal(Math.Sqrt(Math.Pow(first.StandardDeviation, 2) + Math.Pow(second.StandardDeviation, 2)), Number(change, "posteriorStandardDeviation"), 1e-12);
            Assert.Equal(Math.Sqrt(Math.Pow(first.MonteCarloStandardError, 2) + Math.Pow(second.MonteCarloStandardError, 2)),
                Number(change, "estimateSimulationError"), 1e-12);
            Assert.Equal(first.Mean, comparison.OriginalEffect!.Estimate);
            Assert.Equal(second.Mean, comparison.ReplicationEffect!.Estimate);
            Assert.Equal(Evidence, comparison.Evidence);
            Assert.Empty(comparison.Issues);
            Assert.Empty(comparison.PlanDifferences);
        }
    }

    [Fact]
    public void TheFourDifferencesOfTheDesignUseTheElementThatWasAskedFor()
    {
        // The draws 0 and 2 against 0 and 10 give -2, 0, 8 and 10. The first elements would give other numbers.
        var change = ProductPrecision.Measure(Pairs((500, 0), (-500, 2)), Pairs((7, 0), (9, 10)), 1, 0.025);
        Assert.Equal((4, 0.5), (change.Mean, change.Positive.Value));
        Assert.Equal(-1.85, change.Lower.Value, 1e-12);
        Assert.Equal(9.85, change.Upper.Value, 1e-12);
        Assert.Equal(PrecisionFailure.InsufficientDraws, change.Lower.Failure);

        static VariableDraws Pairs(params (double Decoy, double Value)[] rows)
        {
            var draws = new VariableDraws(1, rows.Length, "estimands", 2, null, null, true);
            foreach (var (index, (decoy, value)) in rows.Index())
            {
                draws.Store(0, index, [decoy, value], ParameterTransform.Identity);
            }

            return draws;
        }
    }

    [Fact]
    public void SavedFilesGiveTheSameChangeAndNeedOnlyTheEstimands()
    {
        var original = First();
        var replication = Second(original.Record);
        var expected = Compare(original, replication);
        Same(Compare(Reload(original), Reload(replication)));
        Same(Compare(original with { Draws = original.Draws!.Keep("estimands") }, replication));

        // The number of workers does not change the draws.
        Same(Compare(Fit(Plan(), Original, OriginalRequest, "original", workers: 1), replication));

        void Same(BayesianComparison actual)
        {
            Assert.NotNull(actual.Change);
            Assert.Equal(expected.ToString(), actual.ToString());
            Assert.Equal(expected.Change!.Details.ToString(), actual.Change.Details.ToString());
        }
    }

    [Fact]
    public void AReusedSeedHoldsBackThisComparisonAndNotTheWaldOne()
    {
        var plan = Plan().WithMethod(WaldLogit.Plan(Wald, new(), 0.95, Effect));
        var original = Fit(plan, Original, OriginalRequest, "original");
        var other = Fit(plan, Replication, Replicate(original.Record), "replication");
        var expected = FrequentistComparison.Independent(original.Record, other.Record, Wald, Effect).Change!;
        var blocked = Fit(plan, Replication, Replicate(original.Record, 4101), "replication");
        Assert.Null(blocked.Draws);
        Assert.Equal(RunStatus.Partial, blocked.Record.Status);
        foreach (var (first, second) in new[] { (original, blocked), (Reload(original), Reload(blocked)) })
        {
            // A file can be left from another run. Nothing reads it.
            var comparison = Compare(first, second with { Draws = other.Draws });
            AssertHeldBack(comparison, RunIssueCode.EstimateUnavailable, RunIssueCode.StreamOverlap);
            Assert.Contains("StreamOverlap", comparison.Issues[0].Message, StringComparison.Ordinal);
            Assert.NotNull(comparison.OriginalEffect);
            Assert.Null(comparison.ReplicationEffect);
            var wald = FrequentistComparison.Independent(first.Record, second.Record, Wald, Effect);
            Assert.Empty(wald.Issues);
            Assert.Equal((expected.Estimate, expected.Lower, expected.Upper), (wald.Change!.Estimate, wald.Change.Lower, wald.Change.Upper));
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(2)]
    public void TwoFitsThatShareAnyChainHaveNoChange(int chains)
    {
        // Neither run replicates the other, so nothing blocked the second sampler.
        var original = First();
        var second = Fit(Plan(chains), Replication, ReplicationRequestWith(4101), "replication");
        var comparison = Compare(Reload(original), Reload(second));
        AssertHeldBack(comparison, RunIssueCode.NotAReplication, RunIssueCode.StreamOverlap);

        // Both methods ran, so the overlap holds back only the change, although the scope of its code is a method.
        var issues = Assert.IsType<TableBlock>(comparison.ToContent(ContentOptions.Default).Blocks[^1]);
        Assert.Equal(IssueScope.Method, comparison.Issues[1].Scope);
        Assert.All(issues.Rows, row => Assert.Equal("Blocks comparison", row[0].ToString()));
        Assert.Equal(original.Record.Effect(Nuts, Effect).Estimate, comparison.OriginalEffect!.Estimate);
        Assert.Equal(second.Record.Effect(Nuts, Effect).Estimate, comparison.ReplicationEffect!.Estimate);
        Assert.Null(comparison.Evidence);
    }

    [Fact]
    public void AMethodThatDoesNotNameItsRandomNumbersHasNoChange()
    {
        // BayesianLogit refuses such a plan, so another program must have written the outcome.
        var known = Method();
        foreach (var method in new[] { known.WithUnknownStreams(), known.WithStreams(RandomStreamOperation.BayesianFit, 3) })
        {
            var bound = PlanWith(method).Bind(Data(Original, "original"), OriginalRequest);
            var original = Finish(bound, MethodOutcome.Succeeded(bound, Nuts, [ByHand(Other), ByHand(Effect)]));
            var later = PlanWith(method).Bind(Data(Replication, "replication"), Replicate(original));
            var comparison = Compare(new(original, null), new(Finish(later), null));
            Assert.Null(comparison.Change);
            var issue = comparison.Issues.Single(issue => issue.Code == RunIssueCode.StreamIdentityUnknown);
            Assert.Contains("'original'", issue.Message, StringComparison.Ordinal);
            Assert.Equal(1, comparison.OriginalEffect!.Estimate);
        }
    }

    [Fact]
    public void DrawsThatAreNotThoseOfTheRecordHaveNoChange()
    {
        var original = First();
        var replication = Second(original.Record);

        // The same seed and settings with one other count. Only the fingerprint can tell.
        Cell[] cells = [.. Replication];
        cells[0] = cells[0] with { Successes = cells[0].Successes - 1 };
        var altered = Fit(Plan(), cells, Replicate(original.Record), "replication");
        Assert.Equal(replication.Draws!.Options, altered.Draws!.Options);

        // No draw came near this limit, so the draws are equal and only the settings can tell.
        var recipe = new NutsRecipe { Warmup = 100, Draws = 60, MaxEnergyIncrease = 999, Checks = s_loose };
        var limited = Fit(PlanWith(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1), recipe, 0.8, Other, Effect)),
            Replication, ReplicationRequest, "replication");
        Assert.Equal(replication.Draws["estimands"].Draws(1), limited.Draws!["estimands"].Draws(1));
        foreach (var (draws, words) in new[]
        {
            (null, "There are no draws for 'replication'"),
            (original.Draws, "The draws for 'replication' are not"),
            (altered.Draws, "The draws for 'replication' are not"),
            (limited.Draws, "The draws for 'replication' are not"),
            (replication.Draws.Keep("coefficients"), "The draws for 'replication' are not"),
        })
        {
            var comparison = Compare(original, replication with { Draws = draws });
            AssertHeldBack(comparison, RunIssueCode.DrawsUnavailable);
            Assert.Contains(words, comparison.Issues[0].Message, StringComparison.Ordinal);
            Assert.NotNull(comparison.ReplicationEffect);
        }

        AssertHeldBack(Compare(replication with { Record = original.Record }, original with { Record = replication.Record }),
            RunIssueCode.DrawsUnavailable, RunIssueCode.DrawsUnavailable);

        // A record from another program has no fingerprint.
        var bound = Plan().Bind(Data(Replication, "replication"), Replicate(original.Record));
        var foreign = Finish(bound, MethodOutcome.Succeeded(bound, Nuts, [ByHand(Other), ByHand(Effect)], MethodValues.Empty.With("samplingCheck", "passed")));
        AssertHeldBack(Compare(original, replication with { Record = foreign }), RunIssueCode.DrawsUnavailable);
    }

    [Fact]
    public void DrawsThatFailedTheirCheckHaveNoChange()
    {
        var plan = Plan(checks: new SamplingCheckOptions());
        var original = Fit(plan, Original, OriginalRequest, "original");
        var replication = Fit(plan, Replication, Replicate(original.Record), "replication");
        var comparison = Compare(Reload(original), Reload(replication));
        AssertHeldBack(comparison, RunIssueCode.EstimateNotComparable, RunIssueCode.EstimateNotComparable);
        Assert.True(original.Record.Outcomes[0].Details.TryGetText("samplingProblems", out var problems));
        Assert.EndsWith($" passed their check. {problems}", comparison.Issues[0].Message, StringComparison.Ordinal);
        Assert.NotNull(comparison.OriginalEffect);
        Assert.NotNull(comparison.ReplicationEffect);
    }

    [Fact]
    public void OneChainInAStudyHasNoChangeEvenIfAnOlderRecordSaysThatItPassed()
    {
        // Every limit passes, and the two plans are equal.
        var original = Fit(Plan(chains: 1), Original, OriginalRequest, "original");
        var replication = Fit(Plan(chains: 1), Replication, Replicate(original.Record), "replication");
        var comparison = Compare(Reload(original), Reload(replication));
        AssertHeldBack(comparison, RunIssueCode.EstimateNotComparable, RunIssueCode.EstimateNotComparable);
        Assert.All(comparison.Issues, issue => Assert.Contains("passed their check. rank R-hat incomplete. One chain", issue.Message, StringComparison.Ordinal));
        Assert.NotNull(comparison.OriginalEffect);

        var older = Compare(Reload(AsPassed(original, Original)), Reload(AsPassed(replication, Replication)));
        AssertHeldBack(older, RunIssueCode.EstimateNotComparable, RunIssueCode.EstimateNotComparable);
        Assert.Equal("The draws of 'nuts' for 'original' have only one chain, so nothing shows whether chains from other starts agree.",
            older.Issues[0].Message);

        // The same step leaves a study with two chains as it was, so only the number of chains holds back the change above.
        var first = Fit(Plan(chains: 2), Original, OriginalRequest, "original");
        var second = Fit(Plan(chains: 2), Replication, Replicate(first.Record), "replication");
        Assert.NotNull(Compare(AsPassed(first, Original), AsPassed(second, Replication)).Change);
    }

    [Fact]
    public void AWarmupTooShortForTheScalesHasNoChangeEvenIfAnOlderRecordSaysThatItPassed()
    {
        var (original, replication) = Pair(warmup: 19, adaptMass: true);
        var comparison = Compare(Reload(original), Reload(replication));
        AssertHeldBack(comparison, RunIssueCode.EstimateNotComparable, RunIssueCode.EstimateNotComparable);
        Assert.All(comparison.Issues, issue => Assert.Contains("passed their check. Each chain  warm-up steps 19 (minimum 20).", issue.Message, StringComparison.Ordinal));

        var older = Compare(Reload(AsPassed(original, Original)), Reload(AsPassed(replication, Replication)));
        AssertHeldBack(older, RunIssueCode.EstimateNotComparable, RunIssueCode.EstimateNotComparable);
        Assert.Equal("The number of warm-up steps of 'nuts' for 'original' is 19. The sampler needs at least 20 to learn a scale for each parameter.",
            older.Issues[0].Message);

        // The same step leaves these as they were, so only the number of steps holds back the change above.
        foreach (var (warmup, adaptMass) in new[] { (20, true), (19, false) })
        {
            var (first, second) = Pair(warmup, adaptMass);
            Assert.NotNull(Compare(AsPassed(first, Original), AsPassed(second, Replication)).Change);
        }

        static (Study Original, Study Replication) Pair(int warmup, bool adaptMass)
        {
            var recipe = new NutsRecipe { Warmup = warmup, AdaptMass = adaptMass, Draws = 60, Checks = s_loose };
            var plan = PlanWith(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1), recipe, 0.8, Other, Effect));
            var original = Fit(plan, Original, OriginalRequest, "original");
            return (original, Fit(plan, Replication, Replicate(original.Record), "replication"));
        }
    }

    // Up to version 0.27, a record of one chain or of a short warm-up had this status and no problems.
    private static Study AsPassed(Study study, Cell[] cells)
    {
        var bound = study.Record.Plan.Bind(Data(cells, study.Record.StudyId), study.Record.Request);
        var outcome = study.Record.Outcomes[0];
        var details = MethodValues.Empty.With("samplingCheck", "passed");
        Assert.True(outcome.Details.TryGetText("orderedDrawsSha256", out var fingerprint));
        return study with { Record = Finish(bound, MethodOutcome.Succeeded(bound, Nuts, [.. outcome.Effects], details.With("orderedDrawsSha256", fingerprint))) };
    }

    [Fact]
    public void AnEstimateThatTheDrawsDoNotGiveHasNoChange()
    {
        // Someone can record another estimate with the details of BayesianLogit, and those say that the draws belong to it.
        var original = First();
        var bound = Plan().Bind(Data(Replication, "replication"), Replicate(original.Record));
        var result = BayesianLogit.Run(bound, Nuts, cancellationToken: TestContext.Current.CancellationToken);
        var known = result.Outcome.Effects.Single(effect => effect.EstimandId == Effect);
        var (kind, estimate, level, lower, upper) = (known.Kind, known.Estimate, known.Level, known.Lower, known.Upper);
        foreach (var (effect, words) in new[]
        {
            (ReportedEffect.Create(Effect, EstimateKind.MaximumLikelihood, estimate, level, lower, upper), "is not one that BayesianLogit gives"),
            (ReportedEffect.Create(Effect, kind, estimate, 0.5, lower, upper), "is not one that BayesianLogit gives"),
            (ReportedEffect.Create(Effect, kind, estimate + 1e-6, level, lower, upper), "is not the one that its draws give"),
            (ReportedEffect.Create(Effect, kind, estimate, level, lower - 1e-6, upper), "is not the one that its draws give"),
            (ReportedEffect.Create(Effect, kind, estimate, level, lower, upper + 1e-6), "is not the one that its draws give"),
        })
        {
            var comparison = Compare(original, Record(effect));
            AssertHeldBack(comparison, RunIssueCode.EstimateNotComparable);
            Assert.Contains($"for 'replication' {words}", comparison.Issues[0].Message, StringComparison.Ordinal);
            Assert.Equal(effect.Estimate, comparison.ReplicationEffect!.Estimate);
        }

        // Another processor can round the last digits in another way.
        Assert.NotNull(Compare(original, Record(ReportedEffect.Create(Effect, kind, Math.BitIncrement(estimate), level, Math.BitDecrement(lower), upper))).Change);

        // The other estimand is not part of this comparison.
        var other = MethodOutcome.Succeeded(bound, Nuts, [ByHand(Other), known], result.Outcome.Details);
        Assert.NotNull(Compare(original, new(Finish(bound, other), result.Posterior)).Change);

        Study Record(ReportedEffect effect) => new(Finish(bound, MethodOutcome.Succeeded(bound, Nuts,
            [result.Outcome.Effects.Single(item => item.EstimandId == Other), effect], result.Outcome.Details)), result.Posterior);
    }

    [Fact]
    public void ACopyOfTheFirstStudyHasNoChange()
    {
        var original = First();
        var copy = Original.Reverse().Select((cell, i) => cell with { Id = $"new{i}" }).ToArray();
        var request = RunRequest.Replicate(original.Record, 9203, Evidence).WithExpectedGrid(OriginalRequest.ExpectedGrid!);
        var second = Fit(Plan(), copy, request, "replication");
        AssertHeldBack(Compare(original, second), RunIssueCode.SuspectedReuse);
        AssertHeldBack(Compare(Reload(original), Reload(second)), RunIssueCode.SuspectedReuse);

        copy[0] = copy[0] with { Successes = copy[0].Successes - 1 };
        Assert.NotNull(Compare(original, Fit(Plan(), copy, request, "replication")).Change);
    }

    [Fact]
    public void AnotherPriorHoldsBackTheChangeAndAnotherMethodIsANote()
    {
        var original = First();
        var request = Replicate(original.Record).WithPlanChange(PlanChangeKind.PlannedAmendment, "r");
        var wider = PlanWith(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 2), Recipe(4, s_loose), 0.8, Other, Effect));
        AssertHeldBack(Compare(original, Fit(wider, Replication, request, "replication")), RunIssueCode.PlanChanged);

        // The draws hold the estimands in the order of the plan, so another order is another method.
        var reordered = PlanWith(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1), Recipe(4, s_loose), 0.8, Effect, Other));
        AssertHeldBack(Compare(original, Fit(reordered, Replication, request, "replication")), RunIssueCode.PlanChanged);

        var added = Compare(original, Fit(Plan().WithMethod(WaldLogit.Plan(Wald, new(), 0.95, Effect)), Replication, request, "replication"));
        Assert.Equal(Compare(original, Second(original.Record)).Change!.Estimate, added.Change!.Estimate);
        var note = Assert.Single(added.Issues);
        Assert.Equal((RunIssueCode.PlanChanged, false), (note.Code, note.IsBlocking));
        Assert.Equal(PlanPart.Method, Assert.Single(added.PlanDifferences).Part);
    }

    [Fact]
    public void AScoreInOnePlanOnlyHoldsBackTheChangeAndOneInAnotherMethodIsANote()
    {
        var original = First();
        var request = Replicate(original.Record).WithPlanChange(PlanChangeKind.PlannedAmendment, "r");
        AssertHeldBack(Compare(original, Fit(PlanWith(Scored(Nuts)), Replication, request, "replication")), RunIssueCode.PlanChanged);

        var token = TestContext.Current.CancellationToken;
        var bound = Plan().WithMethod(Scored("scored")).Bind(Data(Replication, "replication"), request);
        var (plain, scored) = (BayesianLogit.Run(bound, Nuts, cancellationToken: token), BayesianLogit.Run(bound, "scored", cancellationToken: token));
        var added = Compare(original, new(Finish(bound, plain.Outcome, scored.Outcome), plain.Posterior));
        Assert.NotNull(scored.Score);
        Assert.Equal(Compare(original, Second(original.Record)).Change!.Estimate, added.Change!.Estimate);
        var note = Assert.Single(added.Issues);
        Assert.Equal((RunIssueCode.PlanChanged, false), (note.Code, note.IsBlocking));

        // Both studies can have the same score.
        original = Fit(PlanWith(Scored(Nuts)), Original, OriginalRequest, "original");
        var both = Compare(original, Fit(PlanWith(Scored(Nuts)), Replication, Replicate(original.Record), "replication"));
        Assert.Equal(added.Change.Estimate, both.Change!.Estimate);

        static MethodSpec Scored(string id) =>
            BayesianLogit.PlanWithScore(id, CoefficientPrior.IndependentNormal(0, 1), Recipe(4, s_loose), 0.8, HeldOutUnit.Row, Other, Effect);
    }

    [Fact]
    public void AMethodThatIsNotBayesianLogitIsRefused()
    {
        var plan = Plan().WithMethod(WaldLogit.Plan(Wald, new(), 0.95, Effect));
        var bound = plan.Bind(Data(Original, "original"), OriginalRequest);
        var record = Finish(bound);
        Assert.Throws<ArgumentException>("methodId", () => BayesianComparison.Independent(record, null, record, null, Wald, Effect));
        Assert.Throws<ArgumentException>("methodId", () => BayesianComparison.Independent(record, null, record, null, "x", Effect));
        Assert.Throws<ArgumentException>("estimandId", () => BayesianComparison.Independent(record, null, record, null, Nuts, "x"));
        Assert.Throws<ArgumentNullException>("original", () => BayesianComparison.Independent(null!, null, record, null, Nuts, Effect));
        Assert.Throws<ArgumentNullException>("replication", () => BayesianComparison.Independent(record, null, null!, null, Nuts, Effect));
        Assert.Throws<ArgumentNullException>("methodId", () => BayesianComparison.Independent(record, null, record, null, null!, Effect));
        Assert.Throws<ArgumentNullException>("estimandId", () => BayesianComparison.Independent(record, null, record, null, Nuts, null!));

        var known = Method();
        var later = PlanWith(MethodSpec.Create(Nuts, BayesianLogit.Kind, 2, Other, Effect).WithSettings(known.Settings).WithStreams(RandomStreamOperation.BayesianFit, 4));
        var unknown = Finish(later.Bind(Data(Original, "original"), OriginalRequest));
        Assert.Throws<NotSupportedException>(() => BayesianComparison.Independent(record, null, unknown, null, Nuts, Effect));
    }

    [Fact]
    public void TheContentHasBothEstimatesTheChangeItsProbabilityTheEvidenceAndEachIssue()
    {
        var original = First();
        var replication = Second(original.Record);
        var (a, b) = (original.Record.Effect(Nuts, Effect), replication.Record.Effect(Nuts, Effect));
        var comparison = Compare(original, replication);
        var change = comparison.Change!;
        var probability = $"The probability that the change is above zero is {Exact(Number(change, "probabilityPositive"))}.";
        const string Independence = "Why the studies are independent: Other schools";
        CheckTable(comparison, change);
        Assert.Equal([probability, Independence], Paragraphs(comparison));
        Assert.Equal(3, comparison.ToContent(ContentOptions.Default).Blocks.Length);

        // Without a change there is no probability, and the issue says why.
        var none = Compare(original, replication with { Draws = null });
        CheckTable(none, null);
        Assert.Equal([Independence], Paragraphs(none));
        var issues = Assert.IsType<TableBlock>(none.ToContent(ContentOptions.Default).Blocks[^1]);
        Assert.Equal(["Blocks comparison", "DrawsUnavailable", Assert.Single(none.Issues).Message],
            Assert.Single(issues.Rows).Select(cell => cell.ToString()));

        // "none" is in the column of the estimates. A narrow terminal still keeps each of them on one line.
        foreach (var width in Enumerable.Range(60, 61))
        {
            using var output = new StringWriter { NewLine = "\n" };
            using (var writer = new ConsoleContentWriter(output) { Terminal = new TerminalSettings { Width = width } })
            {
                writer.Write(none.ToContent(new() { MaxDigits = null }));
            }

            var words = output.ToString().Split([' ', '\n']);
            Assert.All([a, b], effect => Assert.Contains(Exact(effect.Estimate), words));
        }

        // The default text has all of it too, with six digits of each number in the table.
        foreach (var (item, parts) in new[]
        {
            (comparison, new[] { probability, Rounded(change.Estimate), Rounded(change.Lower), Rounded(change.Upper) }),
            (none, ["none", "DrawsUnavailable", none.Issues[0].Message]),
        })
        {
            Assert.Equal(TextContentWriter.Render(item), item.ToString());
            Assert.All([.. parts, "Estimand 'B-A-at-12', method 'nuts'", "Original 'original'", "Replication 'replication'", "Change",
                Rounded(a.Estimate), Rounded(a.Lower), Rounded(a.Upper), Rounded(b.Estimate), Rounded(b.Lower), Rounded(b.Upper), "0.8", Independence],
                part => Assert.Contains(part, item.ToString(), StringComparison.Ordinal));
        }

        void CheckTable(BayesianComparison item, ReportedEffect? expected)
        {
            var table = Assert.IsType<TableBlock>(item.ToContent(new() { MaxDigits = null, MaxRows = 1 }).Blocks[0]);
            Assert.Equal("Estimand 'B-A-at-12', method 'nuts'", table.Title!.ToString());
            Assert.Equal(["Study", "Estimate", "Lower", "Upper", "Level"], table.Columns.Select(column => column.Text.ToString()));
            Assert.Equal(3, table.Rows.Length);
            Assert.Equal(Row("Original 'original'", a), table.Rows[0].Select(cell => cell.ToString()));
            Assert.Equal(Row("Replication 'replication'", b), table.Rows[1].Select(cell => cell.ToString()));
            Assert.Equal(expected is null ? ["Change", "none", "", "", ""] : Row("Change", expected), table.Rows[2].Select(cell => cell.ToString()));
        }

        static string[] Row(string study, ReportedEffect effect) =>
            [study, Exact(effect.Estimate), Exact(effect.Lower), Exact(effect.Upper), "0.8"];

        static string[] Paragraphs(BayesianComparison item) =>
            [.. item.ToContent(ContentOptions.Default).Blocks.OfType<ParagraphBlock>().Select(block => Assert.Single(block.Lines).ToString())];

        static string Exact(double value) => value.ToString(CultureInfo.InvariantCulture);

        static string Rounded(double value) => value.ToString("G6", CultureInfo.InvariantCulture);
    }

    [Fact]
    public void EachWriterEscapesTheNameOfAStudyOnce()
    {
        // Neither study has an estimate, so nothing needs the sampler.
        const string Name = "a|b\n\u202Ec";
        var original = Finish(Plan().Bind(Data(Original, Name), OriginalRequest));
        var replication = Finish(Plan().Bind(Data(Replication, "replication"), RunRequest.Replicate(original, 9203, Name)
            .WithExpectedGrid(ReplicationRequest.ExpectedGrid!)));
        var comparison = Compare(new(original, null), new(replication, null));
        Assert.Contains(@"Original 'a|b\n\u202Ec'", comparison.ToString(), StringComparison.Ordinal);

        // A record keeps the line break in the evidence as an escape, so that no writer has to escape it again.
        Assert.Contains(@"independent: a|b\u000A\u202Ec", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"a\|b\\n\\u202Ec", MarkdownContentWriter.Render(comparison), StringComparison.Ordinal);
        Assert.Contains(@"a|b\n\u202Ec", HtmlContentWriter.Render(comparison), StringComparison.Ordinal);
        foreach (var text in new[] { comparison.ToString(), MarkdownContentWriter.Render(comparison), HtmlContentWriter.Render(comparison) })
        {
            Assert.DoesNotContain('\u202E', text);
        }

        Assert.Throws<ArgumentNullException>("options", () => comparison.ToContent(null!));
    }

    private sealed record Study(RunRecord Record, Posterior? Draws);

    private static BayesianComparison Compare(Study original, Study replication) =>
        BayesianComparison.Independent(original.Record, original.Draws, replication.Record, replication.Draws, Nuts, Effect);

    private static Study First() => Fit(Plan(), Original, OriginalRequest, "original");

    private static Study Second(RunRecord original) => Fit(Plan(), Replication, Replicate(original), "replication");

    private static RunRequest Replicate(RunRecord original, ulong seed = 9203) =>
        RunRequest.Replicate(original, seed, Evidence).WithExpectedGrid(ReplicationRequest.ExpectedGrid!);

    private static RunRequest ReplicationRequestWith(ulong seed) => RunRequest.Original(seed).WithExpectedGrid(ReplicationRequest.ExpectedGrid!);

    private static NutsRecipe Recipe(int chains, SamplingCheckOptions checks) => new() { Chains = chains, Warmup = 100, Draws = 60, Checks = checks };

    private static MethodSpec Method(int chains = 4, SamplingCheckOptions? checks = null) =>
        BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1), Recipe(chains, checks ?? s_loose), 0.8, Other, Effect);

    private static AnalysisPlan Plan(int chains = 4, SamplingCheckOptions? checks = null) => PlanWith(Method(chains, checks));

    private static AnalysisPlan PlanWith(MethodSpec method) =>
        AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(ReplicationStudy.Plan().Sample!)
            .WithEstimand(ReplicationStudy.Plan().Estimands[0]).WithEstimand(Estimand.LogOddsRatio(Other, At(12, "C"), At(12, "A"))).WithMethod(method);

    private static ReportedEffect ByHand(string id) => ReportedEffect.Create(id, EstimateKind.PosteriorMean, 1, 0.8, 0, 2);

    /// <summary>Runs every method of the plan on a study.</summary>
    private static Study Fit(AnalysisPlan plan, Cell[] cells, RunRequest request, string id, int workers = -1)
    {
        var token = TestContext.Current.CancellationToken;
        var bound = plan.Bind(Data(cells, id), request);
        var result = BayesianLogit.Run(bound, Nuts, workers, token);
        return new(plan.Methods.All(method => method.Id != Wald) ? Finish(bound, result.Outcome)
            : Finish(bound, result.Outcome, WaldLogit.Run(bound, Wald, token).Outcome), result.Posterior);
    }

    private static RunRecord Finish(BoundAnalysis bound, params MethodOutcome[] outcomes)
    {
        var run = bound.StartRun();
        foreach (var outcome in outcomes)
        {
            run.Record(outcome);
        }

        return run.Finish();
    }

    private static Study Reload(Study study)
    {
        using var record = new MemoryStream();
        study.Record.Save(record);
        record.Position = 0;
        using var draws = new MemoryStream();
        study.Draws?.Save(draws);
        draws.Position = 0;
        return new(RunRecord.Load(record), study.Draws is null ? null : ParameterDraws.Load<Posterior>(draws));
    }

    private static double Number(ReportedEffect effect, string name)
    {
        Assert.True(effect.Details.TryGetNumber(name, out var value), name);
        return value;
    }

    private static void AssertHeldBack(BayesianComparison comparison, params RunIssueCode[] codes)
    {
        Assert.Null(comparison.Change);
        Assert.Equal(codes, comparison.Issues.Select(issue => issue.Code));
        Assert.All(comparison.Issues, issue => Assert.True(issue.IsBlocking));
    }
}
