// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The estimates that a method gave for one estimand in a run and in its replay. It never changes.</summary>
public sealed class ReplayedEffect
{
    internal ReplayedEffect(ReportedEffect original, ReportedEffect replay, bool isSameEnvironment, double? tolerance)
    {
        Original = original;
        Replay = replay;
        Result = original.Kind != replay.Kind || original.Level != replay.Level ? ReplayResult.Mismatch
            : LargestDifference == 0 ? ReplayResult.Match
            : isSameEnvironment ? ReplayResult.Mismatch
            : tolerance is not { } most ? ReplayResult.Inconclusive
            : LargestDifference <= most ? ReplayResult.Match : ReplayResult.Mismatch;
    }

    /// <summary>Gets the estimate in the earlier record.</summary>
    public ReportedEffect Original { get; }

    /// <summary>Gets the estimate in the record of the replay.</summary>
    public ReportedEffect Replay { get; }

    /// <summary>Gets the new estimate minus the earlier one.</summary>
    public double EstimateDifference => Replay.Estimate - Original.Estimate;

    /// <summary>Gets the new lower end of the interval minus the earlier one.</summary>
    public double LowerDifference => Replay.Lower - Original.Lower;

    /// <summary>Gets the new upper end of the interval minus the earlier one.</summary>
    public double UpperDifference => Replay.Upper - Original.Upper;

    /// <summary>Gets the largest absolute change among the estimate and its two interval endpoints.</summary>
    public double LargestDifference =>
        Math.Max(Math.Abs(EstimateDifference), Math.Max(Math.Abs(LowerDifference), Math.Abs(UpperDifference)));

    /// <summary>Gets whether the two estimates and their intervals agree.</summary>
    /// <remarks>Another kind of estimate or another level of the interval is a mismatch, whatever the numbers are.</remarks>
    public ReplayResult Result { get; }
}
