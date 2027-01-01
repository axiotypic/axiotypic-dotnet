// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class SamplingRecordTests
{
    [Fact]
    public void ARunRequiresExactlyOneOutcomeThatMatchesItsRecord()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Functions.Log(x) - 0.5 * x * x);
        var target = model.Compile();
        var options = new NutsOptions(66) { Chains = 1, Warmup = 12, Draws = 5, InitialStepSize = 0.1 };
        var accepted = NutsSampler.SampleRecorded(target, options, [[1]], token);
        var rejected = NutsSampler.SampleRecorded(target, options, [[0]], token);
        var sample = Assert.IsType<NutsSample>(accepted.Sample);
        var error = Assert.IsType<ArgumentException>(rejected.Failure);

        foreach (var record in new[] { accepted.Record, rejected.Record })
        {
            Assert.Throws<ArgumentException>(() => new SamplingRun(record, null, null));
            Assert.Throws<ArgumentException>(() => new SamplingRun(record, sample, error));
        }

        Assert.Throws<ArgumentException>(() => new SamplingRun(accepted.Record, null, error));
        Assert.Throws<ArgumentException>(() => new SamplingRun(rejected.Record, sample, null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplayPreservesPositionsWarmupAndPosteriorBytes(bool supplied)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        _ = model.Parameter("x", new Normal(0, 1));
        var target = model.Compile();
        var options = new NutsOptions(4101)
        {
            Chains = 2,
            Warmup = 30,
            Draws = 20,
            TargetAcceptance = 0.8,
            MaxDepth = 6,
            MaxDegreeOfParallelism = 1,
        };
        double[][]? positions = supplied ? [[0.75], [-1.25]] : null;
        var baseline = NutsSampler.Sample(target, options, positions, token);
        var run = NutsSampler.SampleRecorded(target, options, positions, token);
        var sample = SuccessfulSample(run);
        var posterior = sample.ToPosterior(token);
        Assert.Same(run.Record, posterior.Record);
        Assert.Same(run.Record, posterior.Keep("x").Record);
        Assert.Null(baseline.Record);
        if (positions is not null)
        {
            positions[0][0] = 42;
        }

        var saved = RoundTrip(run.Record);
        Assert.True(saved.Succeeded);
        Assert.Equal(options, saved.Options);
        Assert.Equal(1, saved.WorkerBudget);
        Assert.Equal(supplied ? "supplied-v1" : "uniform-minus2-plus2-v1", saved.Initialization);
        var replay = SuccessfulSample(saved.Replay(target, 4, token));
        for (var i = 0; i < options.Chains; i++)
        {
            var first = baseline.Chains[i];
            var attempt = Assert.Single(saved.Chains[i].Attempts);
            Assert.Equal(StartStatus.Accepted, attempt.Status);
            var expected = supplied ? (i == 0 ? 0.75 : -1.25)
                : 4 * PhiloxStreams.Create(4101, RandomStreamOperation.BayesianFit, job: i).NextDouble() - 2;
            Assert.Equal(expected, Assert.Single(attempt.Position));
            var warm = Assert.IsType<WarmupRecord>(saved.Chains[i].Warmup);
            Assert.Equal(first.StepSize, warm.StepSize);
            Assert.Equal(first.InverseMass.ToArray(), warm.InverseMass.ToArray());
            Assert.Equal(first.MassUpdates, warm.MassUpdates);
            Assert.Equal(first.WarmupDivergences, warm.Divergences);
            Assert.Equal(first.WarmupMaximumDepthHits, warm.MaximumDepthHits);
            Assert.Equal(first.WarmupMeanAcceptance, warm.MeanAcceptance);
            Assert.Equal(first.Diagnostics.ToArray(), replay.Chains[i].Diagnostics.ToArray());
            Assert.Equal(first.Values.ToArray(), replay.Chains[i].Values.ToArray());
        }

        using var before = new MemoryStream();
        using var after = new MemoryStream();
        baseline.ToPosterior(token).Save(before);
        posterior.Save(after);
        Assert.Equal(before.ToArray(), after.ToArray());
        after.Position = 0;
        Assert.Null(ParameterDraws.Load<Posterior>(after).Record);

        var four = NutsSampler.SampleRecorded(target, options with { Chains = 4 }, cancellationToken: token);
        var shared = saved.Streams.Intersect(four.Record.Streams);
        Assert.Equal(new PhiloxStreamRange(4101, RandomStreamOperation.BayesianFit, 2), shared);
        Assert.Equal(0, shared!.First);
        Assert.Equal(PhiloxStreams.Scheme, shared.Scheme);
    }

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var model = new Model();
        _ = model.Parameter("x", new Normal(0, 1));
        var run = NutsSampler.SampleRecorded(model.Compile(), new NutsOptions(66) { Chains = 1, Warmup = 5, Draws = 3 },
            cancellationToken: TestContext.Current.CancellationToken);
        using var stream = new MemoryStream();
        run.Record.Save(stream);
        stream.Position = 0;
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.sampling-record", 1, SavedTrainingData.None, stream.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));

        // The name of a target is a hash of the rows, and a file that has one gets the next version.
        using var named = new MemoryStream();
        var target = "logit-target-v1:" + new string('0', 64);
        run.Record.WithTarget(target).Save(named);
        named.Position = 0;
        info = SavedFileInfo.Read(named);
        Assert.Equal((2, SavedTrainingData.Derived), (info.Version, info.TrainingData));
        named.Position = 0;
        Assert.Equal(target, SamplingRecord.Load(named).Target);
        stream.Position = 0;
        Assert.Null(SamplingRecord.Load(stream).Target);
    }

    [Fact]
    public void LoadingChecksTheTargetAgainstTheVersionOfTheFile()
    {
        var record = NutsSampler.SampleRecorded(new StandardNormalDensity(1), new NutsOptions(66) { Chains = 1, Warmup = 5, Draws = 3 },
            cancellationToken: TestContext.Current.CancellationToken).Record;
        var hash = new string('a', 64);
        var named = Save(record.WithTarget("logit-target-v1:" + hash));
        Reject(named, "\"version\":2", "\"version\":1");
        Reject(named, "\"trainingData\":\"derived\"", "\"trainingData\":\"none\"   ");
        Reject(named, "\"logit-target-v1:" + hash + "\"", "null" + new string(' ', 78));
        Reject(named, "target-v1:a", "target-v1:A");
        Reject(named, "target-v1:a", "target-v2:a");
        Reject(named, "target-v1:a", "target-v1 a");
        Reject(Save(record), "\"version\":1", "\"version\":2");
        Assert.Throws<FormatException>(() => RoundTrip(record.WithTarget("logit-target-v1:" + hash[1..])));

        static byte[] Save(SamplingRecord record)
        {
            using var file = new MemoryStream();
            record.Save(file);
            return file.ToArray();
        }

        static void Reject(byte[] file, string before, string after)
        {
            var bytes = file.ToArray();
            var position = bytes.AsSpan().LastIndexOf(Encoding.UTF8.GetBytes(before));
            Assert.True(position > 0, before);
            Assert.Equal(before.Length, after.Length);
            Encoding.UTF8.GetBytes(after).CopyTo(bytes, position);
            SHA256.HashData(bytes.AsSpan(..^32)).CopyTo(bytes, bytes.Length - 32);
            using var changed = new MemoryStream(bytes);
            var error = Assert.Throws<FormatException>(() => SamplingRecord.Load(changed));
            Assert.Equal("Inconsistent sampling record.", error.Message);
        }
    }

    [Fact]
    public void LoadingRejectsImpossibleTrajectorySettingsAndWork()
    {
        var options = new NutsOptions(10) { Chains = 1, Draws = 4, Warmup = 2, MaxDepth = 2 };
        var warm = new WarmupRecord(1, 1, [1, 1], 0, 0.9, 0, 1, 4);
        var chain = new SamplingChainRecord([new([0, 0], StartStatus.Accepted)], warm);
        var data = new SamplingData(options, 1, 2, InferenceStreams.Scheme, InferenceOperation.Fit,
            0, 0, 1, SamplingData.Supplied, [[0, 0]], [chain], true);
        Assert.Equal(options, RoundTrip(new SamplingRecord(data)).Options);

        // Halving the smallest positive step gives zero, which no trajectory accepts.
        Reject(options with { InitialStepSize = double.Epsilon }, warm with { InitialStepSize = double.Epsilon });
        Reject(options, warm with { InitialStepSize = double.Epsilon });
        Reject(options, warm with { StepSize = double.Epsilon });
        Reject(options with { Draws = int.MaxValue }, warm);

        // The chain driver starts with unit mass. Short or disabled adaptation cannot change it.
        Reject(options, warm with { InverseMass = [1, 2] });
        Reject(options with { Warmup = 20, AdaptMass = false }, warm with { InverseMass = [1, 2], LeapfrogSteps = 22 });
        Reject(options with { Warmup = 20 }, warm with { LeapfrogSteps = 22 });

        // At depth two, one depth hit uses three steps and the other transition uses one to three.
        Reject(options, warm with { LeapfrogSteps = 3 });
        Reject(options, warm with { LeapfrogSteps = 7 });

        void Reject(NutsOptions settings, WarmupRecord history)
        {
            var record = new SamplingRecord(data with { Options = settings, Chains = [chain with { Warmup = history }] });
            Assert.Throws<FormatException>(() => RoundTrip(record));
        }
    }

    [Fact]
    public void LoadingChecksEveryGeneratedCoordinateAgainstItsStream()
    {
        var options = new NutsOptions(27) { Chains = 2, Warmup = 1, Draws = 1 };
        var record = NutsSampler.SampleRecorded(new StandardNormalDensity(2), options,
            cancellationToken: TestContext.Current.CancellationToken).Record;
        var data = new SamplingData(options, record.WorkerBudget, 2, InferenceStreams.Scheme, InferenceOperation.Fit,
            0, 0, 2, SamplingData.Generated, [], record.Chains, true);
        Assert.True(RoundTrip(new SamplingRecord(data)).Succeeded);

        var chain = record.Chains[1];
        var attempt = Assert.Single(chain.Attempts);
        var changed = attempt with { Position = [attempt.Position[0], Math.BitIncrement(attempt.Position[1])] };
        var invalid = data with { Chains = [record.Chains[0], chain with { Attempts = [changed] }] };
        Assert.Throws<FormatException>(() => RoundTrip(new SamplingRecord(invalid)));
    }

    // Version 0.27.0 wrote these files. A later version must read, replay and write them in the same way.
    [Theory]
    [InlineData("random")]
    [InlineData("supplied")]
    public void ARecordFromAnEarlierVersionLoadsAndReplays(string starts)
    {
        var bytes = File.ReadAllBytes(Path.Combine("Fixtures", $"sampling-record-v1-{starts}.axiotypic"));
        using var file = new MemoryStream(bytes);
        var record = SamplingRecord.Load(file);
        double[] days = [0, 1, 3, 7, 14];
        var model = new Model();
        var start = model.Parameter("start", new Uniform(0, 1));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("recalled", new Normal(start * Functions.Exp(-rate * days), 0.05), [0.85, 0.73, 0.58, 0.37, 0.2]);
        var replay = record.Replay(model.Compile(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(replay.Succeeded);
        Assert.Equal(starts == "supplied" ? "supplied-v1" : "uniform-minus2-plus2-v1", replay.Record.Initialization);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(record.Chains[i].Attempts.Select(attempt => attempt.Position.ToArray()),
                replay.Record.Chains[i].Attempts.Select(attempt => attempt.Position.ToArray()));
        }

        using var saved = new MemoryStream();
        record.Save(saved);
        Assert.Equal(bytes, saved.ToArray());
    }

    [Fact]
    public void LoadingChecksStartsThatTheCallerSetInPart()
    {
        var model = new Model();
        _ = model.Parameter("x", new Normal(0, 1));
        _ = model.Parameter("y", new Normal(0, 1));
        var options = new NutsOptions(27) { Chains = 2, Warmup = 1, Draws = 1 };
        var values = new Dictionary<string, double[]> { ["x"] = [0.5] };
        var record = NutsSampler.SampleRecorded(model.Compile(), options, [values],
            cancellationToken: TestContext.Current.CancellationToken).Record;
        using var file = new MemoryStream();
        record.Save(file);
        file.Position = 0;
        var info = SavedFileInfo.Read(file);
        Assert.Equal((2, SavedTrainingData.None), (info.Version, info.TrainingData));

        var data = new SamplingData(options, record.WorkerBudget, 2, InferenceStreams.Scheme, InferenceOperation.Fit,
            0, 0, 2, SamplingData.PartlySupplied, [[0.5, double.NaN], [0.5, double.NaN]], record.Chains, true);
        Assert.Equal(SamplingData.PartlySupplied, RoundTrip(new SamplingRecord(data)).Initialization);

        // The kind of start, the values of the caller and the random coordinates must all agree.
        Reject(data with { Initialization = SamplingData.Supplied });
        Reject(data with { Initialization = SamplingData.Generated, SuppliedPositions = [] });
        Reject(data with { SuppliedPositions = [[0.5, double.NaN]] });
        Reject(data with { SuppliedPositions = [[0.5, double.NaN], [0.5]] });
        Reject(data with { SuppliedPositions = [[0.5, double.NaN], [0.25, double.NaN]] });
        Reject(data with { SuppliedPositions = [[0.5, double.NaN], [double.NaN, double.NaN]] });
        Reject(data with { SuppliedPositions = [[0.5, double.PositiveInfinity], [0.5, double.NaN]] });
        var chain = record.Chains[1];
        var position = Assert.Single(chain.Attempts).Position;
        Reject(data with { Chains = [record.Chains[0], WithStart([position[0], Math.BitIncrement(position[1])])] });
        Reject(data with { Chains = [record.Chains[0], WithStart([position[0], double.NaN])] });

        // The file can hold NaN in a supplied position. The reader refuses it anywhere else.
        var warmup = chain.Warmup!;
        foreach (var changed in new[]
        {
            warmup with { StepSize = double.NaN }, warmup with { InitialStepSize = double.NaN },
            warmup with { MeanAcceptance = double.NaN }, warmup with { InverseMass = [1, double.NaN] },
        })
        {
            Reject(data with { Chains = [record.Chains[0], chain with { Warmup = changed }] });
        }

        Reject(data with { Options = options with { TargetAcceptance = double.NaN } });
        Reject(data with { Options = options with { InitialStepSize = double.NaN } });
        Reject(data with { Options = options with { MaxEnergyIncrease = double.NaN } });

        SamplingChainRecord WithStart(double[] start) => chain with { Attempts = [new([.. start], StartStatus.Accepted)] };

        static void Reject(SamplingData data)
        {
            var error = Assert.Throws<FormatException>(() => RoundTrip(new SamplingRecord(data)));
            Assert.Equal("Inconsistent sampling record.", error.Message);
        }
    }

    [Fact]
    public void LoadingRequiresAllStartsBeforeAnyWarmup()
    {
        var options = new NutsOptions(10) { Chains = 2, Warmup = 1, Draws = 1 };
        var warm = new WarmupRecord(1, 1, [1], 0, 0.9, 0, 0, 1);
        var ready = new SamplingChainRecord([new([0], StartStatus.Accepted)], null);
        var failed = new SamplingChainRecord([new([0], StartStatus.NonfiniteDensity)], null);
        var waiting = new SamplingChainRecord([], null);
        var adapted = ready with { Warmup = warm };
        var data = new SamplingData(options, 2, 1, InferenceStreams.Scheme, InferenceOperation.Fit,
            0, 0, 2, SamplingData.Supplied, [[0], [0]], [ready, failed], false);

        // Starts run in order. Once all have succeeded, any subset of chains can finish warm-up before a failure.
        Assert.False(RoundTrip(new SamplingRecord(data)).Succeeded);
        Assert.False(RoundTrip(new SamplingRecord(data with { Chains = [ready, adapted] })).Succeeded);
        Assert.Throws<FormatException>(() => RoundTrip(new SamplingRecord(data with { Chains = [failed, ready] })));
        Assert.Throws<FormatException>(() => RoundTrip(new SamplingRecord(data with { Chains = [waiting, ready] })));
        Assert.Throws<FormatException>(() => RoundTrip(new SamplingRecord(data with { Chains = [adapted, failed] })));
    }

    [Fact]
    public void LoadingRejectsASecondValueInPlaceOfAnOption()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        _ = model.Parameter("x", new Normal(0, 1));
        var options = new NutsOptions(66) { Chains = 1, Warmup = 12, Draws = 5, MaxDepth = 12 };
        using var file = new MemoryStream();
        NutsSampler.SampleRecorded(model.Compile(), options, cancellationToken: token).Record.Save(file);

        // The number of properties stays the same, so the missing option could take its default.
        var bytes = file.ToArray();
        var position = bytes.AsSpan().IndexOf("\"MaxDepth\":12"u8);
        Assert.True(position > 0);
        "\"Draws\":    5"u8.CopyTo(bytes.AsSpan(position));
        SHA256.HashData(bytes.AsSpan(..^32)).CopyTo(bytes, bytes.Length - 32);
        using var changed = new MemoryStream(bytes);
        var error = Assert.Throws<FormatException>(() => SamplingRecord.Load(changed));
        Assert.Equal("Invalid sampling record.", error.Message);
    }

    [Fact]
    public void RejectedRandomStartsAreReplayedBeforeWarmup()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Functions.Log(x) - 0.5 * x * x);
        var target = model.Compile();
        var options = new NutsOptions(66) { Chains = 8, Warmup = 12, Draws = 5, InitialStepSize = 0.1 };
        var run = NutsSampler.SampleRecorded(target, options, cancellationToken: token);
        var sample = SuccessfulSample(run);
        var saved = RoundTrip(run.Record);
        var replay = SuccessfulSample(saved.Replay(target, cancellationToken: token));
        Assert.Contains(saved.Chains, c => c.Attempts.Length > 1);
        for (var i = 0; i < options.Chains; i++)
        {
            var attempts = saved.Chains[i].Attempts;
            Assert.All(attempts.SkipLast(1), a => Assert.Equal(StartStatus.NonfiniteDensity, a.Status));
            Assert.Equal(StartStatus.Accepted, attempts[^1].Status);
            Assert.Equal(options.InitialStepSize, saved.Chains[i].Warmup!.InitialStepSize);
            Assert.Equal(0, saved.Chains[i].Warmup!.MassUpdates);
            Assert.Equal(sample.Chains[i].Values.ToArray(), replay.Chains[i].Values.ToArray());
        }

        var bad = NutsSampler.SampleRecorded(target, options with { Chains = 1 }, [[0]], token);
        var rejected = RoundTrip(bad.Record);
        Assert.False(rejected.Succeeded);
        foreach (var failed in new[] { bad, rejected.Replay(target, cancellationToken: token) })
        {
            Assert.False(failed.Succeeded);
            Assert.False(failed.Record.Succeeded);
            Assert.Null(failed.Sample);
            Assert.IsType<ArgumentException>(failed.Failure);
            Assert.Equal(StartStatus.NonfiniteDensity, Assert.Single(failed.Record.Chains[0].Attempts).Status);
        }
    }

    [Fact]
    public void ExhaustionKeepsEveryRejectionWithoutPartialDraws()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(1e-100 / (1e-300 * (1 + x * x)));
        var run = NutsSampler.SampleRecorded(model.Compile(), new NutsOptions(66), cancellationToken: token);
        Assert.Null(run.Sample);
        var saved = RoundTrip(run.Record);
        Assert.False(saved.Succeeded);
        Assert.Equal(100, saved.Chains[0].Attempts.Length);
        Assert.All(saved.Chains[0].Attempts, a => Assert.Equal(StartStatus.NonfiniteGradient, a.Status));
        Assert.Empty(saved.Chains[1].Attempts);
        Assert.All(saved.Chains, c => Assert.Null(c.Warmup));
    }

    private static NutsSample SuccessfulSample(SamplingRun run)
    {
        if (!run.Succeeded)
        {
            Assert.Fail(run.Failure.Message);
        }

        Assert.True(run.Record.Succeeded);
        Assert.Null(run.Failure);
        return run.Sample;
    }

    private static SamplingRecord RoundTrip(SamplingRecord record)
    {
        using var file = new MemoryStream();
        record.Save(file);
        file.Position = 0;
        return SamplingRecord.Load(file);
    }
}
