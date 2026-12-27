// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A bounded list of inclusion-minimal adjustment formulas and an exact answer about existence.</summary>
public sealed class AdjustmentSets
{
    internal AdjustmentSets(IReadOnlyList<AdjustmentFormula> sets, bool hasAdjustmentSet, bool isComplete,
        AdjustmentReport report)
    {
        Sets = sets;
        HasAdjustmentSet = hasAdjustmentSet;
        IsComplete = isComplete;
        Report = report;
    }

    /// <summary>Gets the read-only list of checked formulas, including the empty set when it is valid.</summary>
    public IReadOnlyList<AdjustmentFormula> Sets { get; }

    /// <summary>Gets whether adjustment is possible, even when the result limit is zero.</summary>
    public bool HasAdjustmentSet { get; }

    /// <summary>Gets whether the question is supported and the list contains every minimal set.</summary>
    public bool IsComplete { get; }

    /// <summary>Gets the reason for an unsupported question or absence of observed sets, and any advisories.</summary>
    public AdjustmentReport Report { get; }
}
