// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;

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
    public override string ToString() => $"{PlanText.Escape(MethodId)}: {Result}. {Describe(CultureInfo.InvariantCulture)}";

    internal string Describe(IFormatProvider provider) =>
        Effects.Count == 0 ? $"The status was {Original.Status}, and it is {Replay.Status} in the replay."
            : Effects.Any(effect => effect.Original.Kind != effect.Replay.Kind || effect.Original.Level != effect.Replay.Level)
                ? "An estimate has another kind or another level of its interval."
            : Effects.Max(effect => effect.LargestDifference) is 0 ? "The numbers are equal."
            : string.Create(provider, $"The largest difference is {Effects.Max(effect => effect.LargestDifference):R}.");

    /// <summary>One mismatch decides. Without one, a single open question leaves the whole open.</summary>
    internal static ReplayResult Combine(IEnumerable<ReplayResult> results)
    {
        var all = results.ToHashSet();
        return all.Contains(ReplayResult.Mismatch) ? ReplayResult.Mismatch
            : all.Contains(ReplayResult.Inconclusive) ? ReplayResult.Inconclusive : ReplayResult.Match;
    }
}
