// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Regression;

public sealed class WaldLogitTests
{
    private const string Other = "C-A-at-12";

    [Fact]
    public void ThePlanHasEverySettingThatChangesTheResult()
    {
        // The file in the repository has this method, written out by hand.
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "study.plan.json"));
        var saved = AnalysisPlan.Load(file).Methods[0];
        var method = WaldLogit.Plan(Wald, new CountFitOptions(), 0.95, Effect);
        Assert.Equal((saved.Id, saved.Kind, saved.Version, saved.IsRandomized), (method.Id, method.Kind, method.Version, method.IsRandomized));
        Assert.Equal(saved.Settings.ToString(), method.Settings.ToString());
        Assert.Equal(saved.EstimandIds, method.EstimandIds);
        Assert.Equal("level = 0.9 and maxIterations = 7 and rankTolerance = 1E-08 and tolerance = 0.001",
            WaldLogit.Plan(Wald, new() { MaxIterations = 7, Tolerance = 1e-3, RankTolerance = 1e-8 }, 0.9, Effect).Settings.ToString());
    }

    [Fact]
    public void APlanRefusesSettingsThatCannotRun()
    {
        Assert.Throws<ArgumentNullException>("options", () => WaldLogit.Plan(Wald, null!, 0.95, Effect));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => WaldLogit.Plan(Wald, new(), 1, Effect));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => WaldLogit.Plan(Wald, new(), double.NaN, Effect));
        Assert.Throws<ArgumentOutOfRangeException>("MaxIterations", () => WaldLogit.Plan(Wald, new() { MaxIterations = 0 }, 0.95, Effect));
        Assert.Throws<ArgumentOutOfRangeException>("Tolerance", () => WaldLogit.Plan(Wald, new() { Tolerance = 1 }, 0.95, Effect));
        Assert.Throws<ArgumentException>("estimandIds", () => WaldLogit.Plan(Wald, new(), 0.95));
    }

    [Fact]
    public void BothStudiesGiveTheReferenceEstimates()
    {
        // GLM fits in R give these values. See AnalysisPlanFitTests.
        Check(Original, OriginalRequest, 1.2390774317791506, 0.86290404375521956);
        Check(Replication, ReplicationRequest, 1.1359569146548285, 0.40352676981509022);

        static void Check(Cell[] cells, RunRequest request, double estimate, double error)
        {
            var bound = Plan().Bind(Data(cells), request);
            var result = WaldLogit.Run(bound, Wald, TestContext.Current.CancellationToken);
            var fit = result.Fit!.GetFitOrThrow();
            Assert.Equal((50, 1e-9), (result.Fit.Record.Count!.MaxIterations, result.Fit.Record.Count.Tolerance));

            var record = Save(bound, result.Outcome);
            var effect = record.Effect(Wald, Effect);
            Assert.Equal((EstimateKind.MaximumLikelihood, 0.95), (effect.Kind, effect.Level));
            Assert.Equal(estimate, effect.Estimate, 1e-9);
            Assert.True(effect.Details.TryGetNumber("standardError", out var actual));
            Assert.Equal(error, actual, 1e-9);
            Assert.Equal(estimate - (1.959963984540054 * error), effect.Lower, 1e-8);
            Assert.Equal(estimate + (1.959963984540054 * error), effect.Upper, 1e-8);

            var details = record.Outcomes[0].Details;
            Assert.True(details.TryGetNumber("iterations", out var iterations) && iterations == fit.Iterations);
            Assert.True(details.TryGetText("fitStatus", out var status) && status == nameof(FitStatus.Success));
        }
    }

    [Fact]
    public void TheMethodUsesTheSettingsOfThePlan()
    {
        var narrow = Run(WaldLogit.Plan("m", new(), 0.5, Effect));
        var wide = Run(WaldLogit.Plan("m", new(), 0.95, Effect));
        Assert.Equal(0.5, narrow.Outcome.Effects[0].Level);
        Assert.True(narrow.Outcome.Effects[0].Lower > wide.Outcome.Effects[0].Lower);

        AssertFailed(FitStatus.NotConverged, "did not converge", Run(WaldLogit.Plan("m", new() { MaxIterations = 1 }, 0.95, Effect)));
        AssertFailed(FitStatus.RankDeficient, "linearly dependent", Run(WaldLogit.Plan("m", new() { RankTolerance = 0.9 }, 0.95, Effect)));

        static WaldLogitResult Run(MethodSpec method) =>
            WaldLogit.Run(Plan().WithMethod(method).Bind(Data(Original), OriginalRequest), "m", TestContext.Current.CancellationToken);
    }

    [Fact]
    public void EachEstimandIsReportedInTheOrderOfTheMethod()
    {
        var plan = Plan().WithEstimand(Estimand.LogOddsRatio(Other, At(12, "C"), At(12, "A")))
            .WithMethod(WaldLogit.Plan("both", new(), 0.95, Other, Effect));
        var bound = plan.Bind(Data(Original), OriginalRequest);
        var result = WaldLogit.Run(bound, "both", TestContext.Current.CancellationToken);
        Assert.Equal([Other, Effect], result.Outcome.Effects.Select(effect => effect.EstimandId));
        var fit = result.Fit!.GetFitOrThrow();
        Assert.All(result.Outcome.Effects, effect => Assert.Equal(fit.Estimate(bound.Resolve(effect.EstimandId).Contrast)[0].Estimate, effect.Estimate));
    }

    [Fact]
    public void ADesignWithoutFullRankFailsAndLeavesTheOtherMethod()
    {
        // Nobody in C was observed. The rows still determine the estimand, so the study binds with no note. Its design has
        // two columns of zeros, which this method cannot fit.
        var cells = Original.Where(cell => cell.Group != "C").ToArray();
        var bound = Plan().Bind(Data(cells), RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "B"], [8, 10, 12], 10)));
        Assert.Empty(bound.Notes);
        var result = WaldLogit.Run(bound, Wald, TestContext.Current.CancellationToken);
        AssertFailed(FitStatus.RankDeficient, "linearly dependent", result);
        Assert.IsType<RankDeficient>(result.Fit!.Result.Value);

        var effect = ReportedEffect.Create(Effect, EstimateKind.PosteriorMean, 1, 0.95, 0, 2);
        var record = Save(bound, result.Outcome, MethodOutcome.Succeeded(bound, Nuts, [effect]));
        Assert.Equal((RunStatus.Partial, false, true), (record.Status, record.MethodSucceeded(Wald), record.MethodSucceeded(Nuts)));
        Assert.Equal(result.Outcome.Reason, record.Outcomes[0].Reason);
        Assert.Throws<InvalidOperationException>(() => record.Effect(Wald, Effect));
    }

    [Fact]
    public void ASeparatedStudyFails()
    {
        // Every trial in B succeeded, so the likelihood has no maximum.
        var cells = Original.Select(cell => cell.Group == "B" ? cell with { Successes = cell.Trials } : cell).ToArray();
        var bound = Plan().Bind(Data(cells), OriginalRequest);
        AssertFailed(FitStatus.Separated, "no finite maximum", WaldLogit.Run(bound, Wald, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ARowWithNoTrialsFailsWithoutAFit()
    {
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(WaldLogit.Plan(Wald, new(), 0.95, Effect));
        var bound = plan.Bind(Data([.. Original, new Cell("empty", "A", 9, 0, 0)]), RunRequest.Original(1));
        var result = WaldLogit.Run(bound, Wald, TestContext.Current.CancellationToken);
        Assert.Equal((MethodStatus.Failed, "Row 9 has no trials. Leave out such rows."), (result.Outcome.Status, result.Outcome.Reason));
        Assert.Null(result.Fit);
    }

    [Fact]
    public void ABlockedMethodIsNotFitted()
    {
        // The plan of the first run says that a method with this name and kind draws random numbers, and the later plan does not.
        var earlier = WithMethod(MethodSpec.Create(Wald, WaldLogit.Kind, 1, Effect).WithUnknownStreams());
        var first = earlier.Bind(Data(Original, "original"), OriginalRequest);
        var original = Save(first, MethodOutcome.Failed(first, Wald, "r"));
        var request = RunRequest.Replicate(original, 9203, "Other schools").WithPlanChange(PlanChangeKind.PlannedAmendment, "r")
            .WithExpectedGrid(ReplicationRequest.ExpectedGrid!);
        var bound = WithMethod(WaldLogit.Plan(Wald, new(), 0.95, Effect)).Bind(Data(Replication), request);
        Assert.True(bound.IsBlocked(Wald));

        // It does not even look at a token that is canceled already.
        var result = WaldLogit.Run(bound, Wald, new CancellationToken(canceled: true));
        Assert.Equal(MethodStatus.Blocked, result.Outcome.Status);
        Assert.StartsWith("StreamIdentityUnknown: ", result.Outcome.Reason, StringComparison.Ordinal);
        Assert.Null(result.Fit);
        Assert.False(Save(bound, result.Outcome).MethodSucceeded(Wald));
    }

    [Fact]
    public void ACanceledFitIsRecordedAsCanceled()
    {
        var bound = Plan().Bind(Data(Original), OriginalRequest);
        var result = WaldLogit.Run(bound, Wald, new CancellationToken(canceled: true));
        Assert.Null(result.Fit);
        Assert.Equal(MethodStatus.Canceled, Save(bound, result.Outcome).Outcomes[0].Status);
    }

    [Fact]
    public void AMethodThatThisLibraryDoesNotKnowIsRefused()
    {
        var settings = WaldLogit.Plan(Wald, new(), 0.95, Effect).Settings;
        AssertUnknown("version 2", MethodSpec.Create(Wald, WaldLogit.Kind, 2, Effect).WithSettings(settings));
        AssertUnknown("random numbers", Method(settings).WithStreams(RandomStreamOperation.BayesianFit, 1));
        AssertUnknown("names its own code", Method(settings).WithCode(MethodCode.Create("s", "1", "f")));
        AssertUnknown("setting 'a\\u001Bb'", Method(settings.With("a\u001bb", 1)));
        AssertUnknown("'level'", Method(MethodValues.Empty.With("maxIterations", 50).With("tolerance", 1e-9)));
        foreach (var (name, value) in new[] { ("level", 1d), ("maxIterations", 0), ("maxIterations", 1.5), ("maxIterations", 1e10), ("tolerance", 0), ("rankTolerance", 2) })
        {
            AssertUnknown($"'{name}'", Method(settings.With(name, value)));
        }

        AssertUnknown("'maxIterations'", Method(settings.With("maxIterations", "50")));

        var bound = Plan().Bind(Data(Original), OriginalRequest);
        Assert.Throws<ArgumentException>("methodId", () => WaldLogit.Run(bound, Nuts, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>("methodId", () => WaldLogit.Run(bound, "x", TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>("bound", () => WaldLogit.Run(null!, Wald, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>("methodId", () => WaldLogit.Run(bound, null!, TestContext.Current.CancellationToken));

        static MethodSpec Method(MethodValues settings) => MethodSpec.Create(Wald, WaldLogit.Kind, 1, Effect).WithSettings(settings);

        static void AssertUnknown(string words, MethodSpec method)
        {
            var bound = WithMethod(method).Bind(Data(Original), OriginalRequest);
            var error = Assert.Throws<NotSupportedException>(() => WaldLogit.Run(bound, Wald, TestContext.Current.CancellationToken));
            Assert.Contains(words, error.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>The plan of the example with only this method.</summary>
    private static AnalysisPlan WithMethod(MethodSpec method) =>
        AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(Plan().Sample!).WithEstimand(Plan().Estimands[0]).WithMethod(method);

    private static void AssertFailed(FitStatus status, string words, WaldLogitResult result)
    {
        Assert.Equal(MethodStatus.Failed, result.Outcome.Status);
        Assert.Empty(result.Outcome.Effects);
        Assert.Contains(words, result.Outcome.Reason, StringComparison.Ordinal);
        Assert.True(result.Outcome.Details.TryGetText("fitStatus", out var text));
        Assert.Equal(status.ToString(), text);
        Assert.Equal(status, result.Fit!.Record.Status);
    }

    private static RunRecord Save(BoundAnalysis bound, params MethodOutcome[] outcomes)
    {
        var run = bound.StartRun();
        Array.ForEach(outcomes, run.Record);
        using var stream = new MemoryStream();
        run.Finish().Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }
}
