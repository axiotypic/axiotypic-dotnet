// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Comparison;

namespace Axiotypic.Statistics.Bayesian.Sampling;

[Collection(nameof(NutsSamplerTests))]
public sealed class NutsProgressTests
{
    [Fact]
    public void ADelayedChainOnlyContributesACommonRetainedPrefix()
    {
        var progress = new NutsProgress(2, interval: 1);
        double[] first = [-1, 2, -2, 1, 4, 5, 6, 7, 1e6, 1e6, 1e6, 1e6, 1e6, 1e6, 1e6, 1e6];
        double[] second = [-4, 2, -3, 1, 5, 0, 3, 4];
        progress[0].Warmup(64, 0.5, 2, 3);
        var warm = progress.Read();
        Assert.Equal(ChainPhase.Warmup, warm.Chains[0].Phase);
        Assert.Equal(3, warm.Chains[0].WarmupDivergences);
        Assert.Equal(0, warm.Chains[0].RetainedDivergences);
        Assert.Equal(ChainPhase.Waiting, warm.Chains[1].Phase);
        Add(progress[0], first);
        Add(progress[1], second[..3]);
        AssertUnavailable(progress, EstimateStatus.TooShort);
        Add(progress[1], second[3..4]);
        Check(progress.Read().Provisional, first, second, 4);
        Add(progress[1], second[4..7]);
        Check(progress.Read().Provisional, first, second, 4);
        Add(progress[1], second[7..]);
        Check(progress.Read().Provisional, first, second, 8);
        Assert.Equal(0, warm.Chains[0].Retained);
    }

    [Theory]
    [InlineData(1, 8)]
    [InlineData(5, 0)]
    public void DetectsLocationAndScaleDisagreementsSeparately(double scale, double offset)
    {
        double[] x = [-2, 2, -1, 1, 1, -1, 2, -2];
        double[] y = [.. x.Select(value => scale * value + offset)];
        var progress = new NutsProgress(2);
        Add(progress[0], x);
        Add(progress[1], y);
        var result = progress.Read().Provisional;
        Check(result, x, y, 8);
        Assert.Equal(scale, result.ScaleRatio!.Value, 12);
        Assert.Equal(offset != 0, result.SplitRHat > 1);
    }

    [Fact]
    public void EarlyAgreementCanPrecedeSeparation()
    {
        var progress = new NutsProgress(2);
        Add(progress[0], [-1, 1, -1, 1]);
        Add(progress[1], [1, -1, 1, -1]);
        var early = progress.Read().Provisional;
        Assert.Equal(1, early.ScaleRatio);
        Assert.True(early.SplitRHat < 1.01);
        Add(progress[0], [9, 11, 9, 11]);
        Add(progress[1], [-9, -11, -9, -11]);
        var later = progress.Read().Provisional;
        Assert.Equal(8, later.Prefix);
        Assert.True(later.SplitRHat > 2);
    }

    [Fact]
    public void MissingEstimatesHaveReasonsAndNoNumericPlaceholder()
    {
        var one = new NutsProgress(1);
        Add(one[0], [1, 2, 3, 4]);
        AssertUnavailable(one, EstimateStatus.SingleChain);
        var constant = new NutsProgress(2);
        Add(constant[0], [1, 1, 1, 1]);
        Add(constant[1], [2, 2, 2, 2]);
        AssertUnavailable(constant, EstimateStatus.ConstantChain);
        var flat = new NutsProgress(2);
        Add(flat[0], [1, 1, 2, 2]);
        Add(flat[1], [2, 2, 3, 3]);
        AssertUnavailable(flat, EstimateStatus.NoWithinVariation);
        var overflow = new NutsProgress(2);
        Add(overflow[0], [-1e250, 1e250, 0, 0]);
        Add(overflow[1], [1, 2, 3, 4]);
        AssertUnavailable(overflow, EstimateStatus.Nonfinite);
    }

