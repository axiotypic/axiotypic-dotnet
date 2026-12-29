// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Compares the numbers in a record with those of a replay on the same rows. It never changes.</summary>
/// <remarks>
/// A match shows that the calculation gives these numbers again. It does not show that the plan is a good one, or that a new
/// study would find the same effect.
/// </remarks>
public sealed class ReplayComparison
{
    private ReplayComparison(RunRecord original, RunRecord replay, double? tolerance)
    {
        Original = original;
        Replay = replay;
        Tolerance = tolerance;
        IsSameEnvironment = original.Environment.IsSameAs(replay.Environment);
        Methods = ImmutableCollectionsMarshal.AsImmutableArray(original.Outcomes.Zip(replay.Outcomes,
            (first, second) => new ReplayedMethod(first, second, IsSameEnvironment, tolerance)).ToArray());
        Result = ReplayedMethod.Combine(Methods.Select(method => method.Result));
    }

    /// <summary>Gets the earlier record.</summary>
    public RunRecord Original { get; }

    /// <summary>Gets the record of the replay.</summary>
    public RunRecord Replay { get; }

    /// <summary>Gets the largest difference to accept between two environments, or null if the caller gave none.</summary>
    public double? Tolerance { get; }

    /// <summary>Gets whether every fact in <see cref="RunRecord.Environment"/> is the same in both records.</summary>
    /// <remarks>
    /// Two computers with the same facts can still differ, for example in a library of the operating system. The facts also do
    /// not say how many threads a method used.
    /// </remarks>
    public bool IsSameEnvironment { get; }

    /// <summary>Gets one comparison for each method, in the order of the plan.</summary>
    public IReadOnlyList<ReplayedMethod> Methods { get; }

    /// <summary>Gets the result for all methods together.</summary>
    /// <remarks>
    /// One method with a mismatch makes this a mismatch. Without one, a method with no answer makes it
    /// <see cref="ReplayResult.Inconclusive"/>.
    /// </remarks>
    public ReplayResult Result { get; }

    /// <summary>Compares the estimates and the intervals of each method.</summary>
    /// <remarks>
    /// <para>
    /// In the same environment, the same calculation should give the same numbers, so any difference is a mismatch and the
    /// tolerance is not used. In another environment, the last digits can differ for no important reason. Say then how large a
    /// difference you accept. Without a tolerance, such a difference is <see cref="ReplayResult.Inconclusive"/>.
    /// </para>
    /// <para>
    /// The comparison leaves out <see cref="ReportedEffect.Details"/> and <see cref="MethodOutcome.Details"/>, because they can
    /// have values that change in every run, such as a time.
    /// </para>
    /// </remarks>
    /// <param name="original">The earlier record.</param>
    /// <param name="replay">The record of a run from <see cref="RunRequest.Replay"/>, or of another run with the same plan, rows
    /// and seed.</param>
    /// <param name="tolerance">The largest difference to accept in an estimate or an end of its interval, on the scale of the
    /// estimand. It applies to every method. If methods need different ones, compare once for each.</param>
    /// <exception cref="ArgumentException">The two records do not have the same plan, study, rows and seed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is negative or not finite.</exception>
    public static ReplayComparison Compare(RunRecord original, RunRecord replay, double? tolerance = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(replay);
        if (tolerance is { } most && !(double.IsFinite(most) && most >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be finite and not negative.");
        }

        var problem = PlanDifference.Find(original.Plan, replay.Plan).Count > 0 ? "plan"
            : original.StudyId != replay.StudyId ? "study"
            : original.Revision != replay.Revision ? "version of the data"
            : original.Fingerprint != replay.Fingerprint ? "rows"
            : original.Request.Seed != replay.Request.Seed ? "seed" : null;
        return problem is null ? new ReplayComparison(original, replay, tolerance)
            : throw new ArgumentException($"The two records do not have the same {problem}. Start a replay with RunRequest.Replay.", nameof(replay));
    }

    /// <summary>Lists the result of each method, and both environments unless everything matches.</summary>
    /// <remarks>The text has one line for each, in English and in the same form in every culture.</remarks>
    public override string ToString()
    {
        var lines = Methods.Select(method => method.ToString());
        return string.Join('\n', Result == ReplayResult.Match ? lines
            : lines.Append($"Environment of the record: {Original.Environment}").Append($"Environment of the replay: {Replay.Environment}"));
    }
}
