// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What a <see cref="PublicReport"/> says about the earlier run that a study replicates. It never changes.</summary>
/// <remarks>It has no fingerprints and no estimates. A replication needs the <see cref="RunRecord"/> of the earlier run, so ask its owner for that.</remarks>
public sealed class PublicParentRun
{
    private readonly MethodSpec[] _started;

    internal PublicParentRun(AnalysisPlan plan, string studyId, string revision, ulong seed, MethodSpec[] started, string? evidence,
        PlanChangeKind? planChangeKind, string? planChangeReason)
    {
        _started = started;
        Plan = plan;
        StudyId = studyId;
        Revision = revision;
        Seed = seed;
        Evidence = evidence;
        PlanChangeKind = planChangeKind;
        PlanChangeReason = planChangeReason;
    }

    /// <summary>Gets the plan of the earlier run. It is the plan of the report if nothing changed.</summary>
    /// <remarks>Use <see cref="PlanDifference.Find"/> to list what differs.</remarks>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets the name of the earlier study.</summary>
    public string StudyId { get; }

    /// <summary>Gets the name of the version of its data.</summary>
    public string Revision { get; }

    /// <summary>Gets its seed. Two runs with the same seed can draw the same random numbers.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the names of its methods that started, in the order of <see cref="Plan"/>. Only these can have drawn random numbers.</summary>
    public IReadOnlyList<string> StartedMethodIds => [.. _started.Select(method => method.Id)];

    internal IReadOnlyList<MethodSpec> StartedMethods => _started;

    /// <summary>Gets why the two studies are independent, or null if the report leaves that out.</summary>
    public string? Evidence { get; }

    /// <summary>Gets when the plan was changed, or null if both runs have the same plan.</summary>
    public PlanChangeKind? PlanChangeKind { get; }

    /// <summary>Gets why the plan was changed, or null if it was not or if the report leaves that out.</summary>
    public string? PlanChangeReason { get; }
}
