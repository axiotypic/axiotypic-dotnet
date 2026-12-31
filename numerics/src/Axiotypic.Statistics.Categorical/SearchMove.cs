// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>One attempted term or edge change, in canonical candidate order.</summary>
public sealed record SearchMove
{
    internal SearchMove(int parent, TableTerm term, bool addition, string reason) =>
        (Parent, Term, Addition, Reason) = (parent, term, addition, reason);

    /// <summary>Gets the zero-based index of the preceding accepted move, or −1 at the starting model.</summary>
    public int Parent { get; }

    /// <summary>Gets the term, or the edge whose deletion also removes its supersets.</summary>
    public TableTerm Term { get; }

    /// <summary>Gets whether the move adds a term.</summary>
    public bool Addition { get; }

    /// <summary>Gets whether this move was taken.</summary>
    public bool Accepted { get; internal init; }

    /// <summary>Gets the decision, including exclusions, failures and ties.</summary>
    public string Reason { get; internal init; }

    /// <summary>Gets the comparison with the parent, if eligible.</summary>
    public ChiSquaredTestResult? Test { get; internal init; }

    /// <summary>Gets the change in AIC or Cₚ, or the candidate deviance for a threshold search.</summary>
    public double? Criterion { get; internal init; }

    /// <summary>Gets the applicable cutoff, when there is one.</summary>
    public double? Cutoff { get; internal init; }
}
