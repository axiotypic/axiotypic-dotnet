// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The earlier run that a study replicates, and why the two studies are independent. It never changes.</summary>
/// <remarks>
/// It says which rows and random numbers the earlier run had, so that a check can look for the same ones. It has none of the
/// estimates. Keep it as private as the data, as with a <see cref="RunRecord"/>.
/// </remarks>
public sealed class ParentRun
{
    private readonly MethodSpec[] _started;

    /// <param name="plan">The plan of the earlier run.</param>
    /// <param name="studyId">The name of its study.</param>
    /// <param name="revision">The name of the version of its data.</param>
    /// <param name="seed">Its seed.</param>
    /// <param name="rowFingerprint">The hash of its rows.</param>
    /// <param name="observedCellFingerprint">The hash of its cells, or null if the plan has no grid.</param>
    /// <param name="started">The methods that started, in the order of the plan.</param>
    /// <param name="evidence">Why the two studies are independent.</param>
    /// <param name="planChange">Why the later study has another plan, or null.</param>
    internal ParentRun(AnalysisPlan plan, string studyId, string revision, ulong seed, string rowFingerprint,
        string? observedCellFingerprint, MethodSpec[] started, string evidence, PlanChange? planChange)
    {
        Plan = plan;
        StudyId = studyId;
        Revision = revision;
        Seed = seed;
        RowFingerprint = rowFingerprint;
        ObservedCellFingerprint = observedCellFingerprint;
        Evidence = PlanText.ForRecord(evidence);
        PlanChange = planChange;
        Streams = ImmutableCollectionsMarshal.AsImmutableArray(started.Select(method => method.FindStreams(seed)).OfType<PhiloxStreamRange>().ToArray());
        _started = started;
    }

    /// <summary>Gets the name of the earlier study.</summary>
    public string StudyId { get; }

    /// <summary>Gets the name of the version of its data.</summary>
    public string Revision { get; }

    /// <summary>Gets the seed of the earlier run.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the <see cref="RunRecord.RowFingerprint"/> of the earlier run.</summary>
    public string RowFingerprint { get; }

    /// <summary>Gets the <see cref="RunRecord.ObservedCellFingerprint"/> of the earlier run, or null if its plan has no grid.</summary>
    public string? ObservedCellFingerprint { get; }

    /// <summary>Gets the random streams of each method that started, in the order of <see cref="Plan"/>.</summary>
    /// <remarks>It leaves out a method that draws no random numbers, and one whose streams are unknown.</remarks>
    public IReadOnlyList<PhiloxStreamRange> Streams { get; }

    /// <summary>Gets why the two studies are independent, in the words of the person who made the request.</summary>
    /// <remarks>Nothing checks this statement. Each control character is an escape, such as \u000A for a line feed.</remarks>
    public string Evidence { get; }

    /// <summary>Gets the plan of the earlier run. The later study can have another one only if <see cref="PlanChange"/> says why.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets why the later study has another plan, or null if it has the same one.</summary>
    public PlanChange? PlanChange { get; }

    /// <summary>Gets the methods that started, in the order of <see cref="Plan"/>.</summary>
    internal IReadOnlyList<MethodSpec> StartedMethods => _started;

    /// <summary>Gets the names of the methods that started, in the order of <see cref="Plan"/>.</summary>
    internal IEnumerable<string> StartedMethodIds => _started.Select(method => method.Id);

    /// <summary>Finds each method that would draw some of the same random numbers as a method of the earlier run, or that could.</summary>
    /// <returns>One item at most for each method of the later plan, in its order: the method, the earlier one, and the issue.</returns>
    internal IEnumerable<(MethodSpec Method, MethodSpec Earlier, RunIssueCode Code)> FindStreamIssues(AnalysisPlan plan, ulong seed) =>
        FindStreamIssues(_started, Seed, plan, seed);

