// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

public sealed class PowerCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneAndFourWorkersGiveTheSameDecisionsAndInterval()
    {
        var plan = PowerPlan.Create("short");
        var serial = Experiment.Run(plan, 1, Experiment.Analysis, Token);
        var parallel = Experiment.Run(plan, 4, Experiment.Analysis, Token);
        Assert.Equal(6, serial.Summary.Completed);
        Assert.Equal(serial.Results, parallel.Results);
        Assert.Equal(serial.Summary, parallel.Summary);
        serial.Validate(plan);
        parallel.Validate(plan);
        Assert.All(plan.Jobs, job => Assert.Equal(1, plan.Design.Sampler.Options(job).MaxDegreeOfParallelism));
    }

    [Fact]
    public void TheRetryUsesTheOriginalDataButCannotResolveTheRate()
    {
        var plan = PowerPlan.Create("interrupt");
        var record = Experiment.Run(plan, 1, Experiment.Analysis, Token);
        var rows = record.Results;
        Assert.Equal([StudyStatus.Completed, StudyStatus.Failed, StudyStatus.Completed, StudyStatus.Canceled,
            StudyStatus.NotStarted, StudyStatus.NotStarted, StudyStatus.Completed], rows.Select(row => row.Status));
        Assert.Equal("Injected fit failure", rows[1].Reason);
        Assert.All(rows.Where(row => row.Status != StudyStatus.Completed), row => Assert.Null(row.Probability));
        var retry = rows[^1];
        Assert.Equal(1, retry.Job.Attempt);
        Assert.Equal(rows[1].Job.Study, retry.Job.Study);
        Assert.NotEqual(rows[1].Job.FitSeed, retry.Job.FitSeed);

        var random = PhiloxStreams.Create(726000, RandomStreamOperation.NumericsStudySimulation, 63, 1);
        Assert.Equal(rows[1].Job.FitSeed, random.NextUInt64());
        var data = plan.Design.Generate(random);
        var model = Experiment.Analysis(data, Math.Sqrt(2.0 / 63), 0.5);
        var fit = model.Sample(plan.Design.Sampler.Options(retry.Job), cancellationToken: Token);
        Assert.Equal(fit["gain"].Probability(value => value > 0), retry.Probability);

        var summary = record.Summary;
        Assert.Equal((6, 2), (summary.Scheduled, summary.Completed));
        Assert.Null(summary.Rate);
        var claims = rows.Take(6).Count(row => row.Probability > 0.975);
        Assert.Equal(claims / 6.0, summary.Lowest);
        Assert.Equal((claims + 4) / 6.0, summary.Highest);
        Assert.Equal(ProportionInterval.Wilson(claims, 6).Lower, summary.Lower);
        Assert.Equal(ProportionInterval.Wilson(claims + 4, 6).Upper, summary.Upper);
        record.Validate(plan);
    }

    [Fact]
    public void TwoAndFourChainsCannotShareASeedEvenOnARetry()
    {
        var plan = PowerPlan.Create("interrupt");
        plan.Jobs[^1] = plan.Jobs[^1] with { FitSeed = plan.Jobs[0].FitSeed, Chains = 2 };
        var calls = 0;
        var error = Assert.Throws<InvalidDataException>(() => Experiment.Run(plan, 1, (_, _, _) =>
        {
            calls++;
            return new Model();
        }, Token));
        Assert.Equal(0, calls);
        Assert.Contains("Overlapping", error.Message, StringComparison.Ordinal);

        // Write the damaged plan directly. Loading must reject it before it even opens the results.
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(plan, PowerCheckJson.Default.PowerPlan);
            File.WriteAllBytes(Path.Combine(folder.FullName, "plan.json"), json);
            var load = Assert.Throws<InvalidDataException>(() => StudyFiles.Read(folder.FullName));
            Assert.Equal(error.Message, load.Message);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void AnIncompleteRecordCannotGainAnAnswerOrLoseAnAttempt()
    {
        var plan = PowerPlan.Create("interrupt");
        var record = Experiment.Run(plan, 1, Experiment.Analysis, Token);
        var rows = record.Results;
        Reject(record with { Results = rows[..^1] });
        Reject(record with { Results = [rows[1], rows[0], .. rows[2..]] });
        Reject(record with { Results = [rows[0], rows[1] with { Reason = null }, .. rows[2..]] });
        Reject(record with { Results = [rows[0], rows[1] with { Probability = 1 }, .. rows[2..]] });
        Reject(record with { Summary = record.Summary with { Rate = 1 } });
        Reject(record with { Summary = record.Summary with { Upper = 0 } });
        var changed = plan with { Design = plan.Design with { Threshold = 0.95 } };
        Assert.Throws<InvalidDataException>(changed.Validate);

        void Reject(PowerRecord damaged) => Assert.Throws<InvalidDataException>(() => damaged.Validate(plan));
    }
}
