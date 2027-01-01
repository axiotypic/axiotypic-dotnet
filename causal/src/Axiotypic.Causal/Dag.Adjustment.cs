// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed partial class Dag
{
    /// <summary>
    /// Asks whether adjustment or the front-door rule identifies the total effect of the treatment on the outcome.
    /// A latent endpoint gives an unsupported question whose report names the endpoint.
    /// </summary>
    /// <exception cref="ArgumentNullException">An endpoint is null.</exception>
    /// <exception cref="ArgumentException">An endpoint is foreign or the two endpoints coincide.</exception>
    public TotalEffectQuestion TotalEffect(DagVariable treatment, DagVariable outcome)
    {
        IndexOf(treatment);
        IndexOf(outcome);
        if (treatment == outcome)
        {
            throw new ArgumentException("The endpoints must be distinct.", nameof(outcome));
        }

        return new(this, treatment, outcome);
    }

    // Hide only the first arrow of each causal path. The remaining lists and the topological order
    // are immutable and can be shared with the original snapshot. Arrows still lists the hidden ones, because
    // searches never read it, and copying it would more than double the cost of a question about a large graph.
    internal Dag WithoutCausalArrows(DagVariable treatment, DagVariable?[] toOutcome)
    {
        if (toOutcome[treatment.Index] is null)
        {
            return this;
        }

        var parents = (IReadOnlyList<DagVariable>[])_parents.Clone();
        var children = (IReadOnlyList<DagVariable>[])_children.Clone();
        foreach (var child in Children(treatment))
        {
            if (toOutcome[child.Index] is not null)
            {
                parents[child.Index] = [.. Parents(child).Where(parent => parent != treatment)];
            }
        }

        children[treatment.Index] = [.. Children(treatment).Where(child => toOutcome[child.Index] is null)];
        return new(Variables, parents, children, TopologicalOrder, Arrows);
    }
}
