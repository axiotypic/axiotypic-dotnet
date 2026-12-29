// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The result of checking a proposed margin under the original sampling plan.</summary>
public sealed class CollapsePlan
{
    internal CollapsePlan(CollapseStatus status, string reason, IReadOnlyList<TableAxis>? boundary = null,
        Generator? effect = null)
    {
        Status = status;
        Reason = reason;
        Boundary = boundary ?? [];
        Effect = effect;
    }

    /// <summary>Gets whether the model guarantees the requested collapse.</summary>
    public CollapseStatus Status { get; }

    /// <summary>Gets the reason for the decision.</summary>
    public string Reason { get; }

    /// <summary>Gets the retained neighbors of a dropped component that defeats the guarantee, otherwise empty.</summary>
    public IReadOnlyList<TableAxis> Boundary { get; }

    /// <summary>Gets a requested effect at risk of changing, or null for a model check or when none was found.</summary>
    public Generator? Effect { get; }
}
