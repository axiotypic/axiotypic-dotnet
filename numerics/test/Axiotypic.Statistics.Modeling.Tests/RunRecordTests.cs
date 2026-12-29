// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Modeling;

public sealed class RunRecordTests
{
    // Python's hashlib gives these for the rules in StudyFingerprint and the cells in ReplicationStudy.
    internal const string OriginalRows = "rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2";
    internal const string OriginalCells = "observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b";
    internal const string ReplicationRows = "rows-v1:072c5cde2fa1d05c318f1efbe6b6c537e29ee18e410fad3b0c87e92175cfe52e";
    internal const string ReplicationCells = "observed-cells-v1:07ff6921c3ab85ddb365a000d6adf23c0463bb3f102dcebb7a9d93d81d1af672";

    [Fact]
    public void ARecordHasWhatWasAskedAndWhatEachMethodAnswered()
    {
        var bound = Bind(Original);
        var run = bound.StartRun();
        run.Record(MethodOutcome.Failed(bound, Nuts, "No start had a finite density.", MethodValues.Empty.With("attempts", 100)));
        run.Record(MethodOutcome.Succeeded(bound, Wald, [WaldEffect()], MethodValues.Empty.With("iterations", 4)));
        var record = run.Finish();

        Assert.Same(bound.Plan, record.Plan);
        Assert.Equal(("study", "v1", 9, 4101UL), (record.StudyId, record.Revision, record.RowCount, record.Request.Seed));
        Assert.Same(bound.Request.ExpectedGrid, record.Request.ExpectedGrid);
        Assert.Empty(record.Notes);
        Assert.Same(RunEnvironment.Current, record.Environment);

        // The outcomes have the order of the plan and not of the calls.
        Assert.Equal([(Wald, MethodStatus.Succeeded), (Nuts, MethodStatus.Failed)], record.Outcomes.Select(outcome => (outcome.MethodId, outcome.Status)));
        Assert.Equal(RunStatus.Partial, record.Status);
        Assert.True(record.MethodSucceeded(Wald));
        Assert.False(record.MethodSucceeded(Nuts));
        var effect = record.Effect(Wald, Effect);
        Assert.Equal((EstimateKind.MaximumLikelihood, 1.239, 0.95, -0.452, 2.930), (effect.Kind, effect.Estimate, effect.Level, effect.Lower, effect.Upper));
        Assert.True(effect.Details.TryGetNumber("standardError", out var error) && error == 0.863);
        Assert.Equal("No start had a finite density.", record.Outcomes[1].Reason);
        Assert.Equal("attempts = 100", record.Outcomes[1].Details.ToString());
        Assert.Equal("The method 'nuts' has no estimates. Its status is Failed.",
            Assert.Throws<InvalidOperationException>(() => record.Effect(Nuts, Effect)).Message);
        Assert.Throws<ArgumentException>("estimandId", () => record.Effect(Nuts, "x"));
        Assert.Throws<ArgumentException>("methodId", () => record.Effect("x", Effect));
        Assert.Throws<ArgumentException>("methodId", () => record.MethodSucceeded("x"));
    }

    [Fact]
    public void AMethodThatNobodyRanIsInTheRecord()
    {
        var bound = Bind(Original);
        var record = bound.StartRun().Finish();
        Assert.Equal([MethodStatus.NotAttempted, MethodStatus.NotAttempted], record.Outcomes.Select(outcome => outcome.Status));
        Assert.Equal(RunStatus.Unsuccessful, record.Status);
        Assert.All(record.Outcomes, outcome => Assert.Null(outcome.Streams));
    }

