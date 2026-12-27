// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Sampling;

namespace Axiotypic.Bayesian.Comparison;

// A segment runs from one step search to the next. The transition that triggers a new search
// contributes no optimizer update. The final segment ends at the frozen step.
internal sealed record Segment(int Updates, double Final, int? SettledAt)
{
    internal static Segment Measure(ReadOnlySpan<StepUpdate> updates)
    {
        var final = updates[^1].Estimate!.Value;
        var first = updates.Length;
        while (first > 0 && updates[first - 1].Estimate is double step
            && step >= final / 1.2 && step <= final * 1.2)
        {
            first--;
        }

        return new(updates.Length, final, updates.Length - first >= 5 ? first + 1 : null);
    }
}

internal sealed record ChainTuning(double WarmupAcceptance, double RetainedAcceptance, Segment[] Segments);

// One study per fit. Only the independent, single-worker replay logs the paths.
internal sealed class StepStudy(StepOptimizer optimizer)
{
    internal StepOptimizer Optimizer { get; } = optimizer;
    internal List<StepUpdate[]> Paths { get; } = [];
    internal List<ChainTuning> Chains { get; } = [];

    internal void Record(NutsChain chain, List<StepUpdate> observations)
    {
        var path = observations.ToArray();
        var segments = new List<Segment>();
        var start = 0;
        for (var i = 0; i < path.Length; i++)
        {
            if (path[i].Estimate is null)
            {
                segments.Add(Segment.Measure(path.AsSpan(start, i - start)));
                start = i + 1;
            }
        }

        segments.Add(Segment.Measure(path.AsSpan(start)));
        if (segments.Count != chain.MassUpdates + 1 || segments[^1].Final != chain.StepSize)
        {
            throw new InvalidOperationException("The tuning trace differs from the recorded warm-up.");
        }

        var acceptance = 0.0;
        foreach (var draw in chain.Diagnostics)
        {
            acceptance += draw.MeanAcceptance;
        }

        Paths.Add(path);
        Chains.Add(new(chain.WarmupMeanAcceptance, acceptance / chain.Diagnostics.Length, [.. segments]));
    }
}
