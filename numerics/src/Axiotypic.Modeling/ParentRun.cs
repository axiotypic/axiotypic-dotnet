// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>The earlier run that a study replicates, and why the two studies are independent. It never changes.</summary>
/// <remarks>
/// It says which rows and random numbers the earlier run had, so that a check can look for the same ones. It has none of the
/// estimates. Keep it as private as the data, as with a <see cref="RunRecord"/>.
/// </remarks>
public sealed class ParentRun
{
    private readonly MethodSpec[] _randomized;

    /// <param name="plan">The plan of the earlier run.</param>
    /// <param name="studyId">The name of its study.</param>
    /// <param name="revision">The name of the version of its data.</param>
    /// <param name="seed">Its seed.</param>
    /// <param name="rowFingerprint">The hash of its rows.</param>
    /// <param name="observedCellFingerprint">The hash of its cells, or null if the plan has no grid.</param>
    /// <param name="randomized">The methods that started and draw random numbers, in the order of the plan.</param>
    /// <param name="evidence">Why the two studies are independent.</param>
    /// <param name="planChange">Why the later study has another plan, or null.</param>
    internal ParentRun(AnalysisPlan plan, string studyId, string revision, ulong seed, string rowFingerprint,
        string? observedCellFingerprint, MethodSpec[] randomized, string evidence, PlanChange? planChange)
    {
        Plan = plan;
        StudyId = studyId;
        Revision = revision;
        Seed = seed;
        RowFingerprint = rowFingerprint;
        ObservedCellFingerprint = observedCellFingerprint;
        Evidence = PlanText.Escape(evidence);
        PlanChange = planChange;
        Streams = ImmutableCollectionsMarshal.AsImmutableArray(randomized.Select(method => method.FindStreams(seed)!).ToArray());
        _randomized = randomized;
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
    public IReadOnlyList<PhiloxStreamRange> Streams { get; }

    /// <summary>Gets why the two studies are independent, in the words of the person who made the request.</summary>
    /// <remarks>Nothing checks this statement. Each control character is an escape, such as \u000A for a line feed.</remarks>
    public string Evidence { get; }

    /// <summary>Gets the plan of the earlier run. The later study can have another one only if <see cref="PlanChange"/> says why.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets why the later study has another plan, or null if it has the same one.</summary>
    public PlanChange? PlanChange { get; }

    /// <summary>Gets the names of the methods in <see cref="Streams"/>.</summary>
    internal IEnumerable<string> RandomizedMethodIds => _randomized.Select(method => method.Id);

    /// <summary>Finds each method that would draw some of the same random numbers as a method of the earlier run.</summary>
    internal IEnumerable<(MethodSpec Method, MethodSpec Earlier)> FindOverlaps(AnalysisPlan plan, ulong seed)
    {
        if (seed != Seed)
        {
            yield break;
        }

        // Every method uses run 0 from job 0, so the first one with the same operation is a match. A file can name many methods.
        var earlier = _randomized.ToLookup(method => method.Streams!.Operation);
        foreach (var method in plan.Methods)
        {
            if (method.FindStreams(seed) is { } streams &&
                earlier[streams.Operation].FirstOrDefault(other => other.FindStreams(Seed)!.Intersect(streams) is not null) is { } match)
            {
                yield return (method, match);
            }
        }
    }

    /// <summary>Copies the earlier run with a reason for another plan.</summary>
    internal ParentRun With(PlanChange change) =>
        new(Plan, StudyId, Revision, Seed, RowFingerprint, ObservedCellFingerprint, _randomized, Evidence, change);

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