    [Fact]
    public void AnUnreadChainOnlyKeepsItsLatestPublication()
    {
        var progress = new NutsProgress(2, interval: 10);
        var writer = progress[0];
        writer.Starting();
        writer.Warmup(0, 0.25, 0, 0);
        writer.Warmup(9, 0.5, 0, 1);
        var start = writer.Latest;
        Assert.Equal(0, start.Warmup);
        Assert.Equal(0.25, start.StepSize);
        writer.Warmup(10, 0.3, 0, 1);
        writer.Warmup(11, 0.4, 1, 2);
        Assert.Equal(11, writer.Latest.Warmup);
        Assert.Equal(2, writer.Latest.WarmupDivergences);
        Assert.Equal(2, writer.Latest.Sequence - start.Sequence);
        Assert.Throws<ArgumentOutOfRangeException>(() => progress.Begin(3, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsProgress(2, coordinate: 2).Begin(2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NutsProgress(2, interval: 0));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public async Task SlowPollingPreservesDrawsDiagnosticsAndReplay(int workers, bool adapt)
    {
        var token = TestContext.Current.CancellationToken;
        var model = Target.Gaussian(rotated: true).Model;
        var options = Fit.Options(318) with
        {
            Chains = 4,
            Warmup = 200,
            Draws = 137,
            MaxDegreeOfParallelism = workers,
            AdaptMass = adapt,
        };
        var control = NutsSampler.SampleRecorded(model, options, cancellationToken: token);
        var progress = new NutsProgress(4, coordinate: 1, interval: 7);
        var before = progress.Read();
        var task = Task.Run(() =>
            NutsSampler.SampleMonitored(model, options, progress, cancellationToken: token), token);
        var valid = true;
        while (!task.IsCompleted)
        {
            var snapshot = progress.Read();
            valid &= snapshot.Provisional.Prefix <= snapshot.Chains.Min(c => c.Retained);
            await Task.Delay(5, token).ConfigureAwait(true);
        }

        var run = await task.ConfigureAwait(true);
        Assert.True(valid);
        Assert.True(run.Succeeded);
        Assert.True(control.Succeeded);
        var replay = run.Record.Replay(model, workers == 1 ? 4 : 1, token);
        Assert.True(replay.Succeeded);
        Assert.True(Fit.SameChains(control.Sample, run.Sample));
        Assert.True(Fit.SameChains(control.Sample, replay.Sample));
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        control.Record.Save(a);
        run.Record.Save(b);
        Assert.Equal(a.ToArray(), b.ToArray());

        var end = progress.Read();
        Assert.Equal(SamplingStatus.Waiting, before.Status);
        Assert.Equal(SamplingStatus.Completed, end.Status);
        Assert.Equal(1, end.Provisional.Coordinate);
        Assert.Equal(128, end.Provisional.Prefix);
        var coordinates = run.Sample.Chains.Select(chain =>
            Enumerable.Range(0, 128).Select(i => chain.Positions[i, 1]).ToArray()).ToArray();
        CheckAll(end.Provisional, coordinates, 128);
        foreach (var chain in run.Sample.Chains)
        {
            var final = end.Chains[chain.Index];
            Assert.Equal(ChainPhase.Completed, final.Phase);
            Assert.Equal(options.Draws, final.Retained);
            Assert.Equal(options.Warmup, final.Warmup);
            Assert.Equal(chain.MassUpdates, final.MassUpdates);
            Assert.Equal(chain.StepSize, final.StepSize);
            Assert.Equal(chain.WarmupDivergences, final.WarmupDivergences);
            Assert.Equal(chain.Diagnostics.ToArray().Count(d => d.Termination == NutsTermination.Divergence),
                final.RetainedDivergences);
            Assert.True(final.Sequence > before.Chains[chain.Index].Sequence + 1);
        }

        Assert.Throws<InvalidOperationException>(() =>
            NutsSampler.SampleMonitored(model, options, progress, cancellationToken: token));
        Assert.Equal(end.Chains.ToArray(), progress.Read().Chains.ToArray());
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(4, true)]
    public void CancellationAndWorkerFailureJoinEveryWriter(int workers, bool cancel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var options = Fit.Options(77) with { MaxDegreeOfParallelism = workers, InitialStepSize = 0.25 };
        var target = new InterruptingTarget(cancel ? stop : null);
        var progress = new NutsProgress(4, interval: 1);
        double[][] starts = [[1], [2], [3], [4]];
        if (cancel)
        {
            Assert.ThrowsAny<OperationCanceledException>(() =>
                NutsSampler.SampleMonitored(target, options, progress, starts, stop.Token));
            Assert.Equal(SamplingStatus.Canceled, progress.Read().Status);
        }
        else
        {
            var run = NutsSampler.SampleMonitored(target, options, progress, starts, stop.Token);
            Assert.False(run.Succeeded);
            Assert.Null(run.Sample);
            var error = Assert.IsType<AggregateException>(run.Failure);
            Assert.Contains(error.Flatten().InnerExceptions, e => e is ArithmeticException);
            Assert.Equal(SamplingStatus.Failed, progress.Read().Status);
        }

        Assert.Equal(0, target.Active);
        Assert.Contains(progress.Read().Chains, c => c.Phase == ChainPhase.Warmup);
    }

    private sealed class InterruptingTarget(CancellationTokenSource? stop) : ILogDensity
    {
        private int _calls;
        private int _active;

        public int CoordinateCount => 1;
        internal int Active => Volatile.Read(ref _active);

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Interlocked.Increment(ref _active);
            try
            {
                if (Interlocked.Increment(ref _calls) == 12)
                {
                    if (stop is null)
                    {
                        throw new ArithmeticException("Worker failed.");
                    }

                    stop.Cancel();
                }

                gradient[0] = -position[0];
                return -0.5 * position[0] * position[0];
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }

    private static void Add(NutsProgress.Writer writer, double[] x)
    {
        foreach (var value in x)
        {
            writer.Retain([value], NutsTermination.Turning, last: false);
        }
    }

    private static void AssertUnavailable(NutsProgress progress, EstimateStatus reason)
    {
        var result = progress.Read().Provisional;
        Assert.Equal(reason, result.Status);
        Assert.Null(result.SplitRHat);
        Assert.Null(result.ScaleRatio);
    }

    private static void Check(ProvisionalAgreement result, double[] first, double[] second, int count) =>
        CheckAll(result, [first, second], count);

    private static void CheckAll(ProvisionalAgreement result, double[][] chains, int count)
    {
        static double Variance(double[] x)
        {
            var mean = x.Average();
            return x.Sum(value => Math.Pow(value - mean, 2)) / (x.Length - 1);
        }

        var n = count / 2;
        var halves = chains.SelectMany(x => new[] { x[..n], x[n..count] }).ToArray();
        var w = halves.Average(Variance);
        var b = n * Variance([.. halves.Select(x => x.Average())]);
        var variances = chains.Select(x => Variance(x[..count])).ToArray();
        var ratio = Math.Sqrt(variances.Max() / variances.Min());
        Assert.Equal(EstimateStatus.Available, result.Status);
        Assert.Equal(count, result.Prefix);
        Assert.Equal(Math.Sqrt(((n - 1) * w + b) / (n * w)), result.SplitRHat!.Value, 12);
        Assert.Equal(ratio, result.ScaleRatio!.Value, 12);
    }
}
