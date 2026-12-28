// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record ProgressCost(double Milliseconds, long AllocatedBytes);

internal sealed record ProgressTrial(string Model, NutsOptions Settings, bool MonitorFirst, ProgressCost Control,
    ProgressCost Monitored, long Publications, long MonitorBytes, double ReadMicroseconds, long BytesPerRead,
    ProvisionalAgreement Provisional, Score[] FinalScores, int Divergences, int DepthHits)
{
    internal static ProgressTrial Measure(Target target, NutsOptions options, bool monitorFirst)
    {
        var token = CancellationToken.None;
        var model = target.Model;
        var first = Run(monitorFirst);
        var second = Run(!monitorFirst);
        var control = monitorFirst ? second : first;
        var monitored = monitorFirst ? first : second;
        if (!Fit.SameChains(control.Sample, monitored.Sample))
        {
            throw new InvalidOperationException("The monitor changed the draws, tuning or diagnostics.");
        }

        using var original = new MemoryStream();
        using var observed = new MemoryStream();
        control.Sample.Record!.Save(original);
        monitored.Sample.Record!.Save(observed);
        if (!original.ToArray().AsSpan().SequenceEqual(observed.ToArray()))
        {
            throw new InvalidOperationException("The monitor changed the saved record.");
        }

        var monitor = monitored.Progress!;
        var snapshot = monitor.Read();
        if (snapshot.Status != SamplingStatus.Completed || snapshot.Chains.Any(c => c.Retained != options.Draws))
        {
            throw new InvalidOperationException("Incomplete progress after sampling.");
        }

        // Isolate polling from the sampler timings and measure a full read with every chain present.
        const int Reads = 10000;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.GetTimestamp();
        for (var i = 0; i < Reads; i++)
        {
            snapshot = monitor.Read();
        }

        var micros = Stopwatch.GetElapsedTime(clock).TotalMicroseconds / Reads;
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / Reads;
        var posterior = monitored.Sample.ToPosterior(token);
        var scores = Array.ConvertAll(target.Quantities, q => Score.Measure(q, posterior[q.Name].ByChain()));
        return new(target.Name, options, monitorFirst, control.Cost, monitored.Cost, snapshot.Chains.Sum(c => c.Sequence),
            monitored.MonitorBytes, micros, bytes, snapshot.Provisional, scores, posterior.Divergences,
            posterior.MaximumDepthHits);

        (NutsSample Sample, NutsProgress? Progress, long MonitorBytes, ProgressCost Cost) Run(bool enabled)
        {
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            var local = GC.GetAllocatedBytesForCurrentThread();
            var progress = enabled ? new NutsProgress(options.Chains) : null;
            var monitorBytes = GC.GetAllocatedBytesForCurrentThread() - local;
            var run = progress is null
                ? NutsSampler.SampleRecorded(model, options, cancellationToken: token)
                : NutsSampler.SampleMonitored(model, options, progress, cancellationToken: token);
            var time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var total = GC.GetTotalAllocatedBytes(precise: true) - before;
            if (!run.Succeeded)
            {
                throw new InvalidOperationException("The comparison fit failed.", run.Failure);
            }

            return (run.Sample, progress, monitorBytes, new(time, total));
        }
    }
}
