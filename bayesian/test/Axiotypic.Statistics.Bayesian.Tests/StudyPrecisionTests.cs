// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Bayesian.ReplicationFixture;
using static Axiotypic.Statistics.Bayesian.StudyPrecisionFixture;

namespace Axiotypic.Statistics.Bayesian;

public sealed class StudyPrecisionTests
{
    private static StudyPrecisionPlan Settings(double tail = 0.025) => new(ContrastId, 4, 100, 64, tail, 0.01, 0.05);

    [Fact]
    public void EveryPairContributesIncludingZeroButTwoDrawsGiveNoError()
    {
        var a = Variable([[0, 2]]);
        var b = Variable([[0, 10]]);
        var change = ProductPrecision.Calculate(a, b, Settings());

        // The four differences in order are -2, 0, 8, 10. Index matching would miss both extremes.
        Assert.Equal(4, change.Effect!.Estimate);
        Assert.Equal(0.5, change.Positive.Estimate);
        Assert.Equal(-1.85, change.Lower.Estimate, 1e-12);
        Assert.Equal(9.85, change.Upper.Estimate, 1e-12);
        Assert.Equal(PrecisionFailure.InsufficientDraws, change.Lower.Failure);
        Assert.False(change.MeetsTolerances);
        Assert.False(change.Effect.Details.TryGetNumber("positiveMcse", out _));
        Assert.True(change.Effect.Details.TryGetText("positiveFailure", out var reason));
        Assert.Equal("InsufficientDraws", reason);
    }

    [Fact]
    public void RepeatedValuesAndUnequalSizesMatchTheSortedDifferences()
    {
        const uint seed = 496;
        Check("Repeats in one set", [7, -3, 0, 7, 4, -2], [4, 0, -3, 8, -10, 1, 10]);
        Check("Equal values", [1, 1, 1], [1, 1]);
        Check("Fractions", [0.1, -1e-15, -2.4], [-5, -5, 0, -7]);

        // Whole numbers from a short range, so that many pairs give the same difference.
        var rng = new Philox(seed);
        for (var i = 0; i < 200; i++)
        {
            Check($"Random pair {i} of seed {seed}", Whole(1 + (i % 13)), Whole(1 + (i % 17)));
        }

        Check($"Large pair of seed {seed}", Whole(300), Whole(500));

        double[] Whole(int count) =>
            [.. Enumerable.Range(0, count).Select(_ => Math.Round(2 * NormalDistribution.Standard.Sample(rng)))];

        // The library does not sort the differences.
        static void Check(string name, double[] original, double[] replication)
        {
            double[] differences = [.. (from x in original from y in replication select y - x).Order()];
            foreach (var tail in new[] { 0.025, 0.25, 0.4 })
            {
                try
                {
                    var change = ProductPrecision.Measure(Variable([original]), Variable([replication]), 0, tail);
                    Assert.Equal(differences.Average(), change.Mean, 1e-12);
                    Assert.Equal(differences.Count(x => x > 0) / (double)differences.Length, change.Positive.Value);
                    Assert.Equal(Stats.Quantile<double>(differences, tail), change.Lower.Value, 1e-12);
                    Assert.Equal(Stats.Quantile<double>(differences, 1 - tail), change.Upper.Value, 1e-12);
                }
                catch
                {
                    TestContext.Current.TestOutputHelper?.WriteLine($"{name} failed at a tail of {tail}.");
                    throw;
                }
            }
        }
    }

    [Fact]
    public void TheMeanOfTheChangeCanFitEvenWhenTheSumOfDrawsOverflows()
    {
        var large = Math.ScaleB(1, 1023);
        var change = ProductPrecision.Measure(Variable([[0]]), Variable([[large, large]]), 0, 0.25);
        Assert.Equal(large, change.Mean);
    }

