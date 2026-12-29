// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

public sealed partial class ModelGraph
{
    /// <summary>Checks what summing over all axes outside a proposed margin preserves.</summary>
    /// <param name="retain">One or more distinct original table axes to keep.</param>
    /// <param name="effects">The exact sets of axes to contrast, or none to check the restricted model.</param>
    /// <returns>A decision for the bound experiment. The result does not retain either input array.</returns>
    /// <remarks>
    /// With no effects, checks whether the marginal means still follow the hierarchy restricted to the retained
    /// axes. With effects, checks only whether each contrast of log means across all axes of that effect is the
    /// same in every dropped stratum and in the margin, holding the other retained axes fixed. For two axes this
    /// is a log odds ratio. An absent interaction can be checked too. Neither result tests the observed counts.
    /// </remarks>
    /// <exception cref="ArgumentException">The margin is empty, repeats an axis or uses another table's axis,
    /// or an effect uses an axis outside the margin.</exception>
    public CollapsePlan PlanCollapse(TableAxis[] retain, params Generator[] effects)
    {
        var kept = Resolve(retain, nameof(retain));
        ArgumentNullException.ThrowIfNull(effects);
        var requested = new BigInteger[effects.Length];
        for (var i = 0; i < effects.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(effects[i], nameof(effects));
            requested[i] = Resolve(effects[i].Axes, nameof(effects), _all ^ kept);
        }

        if (Spec.Sample.FixedAxes.Any(axis => (kept & Bit(_positions[axis])).IsZero))
            return new(CollapseStatus.Unknown, "The margin would pool profiles whose totals were fixed separately.");
        if (Spec.Sample.ActiveCells.Length != Spec.Table.Counts.Length)
            return new(CollapseStatus.Unknown, "A structural zero or an empty fixed profile limits the support.");
        if (Spec.Table.Axes.Any(axis => axis.LevelCount == 1))
            return new(CollapseStatus.Unknown, "A single level does not define a contrast.");
        if (Spec.Offset is { } offset && offset.Values.ContainsAnyExcept(offset.Values[0]))
            return new(CollapseStatus.Unknown, "A varying offset may introduce associations outside the hierarchy.");

        // Summing out one connected component adds a function of just its retained neighbors to the log mean.
        // For the whole model this function must fit in one generator (Asmussen and Edwards, theorem 2.3,
        // https://doi.org/10.1093/biomet/70.3.567). A contrast cancels it if even one contrast axis is absent.
        var remaining = _all ^ kept;
        while (!remaining.IsZero)
        {
            var component = Reachable(Bit(First(remaining)), remaining);
            remaining ^= component;
            var boundary = BigInteger.Zero;
            foreach (var i in Members(component))
                boundary |= _neighbors[i] & kept;

            if (effects.Length == 0 && !_terms.Contains(boundary))
                return new(CollapseStatus.NotGuaranteed, "Pooling can introduce an interaction outside the model.",
                    Axes(boundary));
            for (var i = 0; i < requested.Length; i++)
            {
                if ((boundary & requested[i]) == requested[i])
                    return new(CollapseStatus.NotGuaranteed, "A dropped component touches every axis of this effect.",
                        Axes(boundary), effects[i]);
            }
        }

        return new(CollapseStatus.Preserved, effects.Length == 0
            ? "Every dropped component has a boundary in the hierarchy."
            : "Each dropped component misses at least one axis of every requested effect.");
    }
}
