// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// The protocol selects Adam's final step policy and the settling rule for both optimizers.
internal enum StepProtocol
{
    Smoothed,
    Final,
}

internal sealed record StepSegment(int FirstTransition, int Updates, double InitialStep, double FinalEstimate,
    int? SettledAt)
{
    // A null result distinguishes a short or unstable suffix from an immediate success.
    internal static StepSegment Measure(int first, ReadOnlySpan<WarmupStep> updates,
        StepProtocol protocol = StepProtocol.Smoothed)
    {
        var final = updates[^1].SmoothedStepSize!.Value;
        var minimum = protocol == StepProtocol.Final ? 5 : 10;
        bool Settled(double step) => protocol == StepProtocol.Final
            ? step >= final / 1.2 && step <= final * 1.2
            : step / final is >= 0.8 and <= 1.25;
        var start = updates.Length;
        while (start > 0 && updates[start - 1].SmoothedStepSize is double step && Settled(step))
        {
            start--;
        }

        return new(first, updates.Length, updates[0].StepSize, final,
            updates.Length - start >= minimum ? start + 1 : null);
    }
}

internal sealed record ChainTuning(int Chain, double WarmupAcceptance, double RetainedAcceptance,
    StepSegment[] Segments, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WarmupStep[]? Path);

internal sealed class StepTrial(bool adam, bool includePaths, StepProtocol protocol = StepProtocol.Smoothed)
{
    internal StepFactory? Optimizer { get; } = adam ? (initial, target) => new DiscountedAdam(initial, target, protocol) : null;
    internal List<ChainTuning> Chains { get; } = [];

    internal void Record(NutsChain chain, WarmupStep[] path)
    {
        var segments = new List<StepSegment>();
        var first = 0;
        for (var i = 0; i < path.Length; i++)
        {
            // The last transition on an old metric triggers a search instead of an optimizer update.
            if (path[i].SmoothedStepSize is null)
            {
                segments.Add(StepSegment.Measure(first + 1, path.AsSpan(first, i - first), protocol));
                first = i + 1;
            }
        }

        segments.Add(StepSegment.Measure(first + 1, path.AsSpan(first), protocol));
        if (segments.Count != chain.MassUpdates + 1 || segments[^1].FinalEstimate != chain.StepSize)
        {
            throw new InvalidOperationException("The tuning path does not reproduce the recorded restarts and frozen step.");
        }

        var acceptance = 0.0;
        foreach (var draw in chain.Diagnostics)
        {
            acceptance += draw.MeanAcceptance;
        }

        Chains.Add(new(chain.Index, chain.WarmupMeanAcceptance, acceptance / chain.Diagnostics.Length,
            [.. segments], includePaths ? path : null));
    }
}
