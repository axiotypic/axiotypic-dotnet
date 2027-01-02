// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

public sealed class PowerCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneAndFourWorkersGiveTheSameDecisionsAndInterval()
    {
        var plan = PowerPlan.Create("short");
        var one = Run(plan with { Workers = 1 }, Experiment.Analysis);
        var four = Run(plan, Experiment.Analysis);
        Assert.Equal(1, Experiment.Check(one).Workers);
        Assert.Equal(4, Experiment.Check(four).Workers);
        var serial = Assert.Single(one.Reports);
        var parallel = Assert.Single(four.Reports);
        Assert.Equal(6, serial.Completed);
        Assert.Equal(serial.Outcomes.Select(row => (row.Study, row.Result["probability"])),
            parallel.Outcomes.Select(row => (row.Study, row.Result["probability"])));
        Assert.Equal(serial.GetRate(result => result["probability"] > 0.975), parallel.GetRate(result => result["probability"] > 0.975));
        Assert.Equal(1, PowerPlan.Sampler(726000).MaxDegreeOfParallelism);
    }

    [Fact]
    public void TheRetryUsesTheOriginalDataButCannotResolveTheRate()
    {
        var plan = PowerPlan.Create("interrupt");
        var saved = Run(plan, Experiment.Analysis);
        Assert.Equal(plan, Experiment.Check(saved));
        var primary = saved.Reports[0];
        Assert.Equal([StudyStatus.Completed, StudyStatus.Failed, StudyStatus.Completed, StudyStatus.Canceled,
            StudyStatus.NotStarted, StudyStatus.NotStarted], primary.Outcomes.Select(row => row.Status));
        var retry = Assert.Single(saved.Reports[1].Outcomes);
        var original = primary.Outcomes[1];
        Assert.NotEqual(original.Study.AnalysisSeed, retry.Study.AnalysisSeed);

        var random = PhiloxStreams.Create(726000, RandomStreamOperation.NumericsStudySimulation, 63, 1);
        Assert.Equal(original.Study.AnalysisSeed, random.NextUInt64());
        var model = Experiment.Analysis(PowerPlan.Generate(random), Math.Sqrt(2.0 / 63), 0.5);
        var fit = model.Sample(PowerPlan.Sampler(retry.Study.AnalysisSeed), cancellationToken: Token);
        Assert.Equal(fit["gain"].Probability(value => value > 0), retry.Result["probability"]);

        var rate = primary.GetRate(result => result["probability"] > 0.975);
        Assert.Equal((6, 2, 4), (primary.Scheduled, rate.Met, rate.Missing));
        Assert.True(double.IsNaN(rate.Rate));
        Assert.Equal(2.0 / 6, rate.LowestRate);
        Assert.Equal(1, rate.HighestRate);
        Assert.Equal(ProportionInterval.Wilson(2, 6).Lower, rate.Lower);
        Assert.Equal(ProportionInterval.Wilson(6, 6).Upper, rate.Upper);
    }

    [Fact]
    public void AFailedRetrySurvivesAlongsideEveryOriginalAttempt()
    {
        var calls = 0;
        var saved = Run(PowerPlan.Create("interrupt"), (difference, noise, prior) =>
            ++calls == 4 ? throw new NotSupportedException("") : Experiment.Analysis(difference, noise, prior));
        _ = Experiment.Check(saved);
        var primary = saved.Reports[0];
        Assert.Equal((6, 2, 1, 1, 2), (primary.Scheduled, primary.Completed, primary.Failed, primary.Canceled, primary.NotStarted));
        var retry = Assert.Single(saved.Reports[1].Outcomes);
        Assert.Equal(StudyStatus.Failed, retry.Status);
        Assert.Equal(nameof(NotSupportedException), Assert.IsType<SavedStudyException>(retry.Failure).TypeName);
    }

    [Fact]
    public void FailureMessagesCannotMakeAStudyUnreadable()
    {
        var message = new string('x', 2000);
        var saved = Run(PowerPlan.Create("run"), (_, _, _) => throw new InvalidOperationException(message));
        _ = Experiment.Check(saved);
        var report = Assert.Single(saved.Reports);
        Assert.Equal(4000, report.Failed);
        var failure = Assert.IsType<SavedStudyException>(report.Outcomes[0].Failure);
        Assert.Equal(nameof(InvalidOperationException), failure.TypeName);
        Assert.DoesNotContain(message, failure.Message, StringComparison.Ordinal);
        Assert.Equal(4000, report.GetRate(_ => true).Missing);
    }

    [Fact]
    public void UserCancellationLeavesEveryAttemptUnstarted()
    {
        var plan = PowerPlan.Create("interrupt");
        using var file = new MemoryStream();
        Experiment.Run(file, plan, Experiment.Analysis, new CancellationToken(canceled: true));
        file.Position = 0;
        var saved = StudySimulation.Load(file);
        Assert.Equal(plan, Experiment.Check(saved));
        Assert.Equal([6, 1], saved.Reports.Select(report => report.NotStarted));
    }

    [Fact]
    public void ReusingTheFirstFitSeedOnARetryStopsTheRunBeforeFitting()
    {
        var plan = PowerPlan.Create("interrupt") with { RetrySeed = PowerPlan.Seed };
        var calls = 0;
        var error = Assert.Throws<InvalidDataException>(() => Run(plan, (_, _, _) =>
        {
            calls++;
            return new Model();
        }));
        Assert.Equal(0, calls);
        Assert.Contains("Overlapping", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectAChangedDecisionRuleMissingRetryOrInvalidProbability()
    {
        var saved = Run(PowerPlan.Create("interrupt"), Experiment.Analysis);
        var settings = new Dictionary<string, string>(saved.Settings) { ["claim"] = "Always claim" };
        Reject(saved.Reports, settings, result => result["probability"]);
        Reject([saved.Reports[0]], saved.Settings, result => result["probability"]);
        Reject([saved.Reports[1], saved.Reports[0]], saved.Settings, result => result["probability"]);
        Reject(saved.Reports, saved.Settings, _ => 1.1);

        static void Reject(IReadOnlyList<StudySimulationReport<SavedStudyResult>> reports,
            IReadOnlyDictionary<string, string> settings, Func<SavedStudyResult, double> probability)
        {
            using var file = new MemoryStream();
            StudySimulation.Save(file, reports, [new("probability", probability)], settings);
            file.Position = 0;
            var changed = StudySimulation.Load(file);
            Assert.Throws<InvalidDataException>(() => Experiment.Check(changed));
        }
    }

    private static SavedStudies Run(PowerPlan plan, Func<double, double, double, Model> analysis)
    {
        using var file = new MemoryStream();
        Experiment.Run(file, plan, analysis, Token);
        file.Position = 0;
        return StudySimulation.Load(file);
    }
}