    [Fact]
    public void InterpolationUsesTheFiniteEndpointsOfAnOverflowingRange()
    {
        // The two differences are ±2^1023, so their quartiles are ±2^1022.
        var large = Math.ScaleB(1, 1023);
        var change = ProductPrecision.Measure(Variable([[0]]), Variable([[-large, large]]), 0, 0.25);
        Assert.Equal(-large / 2, change.Lower.Value);
        Assert.Equal(large / 2, change.Upper.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-700)]
    [InlineData(700)]
    public void IndependentDeletionsMatchAnEnumeratedProductWithUnequalChainCounts(int exponent)
    {
        var rng = new Philox(724);
        double[][] Chains(int count, int draws) => [.. Enumerable.Range(0, count).Select(_ =>
            Enumerable.Range(0, draws).Select(_ => NormalDistribution.Standard.Sample(rng)).ToArray())];

        var a = Chains(4, 64);
        var b = Chains(3, 80);
        var result = ProductPrecision.Calculate(Scaled(a), Scaled(b), Settings(0.1));
        var reordered = ProductPrecision.Calculate(Scaled(a), Scaled([b[2], b[0], b[1]]), Settings(0.1));
        Check(result.Positive, reordered.Positive, values => values.Count(x => x > 0) / (double)values.Length, 0);
        Check(result.Lower, reordered.Lower, values => Stats.Quantile<double>(values, 0.1), exponent);
        Check(result.Upper, reordered.Upper, values => Stats.Quantile<double>(values, 0.9), exponent);

        // Keep the reference in ordinary units even when the variance in the test overflows or rounds to zero.
        VariableDraws Scaled(double[][] chains) =>
            Variable(Array.ConvertAll(chains, row => Array.ConvertAll(row, x => Math.ScaleB(x, exponent))));

        void Check(StudyError error, StudyError other, Func<double[], double> statistic, int scale)
        {
            double Evaluate(IEnumerable<double[]> first, IEnumerable<double[]> second) =>
                statistic([.. from x in first.SelectMany(c => c) from y in second.SelectMany(c => c) select y - x]);

            var removeA = a.Select(chain => Evaluate(a.Where(c => c != chain), b)).ToArray();
            var removeB = b.Select(chain => Evaluate(a, b.Where(c => c != chain))).ToArray();
            var variance = Contribution(removeA) + Contribution(removeB);
            Assert.Null(error.Failure);
            Assert.Equal(Evaluate(a, b), Math.ScaleB(error.Estimate, -scale), 1e-12);
            Assert.Equal(Math.Sqrt(variance), Math.ScaleB(error.MonteCarloStandardError, -scale), 1e-12);
            Assert.Equal(error.Estimate, other.Estimate);
            Assert.Equal(Math.Sqrt(variance), Math.ScaleB(other.MonteCarloStandardError, -scale), 1e-12);
        }

        static double Contribution(double[] values)
        {
            var average = values.Average();
            return (1 - 1.0 / values.Length) * values.Sum(x => (x - average) * (x - average));
        }
    }

    [Fact]
    public void RareEventsAndUnresolvedTailsCannotMeetEvenAGenerousTolerance()
    {
        var a = Variable([.. Enumerable.Range(0, 4).Select(c => Enumerable.Range(1, 40).Select(i => i + c / 10.0).ToArray())]);
        var b = Variable([.. Enumerable.Range(0, 4).Select(c => Enumerable.Range(50, 40).Select(i => i + c / 10.0).ToArray())]);
        var plan = Settings(0.001) with { ProbabilityTolerance = 1, EndpointTolerance = 1000 };
        foreach (var precision in new[] { StudyPrecision.Measure(a, plan), ProductPrecision.Calculate(a, b, plan) })
        {
            Assert.Equal(1, precision.Positive.Estimate);
            Assert.Equal(PrecisionFailure.InsufficientEvents, precision.Positive.Failure);
            Assert.Equal(PrecisionFailure.UnresolvedQuantile, precision.Lower.Failure);
            Assert.Equal(PrecisionFailure.UnresolvedQuantile, precision.Upper.Failure);
            Assert.False(precision.Positive.MeetsTolerance);
            Assert.False(precision.Lower.MeetsTolerance);
            Assert.False(precision.MeetsTolerances);
            Assert.True(double.IsNaN(precision.Upper.MonteCarloStandardError));
            Assert.Equal("probability", precision.Positive.Unit);
            Assert.Equal("log odds ratio", precision.Upper.Unit);
            Assert.True(precision.Effect!.Details.TryGetText("estimator", out var estimator));
            Assert.Equal(precision.Estimator, estimator);
        }
    }

