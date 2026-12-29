// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The reference population encoded with the predictor transformations of one study.</summary>
/// <remarks>
/// Use the study rows in <see cref="Specification"/> for fitting and the reference rows in
/// <see cref="Design"/> for prediction. This lets studies with different mixes of participants
/// report a prediction for the same mix of trials.
/// </remarks>
public sealed class BoundPopulation
{
    private readonly AnalysisPlan _plan;

    internal BoundPopulation(AnalysisPlan plan, RegressionSpec specification, DesignMatrix design, ProfileSupport[] support)
    {
        _plan = plan;
        Specification = specification;
        Design = design;
        Support = ImmutableCollectionsMarshal.AsImmutableArray(support);
    }

    /// <summary>Gets the population shared by the studies.</summary>
    public PopulationTarget Target => _plan.Population!;

    /// <summary>Gets the study specification to fit.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets one row per cell in plan order, using the transformations learned from the study.</summary>
    public DesignMatrix Design { get; }

    /// <summary>Gets the evidence for each cell in the study, in plan order.</summary>
    public IReadOnlyList<ProfileSupport> Support { get; }

    /// <summary>Gets whether any cell lies outside the observed ranges.</summary>
    public bool IsExtrapolation => Support.Any(cell => !cell.IsObserved);

    /// <summary>Checks that two predictions would refer to the same response, inputs, units and population.</summary>
    /// <exception cref="ArgumentException">The plans disagree on the quantity to predict.</exception>
    public void RequireSameTarget(BoundPopulation other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (PlanDifference.Find(_plan, other._plan).FirstOrDefault(change =>
            change.Part is PlanPart.Population or PlanPart.Unit or PlanPart.Input or PlanPart.Response) is { } difference)
        {
            throw new ArgumentException($"The population targets differ. {difference}", nameof(other));
        }
    }
}
