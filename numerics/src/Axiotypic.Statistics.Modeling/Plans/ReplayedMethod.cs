// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What one method did in a run and in its replay. It never changes.</summary>
public sealed class ReplayedMethod
{
    internal ReplayedMethod(MethodOutcome original, MethodOutcome replay, bool isSameEnvironment, double? tolerance)
    {
        Original = original;
        Replay = replay;
        var bothSucceeded = original.Status == MethodStatus.Succeeded && replay.Status == MethodStatus.Succeeded;
        ReplayedEffect[] effects = bothSucceeded
            ? [.. original.Effects.Zip(replay.Effects, (first, second) => new ReplayedEffect(first, second, isSameEnvironment, tolerance))] : [];
        Effects = ImmutableCollectionsMarshal.AsImmutableArray(effects);
        Result = bothSucceeded ? Combine(effects.Select(effect => effect.Result)) : ReplayResult.Inconclusive;
    }

    /// <summary>Gets the name of the method in the plan.</summary>
    public string MethodId => Original.MethodId;

    /// <summary>Gets the outcome in the earlier record.</summary>
    public MethodOutcome Original { get; }

    /// <summary>Gets the outcome in the record of the replay.</summary>
    public MethodOutcome Replay { get; }

    /// <summary>Gets one comparison for each estimand of the method, or none unless the method succeeded in both runs.</summary>
    public IReadOnlyList<ReplayedEffect> Effects { get; }

    /// <summary>Gets whether every estimate of the method agrees.</summary>
    /// <remarks>It is <see cref="ReplayResult.Inconclusive"/> if the method gave no estimate in one run or in both.</remarks>
    public ReplayResult Result { get; }

    /// <summary>Gives the name, the result and what it rests on, in English and in the same form in every culture.</summary>
    public override string ToString() => $"{PlanText.Escape(MethodId)}: {Result}. {Describe(ContentOptions.Default)}";

    internal RichText Describe(ContentOptions options)
    {
        if (Effects.Count == 0)
        {
            return options.Text($"The status was {Original.Status}, and it is {Replay.Status} in the replay.");
        }

        if (Effects.Any(effect => effect.Original.Kind != effect.Replay.Kind || effect.Original.Level != effect.Replay.Level))
        {
            return "An estimate has another kind or another level of its interval.";
        }

        var difference = Effects.Max(effect => effect.LargestDifference);
        return difference == 0 ? "The numbers are equal." : options.Text($"The largest difference is {difference:R}.");
    }

    /// <summary>One mismatch decides. Without one, a single open question leaves the whole open.</summary>
    internal static ReplayResult Combine(IEnumerable<ReplayResult> results)
    {
        var all = results.ToHashSet();
        return all.Contains(ReplayResult.Mismatch) ? ReplayResult.Mismatch
            : all.Contains(ReplayResult.Inconclusive) ? ReplayResult.Inconclusive : ReplayResult.Match;
    }
}
