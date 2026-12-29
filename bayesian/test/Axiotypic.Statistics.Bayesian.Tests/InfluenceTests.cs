// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class InfluenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Settings => new(7150) { Chains = 2, Warmup = 100, Draws = 100 };
    private static SamplingCheckOptions Limits => new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);
    private static ObservationTarget Observations => new("y", ["a", "b", "c", "d"], "measurement", "common mean");
    private static InfluenceTarget Mean => new(Observations, "mu", "mean measurement");

    [Fact]
    public void KeysDetermineTrainingRowsAndStreamsEvenForTiedResponses()
    {
        var (model, full, terms) = Example();
        var score = terms.Loo(Token);
        var parallel = score.Influence(full, Mean, ["c", "a"], Settings, model.LeaveOut,
            workers: 2, checks: Limits, cancellationToken: Token);
        var serial = score.Influence(full, Mean, ["a", "c"], Settings, model.LeaveOut,
            checks: Limits, cancellationToken: Token);
        Assert.True(parallel.IsComplete);
        Assert.Same(score, parallel.Original);
        Assert.Equal("mean measurement", parallel.Target.Scale);
        Assert.Equal(full["mu"].Summary(0, 0.9, Token).Mean, parallel.Full.Mean);
        Assert.Equal(["c", "a"], parallel.Rows.Select(row => row.RowKey));
        Assert.Equal([7152UL, 7150], parallel.Rows.Select(row => row.Attempt.Options.Seed));
        foreach (var row in parallel.Rows)
        {
            Assert.Equal(RefitStatus.Succeeded, row.Attempt.Status);
            Assert.True(row.Attempt.Check!.Passed);
            Assert.Null(row.Attempt.Elpd);
            Assert.Equal(row.Omitted!.Mean - parallel.Full.Mean, row.Change);
            Assert.Equal(row.Change, serial.Rows.Single(r => r.RowKey == row.RowKey).Change);
        }

        var first = parallel.Rows[0];
        Assert.Equal(score.Pointwise[2], first.Attempt.Original);
        var manual = new Model();
        var mu = manual.Parameter("mu", new Normal(0, 1));
        manual.Observe("y", new Normal(mu, 1), [1.0, 1, 3]);
        var replay = manual.Sample(first.Attempt.Options, cancellationToken: Token);
        Assert.Equal(replay["mu"].Summary(0, 0.9, Token).Mean, first.Omitted!.Mean);
    }

    [Fact]
    public void SwapsUnknownKeysAndUnrelatedPosteriorsFailBeforeScheduling()
    {
        var (model, full, terms) = Example();
        var score = terms.Loo(Token);
        var calls = 0;
        RefitModel Build(RefitSplit split)
        {
            calls++;
            return model.LeaveOut(split);
        }

        void Run(InfluenceTarget target, string[] keys, Posterior? source = null) =>
            score.Influence(source ?? full, target, keys, Settings, Build, checks: Limits, cancellationToken: Token);

        // The first two outcomes are both 1. Their identities still matter.
        var swapped = new ObservationTarget("y", ["b", "a", "c", "d"], "measurement", "common mean");
        Assert.Throws<ArgumentException>(() => Run(new InfluenceTarget(swapped, "mu", "measurement"), ["a"]));
        Assert.Throws<ArgumentException>("requiredPopulations", () => new InfluenceTarget(Observations, "mu", "measurement",
            new PredictionGroups(["b", "a", "c", "d"], ["A", "B", "B", "A"])));
        Assert.Throws<ArgumentException>(() => Run(Mean, ["a", "missing"]));
        Assert.Throws<ArgumentException>(() => Run(Mean, ["a", "a"]));
        Assert.Throws<ArgumentException>(() => Run(Mean, []));
        Assert.Throws<ArgumentException>(() => Run(Mean, ["a"], model.Sample(full.Options, cancellationToken: Token)));
        var missing = Assert.Throws<ArgumentException>(() => Run(new InfluenceTarget(Observations, "unknown", "units"), ["a"]));
        Assert.Contains("unknown", missing.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => terms.ByGroup([1, 1, 2, 2]).Loo(Token)
            .Influence(full, Mean, ["a"], Settings, Build, checks: Limits, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => score.WithExactRefits(new Dictionary<int, double> { [0] = -2 })
            .Influence(full, Mean, ["a"], Settings, Build, checks: Limits, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => score.Influence(full, Mean, ["a"], Settings, Build,
            checks: new SamplingCheckOptions(minEssPerChain: 10000), cancellationToken: Token));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void ARequiredPopulationMustSurviveEvenWhenThePriorStillDefinesAParameter()
    {
        var (model, full, terms) = Example();
        var populations = new PredictionGroups(["a", "b", "c", "d"], ["A", "B", "B", "B"]);
        var target = new InfluenceTarget(Observations, "mu", "mean measurement", populations);
        var built = new List<int>();
        var report = terms.Loo(Token).Influence(full, target, ["a", "b"], Settings, split =>
        {
            built.Add(split.Original.Unit);
            return model.LeaveOut(split);
        }, checks: Limits, cancellationToken: Token);
        Assert.Equal([1], built);
        Assert.False(report.IsComplete);
        Assert.Contains("population 'A'", report.Rows[0].Attempt.Failure!.Message, StringComparison.Ordinal);
        Assert.Null(report.Rows[0].Attempt.Check);
        Assert.Null(report.Rows[0].Change);
        Assert.NotNull(report.Rows[1].Change);
    }

    [Fact]
    public void AChangedOrMissingQuantityAndFailedSamplingCannotSupplyAnEstimate()
    {
        var (original, full, terms) = Example();
        var score = terms.Loo(Token);
        var report = score.Influence(full, Mean, ["a", "b", "c"], Settings, split =>
        {
            var model = new Model();
            var mu = model.Parameter("other", new Normal(0, 1));
            if (split.Original.Unit == 1)
            {
                model.Deterministic("mu", 2 * mu);
            }
            else if (split.Original.Unit == 2)
            {
                model.Deterministic("mu", Functions.Concat(mu, 2 * mu));
            }

            var law = new Normal(mu, 1);
            return split.Prepare(model, law, law);
        }, checks: Limits, cancellationToken: Token);
        Assert.Contains("no quantity", report.Rows[0].Attempt.Failure!.Message, StringComparison.Ordinal);
        Assert.Contains("calculation", report.Rows[1].Attempt.Failure!.Message, StringComparison.Ordinal);
        Assert.Contains("scalar", report.Rows[2].Attempt.Failure!.Message, StringComparison.Ordinal);
        Assert.All(report.Rows, row =>
        {
            Assert.True(row.Attempt.Check!.Passed);
            Assert.Equal(RefitStatus.Failed, row.Attempt.Status);
            Assert.Null(row.Attempt.Elpd);
            Assert.Null(row.Omitted);
            Assert.Null(row.Change);
        });
        var failed = score.Influence(full, Mean, ["a"], Settings with { Draws = 2 }, original.LeaveOut,
            checks: Limits, cancellationToken: Token);
        Assert.Equal(RefitStatus.CheckFailed, failed.Rows[0].Attempt.Status);
        Assert.NotEmpty(failed.Rows[0].Attempt.Check!.Unavailable);
        Assert.Null(failed.Rows[0].Change);
    }

    [Fact]
    public void CancellationAndFailurePreserveFullEstimateAndEverySelectedKey()
    {
        var (model, full, terms) = Example();
        var score = terms.Loo(Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var calls = 0;
        var report = score.Influence(full, Mean, ["b", "c", "a", "d"], Settings, split =>
        {
            calls++;
            return split.Original.Unit == 2 ? throw new InvalidOperationException("training failed") : model.LeaveOut(split);
        }, checks: Limits, progress: item =>
        {
            if (item is { Unit: 0, Status: RefitStatus.Estimating })
            {
                stop.Cancel();
            }
        }, cancellationToken: stop.Token);
        Assert.Equal(3, calls);
        Assert.False(report.IsComplete);
        Assert.Equal(full["mu"].Summary(0, 0.9, Token).Mean, report.Full.Mean);
        Assert.Equal(["b", "c", "a", "d"], report.Rows.Select(row => row.RowKey));
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Failed, RefitStatus.Canceled, RefitStatus.NotStarted],
            report.Rows.Select(row => row.Attempt.Status));
        Assert.NotNull(report.Rows[0].Change);
        Assert.Equal("training failed", report.Rows[1].Attempt.Failure!.Message);
        Assert.True(report.Rows[2].Attempt.Check!.Passed);
        Assert.All(report.Rows.Skip(1), row =>
        {
            Assert.Null(row.Omitted);
            Assert.Null(row.Change);
            Assert.Null(row.Attempt.Elpd);
            Assert.Equal(score.Pointwise[row.Attempt.Original.Unit], row.Attempt.Original);
        });

        var canceled = score.Influence(full, Mean, ["a", "b"], Settings, model.LeaveOut, checks: Limits,
            cancellationToken: stop.Token);
        Assert.Equal(report.Full.Mean, canceled.Full.Mean);
        Assert.All(canceled.Rows, row => Assert.Equal(RefitStatus.NotStarted, row.Attempt.Status));
    }

    private static (Model Model, Posterior Fit, PointwiseLogLikelihood Terms) Example()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [1.0, 1, 2, 3]);
        model.IdentifyObservations(Observations);
        var fit = model.Sample(Settings with { Seed = 71 }, cancellationToken: Token);
        return (model, fit, model.LogLikelihood(fit, "y", Token));
    }
}
