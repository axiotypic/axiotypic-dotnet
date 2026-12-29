// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Why a replication has another plan than the earlier run. It never changes.</summary>
/// <remarks>Use <see cref="PlanDifference.Find"/> to list what differs.</remarks>
public sealed class PlanChange
{
    internal PlanChange(PlanChangeKind kind, string reason) => (Kind, Reason) = (kind, PlanText.ForRecord(reason));

    /// <summary>Gets when the plan was changed.</summary>
    public PlanChangeKind Kind { get; }

    /// <summary>Gets why the plan was changed, in the words of the person who made the request.</summary>
    /// <remarks>Nothing checks this statement. Each control character is an escape, such as \u000A for a line feed.</remarks>
    public string Reason { get; }
}
