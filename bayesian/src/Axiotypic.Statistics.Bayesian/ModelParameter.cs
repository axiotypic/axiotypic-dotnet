// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// A parameter of a compiled model and the place of its unconstrained coordinates. Coefficients retain their design
/// schema and column labels.
/// </summary>
/// <remarks>
/// In a starting vector, this block begins at the zero-based <see cref="Offset"/> and
/// uses <see cref="Length"/> consecutive entries. Use <see cref="TransformAt"/> to check
/// the scale of each entry, especially for coefficients with different priors. For
/// <see cref="ParameterTransform.StickBreaking"/>, the dimension describes the reported proportions.
/// The length counts the coordinates, one fewer per group than the proportions.
/// </remarks>
public sealed record ModelParameter(string Name, int Offset, int Length, Dimension? Dimension,
    ParameterTransform Transform, DesignSchema? Schema)
{
    internal GroupIndex? ProportionGroups { get; init; }
    internal int ValueCount => Transform == ParameterTransform.StickBreaking ? Dimension!.Length : Length;
    internal Support[]? ColumnSupports { get; init; }
    internal Interval? Bounds { get; init; }

    /// <summary>Gets the lower bound for <see cref="ParameterTransform.ScaledLogit"/>, otherwise null.</summary>
    public double? LowerBound => Bounds?.Lower;
    /// <summary>Gets the upper bound for <see cref="ParameterTransform.ScaledLogit"/>, otherwise null.</summary>
    public double? UpperBound => Bounds?.Upper;

    /// <summary>Returns the transform of one zero-based element, in schema order for coefficients.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The element is outside the block.</exception>
    public ParameterTransform TransformAt(int element) => SupportAt(element).Transform;

    /// <summary>Returns the lower bound of one element with a scaled logit, otherwise null.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The element is outside the block.</exception>
    public double? LowerBoundAt(int element) => SupportAt(element).Bounds?.Lower;

    /// <summary>Returns the upper bound of one element with a scaled logit, otherwise null.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The element is outside the block.</exception>
    public double? UpperBoundAt(int element) => SupportAt(element).Bounds?.Upper;

    // The name of the element in a summary of draws.
    internal string ElementName(int element) =>
        VariableDraws.ElementLabel(Schema, Dimension, Length, element) is { } label ? $"{Name}[{label}]" : Name;

    internal Support SupportAt(int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, Length);
        return ColumnSupports?[element] ?? new Support(Transform, Bounds);
    }
}
