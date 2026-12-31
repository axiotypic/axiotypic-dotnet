// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The value of one linear function of the coefficients of a boundary fit, or the reason why it has none.</summary>
/// <remarks>There is no standard error. The usual large-sample theory needs a positive expected count in every cell.</remarks>
public sealed class BoundaryEstimate
{
    internal BoundaryEstimate(BoundaryEstimateStatus status, double? value) => (Status, Value) = (status, value);

    /// <summary>Gets whether the function has a finite value.</summary>
    public BoundaryEstimateStatus Status { get; }

    /// <summary>Gets the value without any offset, or null unless <see cref="Status"/> is
    /// <see cref="BoundaryEstimateStatus.Finite"/>.</summary>
    public double? Value { get; }
}