    [Fact]
    public void ReusedStreamsBlockSamplingAndTheComparison()
    {
        var plan = Plan(100, 64);
        var first = FitStudy(BindStudy(plan, false, OriginalSeed, null));
        var second = FitStudy(BindStudy(plan, true, OriginalSeed, first.Record));
        Assert.Equal(MethodStatus.Blocked, second.Fit.Outcome.Status);
        Assert.Null(second.Fit.Draws);
        Assert.Equal(RunStatus.Partial, second.Record.Status);
        Assert.True(second.Record.MethodSucceeded("wald"));
        var blocked = StudyPrecision.Independent(first.Record, first.Fit.Draws, second.Record, null, Method);
        Assert.Equal(PrecisionFailure.StreamOverlap, blocked.Restriction);
        Assert.Null(blocked.Effect);
        Assert.False(blocked.MeetsTolerances);
    }

    [Fact]
    public void TheRecordedRunsAndTheOrderedUnweightedContrastMustMatch()
    {
        var plan = Plan(100, 64);
        var first = FitStudy(BindStudy(plan, false, OriginalSeed, null));
        var second = FitStudy(BindStudy(plan, true, ReplicationSeed, first.Record));
        var unrelated = FitStudy(BindStudy(plan, false, ReplicationSeed, null));
        var a = first.Fit.Draws!;
        var b = second.Fit.Draws!;
        var weighted = b.Reweight(_ => 0, cancellationToken: TestContext.Current.CancellationToken);
        StudyPrecision Compare(ParameterDraws? other) => StudyPrecision.Independent(first.Record, a, second.Record, other, Method);

        Assert.Null(Compare(b).Restriction);
        Assert.Equal(PrecisionFailure.WeightedDraws, Compare(weighted).Restriction);
        Assert.Equal(PrecisionFailure.DrawMismatch, Compare(null).Restriction);
        Assert.Equal(PrecisionFailure.DrawMismatch, Compare(a).Restriction);
        Assert.Equal(PrecisionFailure.DrawMismatch, Compare(unrelated.Fit.Draws).Restriction);
        var refused = StudyPrecision.Independent(first.Record, a, unrelated.Record, unrelated.Fit.Draws, Method);
        Assert.Equal(PrecisionFailure.StudyMismatch, refused.Restriction);
    }

    [Fact]
    public void UnknownStreamsAndMissingEffectsStayUnavailable()
    {
        var plan = Plan(100, 64).WithMethod(StudyPrecision.Plan("unknown", ContrastId, 0.01, 0.05).WithUnknownStreams());
        var bound = BindStudy(plan, false, OriginalSeed, null);
        var run = bound.StartRun();
        var blocked = StudyPrecision.Run(bound, "unknown", TestContext.Current.CancellationToken);
        Assert.Equal(MethodStatus.Blocked, blocked.Outcome.Status);
        Assert.Null(blocked.Draws);
        run.Record(blocked.Outcome);
        var original = run.Finish();
        var replication = BindStudy(plan, true, ReplicationSeed, original).StartRun().Finish();
        var unknown = StudyPrecision.Independent(original, null, replication, null, "unknown");
        var missing = StudyPrecision.Independent(original, null, replication, null, Method);
        Assert.Equal(PrecisionFailure.StreamIdentityUnknown, unknown.Restriction);
        Assert.Equal(PrecisionFailure.EstimateUnavailable, missing.Restriction);
        Assert.False(unknown.MeetsTolerances);
        Assert.False(missing.MeetsTolerances);
    }

