// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record StopCost(double LaunchMicroseconds, double StopMicroseconds, int LaterCalls);

internal sealed record CompletionTrial(string Model, NutsOptions Settings, int First, ProgressCost Control,
    ProgressCost Direct, ProgressCost Scheduled, ProgressCost Operation, int Divergences, int DepthHits,
    StopCost ControlStop, StopCost DirectStop, StopCost ScheduledStop, StopCost OperationStop)
{
    // The application owns this scheduling decision. Always enter the sampler, even for a stop while queued,
    // so that the monitor can report cancellation. Copy both levels before the caller can reuse its arrays.
    internal static async Task<SamplingRun> Schedule(ILogDensity target, NutsOptions options, SamplingProgress progress,
        double[][]? initialPositions, CancellationToken cancellationToken)
    {
        var starts = initialPositions is null ? null : Array.ConvertAll(initialPositions, row => (double[])row.Clone());
        return await Task.Run(() => NutsSampler.SampleRecorded(target, options, starts, progress, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    internal static async Task<CompletionTrial> MeasureAsync(Target target, NutsOptions options, int first)
    {
        using var stop = new CancellationTokenSource();
        var model = target.Model;
        var starts = Enumerable.Range(0, options.Chains).Select(_ => new double[model.CoordinateCount]).ToArray();
        var costs = new ProgressCost[4];
        var runs = new SamplingRun[4];
        for (var i = 0; i < costs.Length; i++)
        {
            var path = (first + i) % costs.Length;
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            SamplingProgress? monitor = null;
            SamplingOperation? operation = null;
            switch (path)
            {
                case 0:
                    runs[path] = NutsSampler.SampleRecorded(model, options, starts, stop.Token);
                    break;
                case 1:
                    monitor = new SamplingProgress(options.Chains);
                    runs[path] = NutsSampler.SampleRecorded(model, options, starts, monitor, stop.Token);
                    break;
                case 2:
                    monitor = new SamplingProgress(options.Chains);
                    runs[path] = await Schedule(model, options, monitor, starts, stop.Token).ConfigureAwait(false);
                    break;
                default:
                    operation = SamplingOperation.Start(model, options, starts, stop.Token);
                    runs[path] = await operation.Completion.ConfigureAwait(false);
                    break;
            }

            var elapsed = Stopwatch.GetElapsedTime(start);
            costs[path] = new(elapsed.TotalMilliseconds, GC.GetTotalAllocatedBytes(precise: true) - before);
            if (path != 0)
            {
                var final = monitor?.Read() ?? operation!.ReadProgress();
                if (final.Status != SamplingStatus.Completed ||
                    final.Chains.Any(c => c.Warmup != options.Warmup || c.Retained != options.Draws))
                {
                    throw new InvalidOperationException("The last snapshot omitted completed work.");
                }
            }
        }

        var sample = runs[0].Sample ?? throw new InvalidOperationException("Control failed.", runs[0].Failure);
        var record = Save(runs[0]);
        foreach (var run in runs.Skip(1))
        {
            if (!run.Succeeded || !Fit.SameChains(sample, run.Sample) || !record.AsSpan().SequenceEqual(Save(run)))
            {
                throw new InvalidOperationException("Progress changed a draw, diagnostic, tuning value or record.");
            }
        }

        var posterior = sample.ToPosterior(stop.Token);
        var stops = new StopCost[costs.Length];
        for (var i = 0; i < stops.Length; i++)
        {
            var path = (first + i) % stops.Length;
            stops[path] = await InterruptAsync(model, options, starts, path).ConfigureAwait(false);
        }

        return new(target.Name, options, first, costs[0], costs[1], costs[2], costs[3], posterior.Divergences,
            posterior.MaximumDepthHits, stops[0], stops[1], stops[2], stops[3]);

        static byte[] Save(SamplingRun run)
        {
            using var file = new MemoryStream();
            run.Record.Save(file);
            return file.ToArray();
        }
    }

    // Wrapping a compiled model changes how it can share spare workers. Keep this separate from the timed fits.
    private static async Task<StopCost> InterruptAsync(ILogDensity model, NutsOptions options, double[][] starts,
        int path)
    {
        using var stop = new CancellationTokenSource();
        var probe = new StopProbe(model, stop);
        var launched = Stopwatch.GetTimestamp();
        try
        {
            switch (path)
            {
                case 0:
                    NutsSampler.SampleRecorded(probe, options, starts, stop.Token);
                    break;
                case 1:
                    NutsSampler.SampleRecorded(probe, options, starts, new SamplingProgress(options.Chains), stop.Token);
                    break;
                case 2:
                    await Schedule(probe, options, new SamplingProgress(options.Chains), starts, stop.Token).ConfigureAwait(false);
                    break;
                default:
                    await SamplingOperation.Start(probe, options, starts, stop.Token).Completion.ConfigureAwait(false);
                    break;
            }

            throw new InvalidOperationException("Canceled sampling returned a result.");
        }
        catch (OperationCanceledException error) when (error.CancellationToken == stop.Token)
        {
            var elapsed = Stopwatch.GetElapsedTime(probe.Requested);
            return new(Stopwatch.GetElapsedTime(launched, probe.Entered).TotalMicroseconds,
                elapsed.TotalMicroseconds, probe.LaterCalls);
        }
    }

    private sealed class StopProbe(ILogDensity model, CancellationTokenSource stop) : ILogDensity
    {
        private int _calls;
        private int _later;
        internal int LaterCalls => Volatile.Read(ref _later);
        internal long Entered { get; private set; }
        internal long Requested { get; private set; }

        public int CoordinateCount
        {
            get
            {
                // The sampler first asks for the dimension on entry, before it starts the chains.
                if (Entered == 0)
                {
                    Entered = Stopwatch.GetTimestamp();
                }

                return model.CoordinateCount;
            }
        }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            // Another worker might enter between call 64 and Cancel. Count only entries after the request.
            if (stop.IsCancellationRequested)
            {
                Interlocked.Increment(ref _later);
            }
            else if (Interlocked.Increment(ref _calls) == 64)
            {
                Requested = Stopwatch.GetTimestamp();
                stop.Cancel();
            }

            return model.Evaluate(position, gradient);
        }
    }
}