    /// <summary>Compares the random numbers of a later run with those of the methods that started in an earlier one.</summary>
    internal static IEnumerable<(MethodSpec Method, MethodSpec Earlier, RunIssueCode Code)> FindStreamIssues(IReadOnlyList<MethodSpec> started,
        ulong earlierSeed, AnalysisPlan plan, ulong seed)
    {
        // A file can name many methods, so look each one up. Every method uses run 0 from job 0, so the first one with the same
        // operation is a match.
        var byOperation = started.Where(method => method.Streams is not null).ToLookup(method => method.Streams!.Operation);
        var byId = started.ToDictionary(method => method.Id, StringComparer.Ordinal);
        var firstRandomized = started.FirstOrDefault(method => method.IsRandomized);
        var firstUnknown = started.FirstOrDefault(method => method is { IsRandomized: true, Streams: null });
        foreach (var method in plan.Methods)
        {
            if (seed == earlierSeed && method.FindStreams(seed) is { } streams &&
                byOperation[streams.Operation].FirstOrDefault(other => other.FindStreams(earlierSeed)!.Intersect(streams) is not null) is { } match)
            {
                yield return (method, match, RunIssueCode.StreamOverlap);
                continue;
            }

            // Unknown streams can be those of any seed, so another seed does not help.
            var earlier = !method.IsRandomized ? null : method.Streams is null ? firstRandomized : firstUnknown;

            // One of the two plans must be wrong about a method that is random in only one of them.
            if (earlier is null && byId.TryGetValue(method.Id, out var same) && same.Kind == method.Kind && same.IsRandomized != method.IsRandomized)
            {
                earlier = same;
            }

            if (earlier is not null)
            {
                yield return (method, earlier, RunIssueCode.StreamIdentityUnknown);
            }
        }
    }

    /// <summary>Copies the earlier run with a reason for another plan.</summary>
    internal ParentRun With(PlanChange change) =>
        new(Plan, StudyId, Revision, Seed, RowFingerprint, ObservedCellFingerprint, _started, Evidence, change);

    /// <summary>Finds a fact about the earlier run that differs in a record, or returns null if the record can be that run.</summary>
    internal string? FindMismatch(RunRecord record) =>
        record.StudyId != StudyId ? "study"
        : record.Revision != Revision ? "version of the data"
        : record.Request.Seed != Seed ? "seed"
        : record.RowFingerprint != RowFingerprint || record.ObservedCellFingerprint != ObservedCellFingerprint ? "data"
        : PlanDifference.Find(Plan, record.Plan).Count > 0 ? "plan"
        : StartedMethodIds.SequenceEqual(record.Outcomes.Where(outcome => outcome.HasStarted).Select(outcome => outcome.MethodId), StringComparer.Ordinal)
            ? null : "list of methods that started";

    /// <summary>Whether a copy of the earlier study would have the same fingerprint of its cells under a later plan.</summary>
    /// <param name="plan">The later plan.</param>
    /// <param name="differences">What differs between the two plans.</param>
    internal static bool CanCompareCells(AnalysisPlan plan, IReadOnlyList<PlanDifference> differences)
    {
        // The hash has the groups and the numbers as the study gave them, so a new center or coding does not change it.
        return plan.Sample is { GroupColumn: { } group, ValueColumn: { } value } && differences.All(difference => difference.Part switch
        {
            PlanPart.Response => false,
            PlanPart.Sample => difference.Field == "key",
            PlanPart.Unit => difference.Name != value,
            PlanPart.Input when difference.Name == group => difference.Field is "coding" or "reference",
            PlanPart.Input when difference.Name == value => difference.Field is "center" or "divisor",
            _ => true,
        });
    }

    /// <summary>Compares the fingerprints of a later study with those of the earlier one.</summary>
    /// <param name="rowFingerprint">The hash of the rows of the later study.</param>
    /// <param name="observedCellFingerprint">The hash of its cells, or null if its plan has no grid.</param>
    /// <param name="canCompareCells">The answer of <see cref="CanCompareCells"/>.</param>
    /// <returns>The issue that they give, or null if the counts differ.</returns>
    internal RunIssueCode? FindReuse(string rowFingerprint, string? observedCellFingerprint, bool canCompareCells) =>
        rowFingerprint == RowFingerprint || (observedCellFingerprint is not null && observedCellFingerprint == ObservedCellFingerprint)
            ? RunIssueCode.SuspectedReuse
            : canCompareCells ? null : RunIssueCode.ReuseNotChecked;
}