    [Fact]
    public void StoredFailuresAndLimitsSurviveReload()
    {
        var (record, fit) = FitStudy(BindStudy(Plan(50, 12), false, OriginalSeed, null));
        var result = fit.Precision!;
        Assert.False(result.MeetsTolerances);
        using var stream = new MemoryStream();
        record.Save(stream);
        stream.Position = 0;
        var saved = RunRecord.Load(stream).Effect(Method, ContrastId).Details;
        Assert.True(saved.TryGetNumber("lowerTolerance", out var tolerance));
        Assert.Equal(0.05, tolerance);
        Assert.True(saved.TryGetText("lowerUnit", out var unit));
        Assert.Equal(result.Lower.Unit, unit);
        Assert.True(saved.TryGetText("lowerFailure", out var reason));
        Assert.Equal("UnresolvedQuantile", reason);
        Assert.False(saved.TryGetNumber("lowerMcse", out _));
        Assert.True(saved.TryGetBoolean("lowerMeetsTolerance", out var passed));
        Assert.False(passed);
    }

    [Fact]
    public void APlanThatAsksForTooManyDrawsFailsBeforeItMakesRoomForThem()
    {
        var bound = BindStudy(Plan(draws: int.MaxValue), false, OriginalSeed, null);
        var fit = StudyPrecision.Run(bound, Method, TestContext.Current.CancellationToken);
        Assert.Equal((MethodStatus.Failed, "The plan asks for more draws than an array can hold."), (fit.Outcome.Status, fit.Outcome.Reason));
        Assert.Null(fit.Draws);
    }

    [Fact]
    public void TheDrawLimitCountsAllChainsTogether()
    {
        // Check the boundary without running the sampler or allocating the requested draws.
        var bound = BindStudy(Plan(), false, OriginalSeed, null);
        var method = bound.Plan.Methods.Single(item => item.Id == Method);
        var perChain = Array.MaxLength / bound.Specification.Design.ColumnCount;
        var options = new NutsOptions(OriginalSeed) { Chains = 1, Draws = perChain };
        Assert.Null(BayesianLogit.CheckDrawCount(bound, method, options));
        var failure = BayesianLogit.CheckDrawCount(bound, method, options with { Chains = 2 });
        Assert.Equal(MethodStatus.Failed, failure?.Status);
    }

    [Fact]
    public void ThePlanRefusesUnknownSettingsAndKeepsCanceledAttempts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StudyPrecision.Plan(Method, ContrastId, double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StudyPrecision.Plan(Method, ContrastId, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StudyPrecision.Plan(Method, ContrastId, 1, 1, 0.5));
        var extra = StudyPrecision.Plan("extra", ContrastId, 1, 1);
        var plan = Plan().WithMethod(extra.WithSettings(extra.Settings.With("unknown", true)));
        var bound = BindStudy(plan, false, OriginalSeed, null);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<NotSupportedException>(() => StudyPrecision.Run(bound, "extra", token));
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(token);
        canceled.Cancel();
        var fit = StudyPrecision.Run(bound, Method, canceled.Token);
        Assert.Equal(MethodStatus.Canceled, fit.Outcome.Status);
        Assert.Null(fit.Precision);
    }

    [Fact]
    public void AMethodThatNamesItsOwnCodeIsRefused()
    {
        // The record would say that the named code ran.
        var method = StudyPrecision.Plan("own", ContrastId, 1, 1).WithCode(MethodCode.Create("Example.Analysis", "1.0.1", "Fit"));
        var bound = BindStudy(Plan().WithMethod(method), false, OriginalSeed, null);
        var error = Assert.Throws<NotSupportedException>(() => StudyPrecision.Run(bound, "own", TestContext.Current.CancellationToken));
        Assert.Contains("'own' names its own code", error.Message, StringComparison.Ordinal);

        var run = bound.StartRun();
        foreach (var planned in bound.Plan.Methods)
        {
            run.Record(MethodOutcome.Canceled(bound, planned.Id));
        }

        var record = run.Finish();
        error = Assert.Throws<NotSupportedException>(() => StudyPrecision.Independent(record, null, record, null, "own"));
        Assert.Contains("'own' names its own code", error.Message, StringComparison.Ordinal);
    }

    private static VariableDraws Variable(double[][] chains)
    {
        var result = new VariableDraws(chains.Length, chains[0].Length, "theta", 1, null, null, false);
        for (var i = 0; i < chains.Length; i++)
        {
            for (var j = 0; j < chains[i].Length; j++)
            {
                result.Store(i, j, chains[i].AsSpan(j, 1), ParameterTransform.Identity);
            }
        }

        return result;
    }
}