    [Fact]
    public void ARunSucceedsOnlyIfEveryMethodDoes()
    {
        var bound = Bind(Original);
        MethodOutcome wald = MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]), nuts = MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]);
        Assert.Equal(RunStatus.Succeeded, Finish(bound, wald, nuts).Status);
        Assert.Equal(RunStatus.Partial, Finish(bound, wald).Status);
        Assert.Equal(RunStatus.Partial, Finish(bound, nuts, MethodOutcome.Canceled(bound, Wald)).Status);
        Assert.Equal(RunStatus.Unsuccessful, Finish(bound, MethodOutcome.Blocked(bound, Nuts, "r"), MethodOutcome.Failed(bound, Wald, "r")).Status);
    }

    [Fact]
    public void OnlyAMethodThatStartedHasStreams()
    {
        var bound = Bind(Original);
        var streams = new PhiloxStreamRange(4101, RandomStreamOperation.BayesianFit, 4);
        Assert.Equal(streams, Record(MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()])));
        Assert.Equal(streams, Record(MethodOutcome.Failed(bound, Nuts, "r")));
        Assert.Equal(streams, Record(MethodOutcome.Canceled(bound, Nuts)));
        Assert.Null(Record(MethodOutcome.Blocked(bound, Nuts, "r")));
        Assert.Null(Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()])).Outcomes[0].Streams);

        PhiloxStreamRange? Record(MethodOutcome outcome)
        {
            var recorded = Finish(bound, outcome).Outcomes[1];
            Assert.Equal(outcome.Streams, recorded.Streams);
            return recorded.Streams;
        }
    }

    [Fact]
    public void ARunRefusesAnOutcomeThatIsNotItsOwn()
    {
        var bound = Bind(Original);
        var run = bound.StartRun();
        run.Record(MethodOutcome.Failed(bound, Wald, "first"));
        Assert.Throws<ArgumentException>("outcome", () => run.Record(MethodOutcome.Failed(bound, Wald, "second")));
        Assert.Throws<ArgumentException>("outcome", () => run.Record(MethodOutcome.Failed(Bind(Replication), Nuts, "r")));
        Assert.Throws<ArgumentException>("outcome", () => run.Record(MethodOutcome.Failed(Bind(Original), Nuts, "r")));
        Assert.Throws<ArgumentNullException>("outcome", () => run.Record(null!));

        // What it refused left nothing behind.
        var record = run.Finish();
        Assert.Equal(("first", MethodStatus.NotAttempted), (record.Outcomes[0].Reason, record.Outcomes[1].Status));

        // An outcome from a record is no longer about the rows of a study.
        Assert.Throws<ArgumentException>("outcome", () => bound.StartRun().Record(record.Outcomes[0]));
    }

    [Fact]
    public void ARunIsUsedOnce()
    {
        var bound = Bind(Original);
        var run = bound.StartRun();
        _ = run.Finish();
        Assert.Throws<InvalidOperationException>(run.Finish);
        Assert.Throws<InvalidOperationException>(() => run.Record(MethodOutcome.Canceled(bound, Wald)));

        // The same binding can start another run.
        Assert.Equal(RunStatus.Unsuccessful, bound.StartRun().Finish().Status);
    }

    [Fact]
    public void ARunNeedsAPlanWithAMethod()
    {
        var bound = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).Bind(Data(Original), RunRequest.Original(1));
        Assert.Throws<InvalidOperationException>(bound.StartRun);
    }

    [Fact]
    public void AnOutcomeHasOneEstimateForEachEstimandOfItsMethod()
    {
        var other = Estimand.LogOddsRatio("C-A-at-12", At(12, "C"), At(12, "A"));
        var plan = Plan().WithEstimand(other).WithMethod(MethodSpec.Create("both", "k", 1, other.Id, Effect));
        var bound = plan.Bind(Data(Original), OriginalRequest);
        var outcome = MethodOutcome.Succeeded(bound, "both", [WaldEffect(), WaldEffect(other.Id)]);
        Assert.Equal([other.Id, Effect], outcome.Effects.Select(effect => effect.EstimandId));

        Assert.Throws<ArgumentException>("effects", () => MethodOutcome.Succeeded(bound, "both", [WaldEffect()]));
        Assert.Throws<ArgumentException>("effects", () => MethodOutcome.Succeeded(bound, "both", [WaldEffect(), WaldEffect()]));
        Assert.Throws<ArgumentException>("effects", () => MethodOutcome.Succeeded(bound, Wald, []));
        Assert.Throws<ArgumentException>("effects", () => MethodOutcome.Succeeded(bound, Wald, [WaldEffect(), WaldEffect(other.Id)]));
        Assert.Throws<ArgumentNullException>("effects", () => MethodOutcome.Succeeded(bound, Wald, [null!]));
        Assert.Throws<ArgumentNullException>("effects", () => MethodOutcome.Succeeded(bound, Wald, null!));
        Assert.Throws<ArgumentException>("methodId", () => MethodOutcome.Succeeded(bound, "x", [WaldEffect()]));
        Assert.Throws<ArgumentException>("methodId", () => MethodOutcome.Canceled(bound, "x"));
        Assert.Throws<ArgumentException>("reason", () => MethodOutcome.Failed(bound, Wald, " "));
        Assert.Throws<ArgumentException>("reason", () => MethodOutcome.Blocked(bound, Wald, "\ud800"));
        Assert.Throws<ArgumentNullException>("bound", () => MethodOutcome.Canceled(null!, Wald));
    }

    [Fact]
    public void AnExceptionHasNoControlCharacters()
    {
        // Someone else can write the plan. A program can print the message of an exception to a terminal.
        const string Name = "wald\u001b[2J";
        var plan = PlanDifferenceTests.Change(("\"id\": \"wald\"", "\"id\": \"wald\\u001b[2J\""));
        var bound = plan.Bind(Data(Original), OriginalRequest);
        Check(() => MethodOutcome.Succeeded(bound, Name, []));
        Check(() => plan.WithMethod(plan.Methods[0]));
        var run = bound.StartRun();
        run.Record(MethodOutcome.Failed(bound, Name, "r"));
        Check(() => run.Record(MethodOutcome.Failed(bound, Name, "r")));
        var record = run.Finish();
        Check(() => record.Effect(Name, "other"));
        Check(() => record.Effect(Name, Effect));

        static void Check(Action call)
        {
            var message = Assert.ThrowsAny<Exception>(call).Message;
            Assert.Contains("'wald\\u001B[2J'", message, StringComparison.Ordinal);
            Assert.DoesNotContain(message, char.IsControl);
        }
    }

    [Fact]
    public void AReasonHasNoControlCharacters()
    {
        var bound = Bind(Original);
        Assert.Equal("one\\u000D\\u000Atwo\\u001B[31m", MethodOutcome.Failed(bound, Wald, "one\r\ntwo\u001b[31m").Reason);
        Assert.Equal("a\\u0007", Finish(bound, MethodOutcome.Blocked(bound, Nuts, "a\a")).Outcomes[1].Reason);
        Assert.Null(MethodOutcome.Canceled(bound, Wald).Reason);
    }

    [Fact]
    public void AnEstimateNeedsFiniteNumbersInOrder()
    {
        Assert.Throws<ArgumentOutOfRangeException>("estimate", () => Create(estimate: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("lower", () => Create(lower: double.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => Create(upper: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Create(level: 1));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Create(level: 0));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Create(level: double.NaN));
        Assert.Throws<ArgumentException>("lower", () => Create(lower: 3));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => Create(kind: (EstimateKind)9));
        Assert.Throws<ArgumentException>("estimandId", () => Create(id: ""));

        // The mean of a very skewed distribution can lie outside the interval between two of its quantiles.
        Assert.Equal(5, Create(estimate: 5).Estimate);
        Assert.Equal(2, Create(lower: 2).Lower);

        static ReportedEffect Create(string id = "e", EstimateKind kind = EstimateKind.PosteriorMean, double estimate = 1, double level = 0.95,
            double lower = 0, double upper = 2) => ReportedEffect.Create(id, kind, estimate, level, lower, upper);
    }

    [Fact]
    public void TheFingerprintsMatchAnotherProgram()
    {
        var (original, replication) = (Finish(Bind(Original)), Finish(Bind(Replication)));
        Assert.Equal((OriginalRows, OriginalCells), (original.RowFingerprint, original.ObservedCellFingerprint));
        Assert.Equal((ReplicationRows, ReplicationCells), (replication.RowFingerprint, replication.ObservedCellFingerprint));
    }

    [Fact]
    public void ACopyWithNewKeysAndOrderHasTheSameObservedCells()
    {
        var copy = Original.Reverse().Select((cell, row) => cell with { Id = $"x{row}" }).ToArray();
        var record = Finish(Plan().Bind(Data(copy, "another study"), OriginalRequest));
        Assert.Equal(OriginalCells, record.ObservedCellFingerprint);
        Assert.NotEqual(OriginalRows, record.RowFingerprint);

        // Either change alone also changes the rows.
        Assert.NotEqual(OriginalRows, Finish(Bind([.. Original.Reverse()])).RowFingerprint);
        Assert.NotEqual(OriginalRows, Finish(Bind([.. Original.Select(cell => cell with { Id = cell.Id + "x" })])).RowFingerprint);
    }

    [Fact]
    public void OneOtherCountChangesBothFingerprints()
    {
        var cells = Original;
        cells[4] = cells[4] with { Successes = 6 };
        var record = Finish(Bind(cells));
        Assert.NotEqual(OriginalRows, record.RowFingerprint);
        Assert.NotEqual(OriginalCells, record.ObservedCellFingerprint);
    }

    [Fact]
    public void AColumnThatThePlanIgnoresDoesNotChangeTheFingerprints()
    {
        var frame = Frame(Original);
        frame.Add(Series.Create(Enumerable.Range(0, 9).ToArray(), name: "other"));
        var record = Finish(Plan().Bind(StudyData.FromFrame("s", "v2", frame).WithUnit("age", "year"), OriginalRequest));
        Assert.Equal((OriginalRows, OriginalCells), (record.RowFingerprint, record.ObservedCellFingerprint));
    }

    [Fact]
    public void ZeroHasOneFingerprint()
    {
        Assert.Equal(With(0.0), With(-0.0));
        Assert.NotEqual(With(0.0), With(double.Epsilon));

        static (string, string?) With(double age)
        {
            var record = Finish(Plan(effect: Estimand.LogOddsRatio(Effect, At(age, "B"), At(age, "A")).AllowExtrapolation()).Bind(
                Data([.. Original.Select(cell => cell with { Age = cell.Age == 8 ? age : cell.Age })]), Request(1, [age, 10, 12], 10)));
            return (record.RowFingerprint, record.ObservedCellFingerprint);
        }
    }

    [Fact]
    public void ARowFingerprintKeepsEveryDigit()
    {
        // A double rounds both numbers of each pair to one value.
        Assert.NotEqual(RowsWith(1m), RowsWith(1.0000000000000001m));
        Assert.NotEqual(RowsWith(9007199254740992), RowsWith(9007199254740993));
        Assert.NotEqual(RowsWith<NaInt<long>>(9007199254740992), RowsWith<NaInt<long>>(9007199254740993));
        Assert.NotEqual(RowsWith(ulong.MaxValue), RowsWith(ulong.MaxValue - 1));

        // These numbers are equal.
        Assert.Equal(RowsWith(1m), RowsWith(1.000m));
        Assert.Equal(RowsWith(100m), RowsWith(100.0m));
        Assert.Equal(RowsWith(0m), RowsWith(-0.0m));

    }

    private static string RowsWith<T>(T first) where T : struct, INumberBase<T>
    {
        var plan = AnalysisPlan.Create("p", Modeling.Formula.Binomial("successes", "trials").On(Modeling.Formula.Intercept +
            Modeling.Formula.Continuous<T>("x"))).WithUnit("x", "1").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio(Effect, Profile.Empty.With("x", T.One), Profile.Empty.With("x", T.Zero)).AllowExtrapolation())
            .WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        var frame = Frame(Original);
        frame.Add(Series.Create([first, .. Enumerable.Range(2, 8).Select(T.CreateChecked)], name: "x"));
        return Finish(plan.Bind(StudyData.FromFrame("s", "v1", frame).WithUnit("x", "1"), RunRequest.Original(1))).RowFingerprint;
    }

    [Fact]
    public void TheDigitsOfADecimalMatchAnotherProgram() =>
        Assert.Equal("rows-v1:2cf85a4d6761d06e798bbd78f0208771ee379074c4880b2b3df72804041a404d", RowsWith(1.00000000000000010m));

    [Fact]
    public void AKeyWithHalfACharacterHasItsOwnFingerprint()
    {
        // An encoder would replace both halves with the same character.
        Assert.NotEqual(With("\ud800"), With("\ud801"));

        // A key can span several buffers. Both its first and last code units count.
        var middle = new string('x', 1024);
        var first = With("\ud800" + middle + "\ud800");
        Assert.NotEqual(first, With("\ud801" + middle + "\ud800"));
        Assert.NotEqual(first, With("\ud800" + middle + "\ud801"));

        static string With(string key)
        {
            var cells = Original;
            cells[0] = cells[0] with { Id = key };
            return Finish(Bind(cells)).RowFingerprint;
        }
    }

    [Fact]
    public void APlanWithoutAGridHasNoObservedCells()
    {
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        var record = Finish(plan.Bind(Data(Original), RunRequest.Original(1)));

        // The rows and the columns are the same, so their hash is too.
        Assert.Equal((OriginalRows, null), (record.RowFingerprint, record.ObservedCellFingerprint));
    }

    [Fact]
    public void ARecordKeepsTheNotesOfTheStudy()
    {
        var bound = Plan(Center.Mean).Bind(Data(Original), OriginalRequest);
        var note = Assert.Single(Finish(bound).Notes);
        Assert.Equal((RunIssueCode.TransformLearned, "age"), (note.Code, note.Column));
    }

    internal static BoundAnalysis Bind(Cell[] cells) =>
        Plan().Bind(Data(cells), cells[0].Trials == 10 ? OriginalRequest : ReplicationRequest);

    internal static RunRecord Finish(BoundAnalysis bound, params MethodOutcome[] outcomes) => Finish(bound, RunEnvironment.Current, outcomes);

    internal static RunRecord Finish(BoundAnalysis bound, RunEnvironment environment, MethodOutcome[] outcomes)
    {
        var run = bound.StartRun();
        foreach (var outcome in outcomes)
        {
            run.Record(outcome);
        }

        return run.Finish(environment);
    }

    // The rounded values for the original study in docs/statistical-replication.md.
    internal static ReportedEffect WaldEffect(string id = Effect) => ReportedEffect.Create(id, EstimateKind.MaximumLikelihood, 1.239, 0.95,
        -0.452, 2.930, MethodValues.Empty.With("standardError", 0.863));

    internal static ReportedEffect NutsEffect() =>
        ReportedEffect.Create(Effect, EstimateKind.PosteriorMean, 0.917, 0.95, -0.604, 2.488, MethodValues.Empty.With("probabilityAboveZero", 0.880));
}
