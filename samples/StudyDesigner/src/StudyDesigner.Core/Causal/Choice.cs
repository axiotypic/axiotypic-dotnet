// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>A choice of variables to adjust for, and what an analysis with it finds.</summary>
public sealed record Choice
{
    /// <summary>The variables, in the order of the graph.</summary>
    public required ImmutableArray<int> Adjusted { get; init; }

    /// <summary>Why the analysis is biased. It is empty if the analysis answers the question.</summary>
    public required ImmutableArray<ChoiceFault> Faults { get; init; }

    /// <summary>Whether the analysis answers the question. This depends on the arrows only, and not on their effects.</summary>
    public bool IsValid => Faults.IsEmpty;

    /// <summary>What the analysis finds in a very large study. It is not a number if no data can have the effects.</summary>
    public double Finds { get; init; } = double.NaN;

    /// <summary>The standard error of the planned study, times the square root of its size.</summary>
    public double Spread { get; init; } = double.NaN;

    /// <summary>The chance that the planned study finds a significant effect with the sign of <see cref="Finds"/>.</summary>
    public double Power { get; init; } = double.NaN;

    /// <summary>The size that a valid analysis needs for the target power, or null if there is none.</summary>
    public int? PeopleNeeded { get; init; }
}
