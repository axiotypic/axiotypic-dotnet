// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Bayesian.ReplicationFixture;

namespace Axiotypic.Bayesian;

public sealed class ReplicationTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryDesignRowAndTheWaldIntervalSurviveReordering(bool replication)
    {
        var grid = Expected(replication);
        var cells = Observed(replication);
        var reference = Reference("wald");
        var offset = replication ? 4 : 0;
        foreach (var rows in new[] { cells, cells.Reverse().ToArray() })
        {
            var (spec, delta) = Bind(rows, grid);
            var design = spec.Design;
            Assert.Equal((9, 6), (design.RowCount, design.ColumnCount));
            for (var i = 0; i < rows.Length; i++)
            {
                var age = rows[i].Age - 10;
                var b = rows[i].Group == "B" ? 1d : 0;
                var c = rows[i].Group == "C" ? 1d : 0;
                Assert.Equal([1, age, b, c, age * b, age * c], design.RowSpan(i).ToArray());
            }

            Assert.Equal([0d, 0, 1, 0, 2, 0], delta.RowSpan(0).ToArray());
            double[] beta = [0, 0.25, 1, -0.5, 0.5, -0.25];
            double Logit(string group) => design.RowSpan(Array.FindIndex(rows, r => r.Group == group && r.Age == 12))
                .ToArray().Zip(beta, (x, y) => x * y).Sum();
            static double Probability(double z) => 1 / (1 + Math.Exp(-z));
            Assert.Equal(2, Logit("B") - Logit("A"));
            Assert.Equal(0.30168249, Probability(Logit("B")) - Probability(Logit("A")), 1e-8);

            var fit = GeneralizedLinearModel.FitBinomial(spec, 50, 1e-9).GetFitOrThrow();
            var estimate = fit.Estimate(delta)[0];
            var (lower, upper) = estimate.GetConfidenceInterval(0.95);
            Assert.Equal(reference[offset], estimate.Estimate, 1e-7);
            Assert.Equal(reference[offset + 1], estimate.StandardError, 1e-7);
            Assert.Equal(reference[offset + 2], lower, 1e-7);
            Assert.Equal(reference[offset + 3], upper, 1e-7);
        }
    }

    [Fact]
    public void CoverageAndDenominatorsAreCheckedBeforeBinding()
    {
        var rows = Observed(false);
        var grid = Expected(false);
        void Reject(Cell[] input, string reason) =>
            Assert.Equal(reason, Assert.Throws<InvalidDataException>(() => Bind(input, grid)).Message);

        Reject([.. rows.Where(c => c.Id != "o8")], "Missing cell");
        Reject([.. rows, rows[7] with { Id = "other" }], "Repeated cell");
        Reject([.. rows, rows[7] with { Id = "other", Age = 14 }], "Unexpected cell");
        Reject([rows[0] with { Id = "o2" }, .. rows[1..]], "Invalid cell ID");
        Reject([rows[0] with { Trials = 11 }, .. rows[1..]], "Wrong denominator");
        Reject([rows[0] with { Trials = 11 }, rows[1] with { Trials = 9 }, .. rows[2..]], "Wrong denominator");
        Reject([.. rows.Select(r => r with { Age = r.Age * 12 })], "Unexpected cell");
    }

    // Local IDs belong to the ordered record. They do not establish that two samples are independent.
    private sealed class Snapshot(string study, Cell[] rows)
    {
        private readonly Cell[] _ordered = [.. rows];
        private readonly (string, double, int, int)[] _observations = Canonical(rows);

        private static (string, double, int, int)[] Canonical(Cell[] cells) =>
            [.. cells.OrderBy(c => c.Group, StringComparer.Ordinal).ThenBy(c => c.Age)
                .Select(c => (c.Group, c.Age, c.Successes, c.Trials))];

        internal bool Aligned(string id, Cell[] cells) => id == study && _ordered.SequenceEqual(cells);
        internal bool SameObservations(Cell[] cells) => _observations.SequenceEqual(Canonical(cells));
    }

    [Fact]
    public void MatchingObservationsAndMatchingKeysAnswerDifferentQuestions()
    {
        var cells = Observed(false);
        var first = new Snapshot("original", cells);
        var copy = cells.Reverse().Select((r, i) => r with { Id = $"copy-{i}" }).ToArray();
        Check(copy, Expected(false));
        Assert.False(first.Aligned("new-study", copy));
        Assert.True(first.SameObservations(copy));
        copy[0] = copy[0] with { Successes = 7 };
        Check(copy, Expected(false));
        Assert.False(first.SameObservations(copy));

        Assert.True(first.Aligned("original", cells));
        Assert.Equal(cells[1].Successes, cells[3].Successes);
        (cells[1], cells[3]) = (cells[1] with { Id = "o4" }, cells[3] with { Id = "o2" });
        Check(cells, Expected(false));
        Assert.False(first.Aligned("original", cells));
        Assert.True(first.SameObservations(cells));
    }

    [Fact]
    public void DifferentCodingProfilesAndPriorsChangeTheTargetOrItsPrior()
    {
        var cells = Observed(false);
        var grid = Expected(false);
        var (spec, original) = Bind(cells, grid);
        var (_, reversed) = Bind(cells, grid, reverse: true);
        var (_, recoded) = Bind(cells, grid, reference: "B");
        var (_, centered) = Bind(cells, grid, origin: 12);
        var weights = original.RowSpan(0).ToArray();
        Assert.Equal(weights.Select(w => -w), reversed.RowSpan(0).ToArray());
        Assert.NotEqual(weights, recoded.RowSpan(0).ToArray());
        static double Variance(Contrast contrast, double scale) =>
            contrast.RowSpan(0).ToArray().Sum(w => w * w * scale * scale);
        Assert.Equal(5, Variance(original, 1));
        Assert.Equal(1, Variance(centered, 1));
        Assert.Equal(20, Variance(original, 2));

        // Holding the likelihood fixed, the two gradients differ by the change in prior precision.
        double[] beta = [0.1, 0.25, 1, -0.5, 0.5, -0.25];
        var standard = new double[6];
        var wider = new double[6];
        _ = Build(spec, original).Compile().Evaluate(beta, standard);
        _ = Build(spec, original, scale: 2).Compile().Evaluate(beta, wider);
        for (var i = 0; i < beta.Length; i++)
        {
            Assert.Equal(-0.75 * beta[i], standard[i] - wider[i], 1e-12);
        }
    }

    [Theory]
    [InlineData(1, 3, false, false)]
    [InlineData(2, 6, true, false)]
    [InlineData(3, 6, true, true)]
    public void SupportAndRankAreSeparate(int count, int expectedRank, bool estimable, bool supported)
    {
        var grid = new Grid(count switch { 1 => [10], 2 => [8, 10], _ => [8, 10, 12] }, 10);
        var rows = Observed(false).Where(c => count switch
        {
            1 => c.Age == 10,
            2 => c.Age <= 10,
            _ => true
        }).ToArray();
        var (spec, delta) = Bind(rows, grid);
        var rank = DesignRank.Find(spec.Design);
        Assert.Equal(expectedRank, rank.Rank);
        Assert.Equal(estimable, rank.IsEstimable(delta));
        foreach (var group in new[] { "A", "B" })
        {
            var ages = rows.Where(c => c.Group == group).Select(c => c.Age).ToArray();
            Assert.Equal(supported, ages.Min() <= 12 && 12 <= ages.Max());
        }

        var result = GeneralizedLinearModel.FitBinomial(spec);
        if (estimable)
        {
            _ = result.GetFitOrThrow();
        }
        else
        {
            Assert.IsType<RankDeficient>(result.Value);
        }
    }

    [Fact]
    public void FailedFitsAndAllocationCostsAreVisible()
    {
        var (spec, delta) = Bind(Observed(false), Expected(false));
        Assert.IsType<NotConverged>(GeneralizedLinearModel.FitBinomial(spec, maxIterations: 1).Value);
        var model = Build(spec, delta);
        var options = new NutsOptions(OriginalSeed) { Chains = 1, Warmup = 10, Draws = 16, MaxDegreeOfParallelism = 1 };
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentException>(() => model.Sample(options, [], token));
        var random = model.Sample(options, cancellationToken: token);
        var supplied = model.Sample(options, [new double[6]], token);
        Assert.NotEqual(random["theta"].Draws(), supplied["theta"].Draws());
        foreach (var fit in new[] { random, supplied })
        {
            using var stream = new MemoryStream();
            fit.Save(stream);
            stream.Position = 0;
            var loaded = ParameterDraws.Load<Posterior>(stream);
            Assert.Equal(OriginalSeed, loaded.Seed);
            Assert.Equal(fit["theta"].Draws(), loaded["theta"].Draws());
            Assert.Equal(fit.Statistics(0).ToArray(), loaded.Statistics(0).ToArray());
        }

        var wald = AllocationCounter.Allocated(() => GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow());
        var nuts = AllocationCounter.Allocated(() => model.Sample(options, cancellationToken: token));
        output.WriteLine($"Median allocated bytes for the original design: Wald {wald}, single-chain NUTS {nuts}");
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void BothCohortsSampleButUnknownOrOverlappingStreamsStopAfterWald()
    {
        var original = Analyze(false, OriginalSeed, null, Sample);
        var first = Assert.IsType<Posterior>(original.Draws);
        Assert.Equal(OriginalSeed, first.Seed);
        var replication = Analyze(true, ReplicationSeed, first.Seed, Sample);
        var second = Assert.IsType<Posterior>(replication.Draws);
        Assert.Equal(ReplicationSeed, second.Seed);
        var reference = Reference("main");
        foreach (var (fit, offset) in new[] { (first, 0), (second, 4) })
        {
            Assert.Equal((4, 2000, 1000), (fit.Chains, fit.Draws, fit.Options.Warmup));
            var theta = fit["theta"];
            Assert.Equal(reference[offset], theta.Summary().Mean, 0.10);
            Assert.Equal(reference[offset + 1], theta.Probability(t => t > 0), 0.03);
            Assert.Equal(reference[offset + 2], theta.Quantile(0.025), 0.20);
            Assert.Equal(reference[offset + 3], theta.Quantile(0.975), 0.20);
        }

        // Exercise the release collector without counting a replay as another independent fit.
        var pair = new ReplicationSimulation.Pair(first.Seed, second.Seed);
        var replay = ReplicationSimulation.Run(pair, (_, options) => options.Seed == first.Seed ? first : second);
        Assert.Equal(12, replay.Values.Length);
        Assert.Equal(7, replay.Original.Diagnostics.Length);
        Assert.Equal(7, replay.Replication.Diagnostics.Length);
        Assert.Equal(replay.Replication.Values[0] - replay.Original.Values[0], replay.Change[0], 1e-12);

        var wald = Reference("wald");
        var difference = replication.Wald.Estimate - original.Wald.Estimate;
        var se = double.Hypot(original.Wald.StandardError, replication.Wald.StandardError);
        Assert.Equal(wald[8], difference, 1e-7);
        Assert.Equal(wald[9], se, 1e-7);
        Assert.Equal(wald[10], difference - 1.959963984540054 * se, 1e-7);
        Assert.Equal(wald[11], difference + 1.959963984540054 * se, 1e-7);

        foreach (var parent in new ulong?[] { first.Seed, null })
        {
            var blocked = Analyze(true, parent ?? ReplicationSeed, parent,
                (_, _) => throw new InvalidOperationException("Sampler called"));
            Assert.Equal(replication.Wald, blocked.Wald);
            Assert.Equal(replication.Wald.GetConfidenceInterval(), blocked.Wald.GetConfidenceInterval());
            Assert.Null(blocked.Draws);
            Assert.Equal(parent.HasValue ? "StreamOverlap" : "StreamIdentityUnknown", blocked.Reason);
        }
    }
}
