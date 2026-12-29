// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// A parameter of a compiled model and the place of its unconstrained coordinates. Coefficients retain their design
/// schema and column labels.
/// </summary>
public sealed record ModelParameter(string Name, int Offset, int Length, Dimension? Dimension,
    ParameterTransform Transform, DesignSchema? Schema)
{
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

    internal Support SupportAt(int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, Length);
        return ColumnSupports?[element] ?? new Support(Transform, Bounds);
    }
}
