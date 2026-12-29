// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>A scalar log target and its derivative in unconstrained parameter coordinates.</summary>
public interface ILogDensity
{
    /// <summary>Gets the total number of unconstrained coordinates.</summary>
    int CoordinateCount { get; }

    /// <summary>Writes the whole gradient. The spans must be disjoint and of length CoordinateCount.</summary>
    /// <remarks>
    /// Return a finite log density and finite derivatives at a valid position. If a position is
    /// outside the domain or cannot be evaluated, return negative infinity and fill the gradient
    /// with NaN. Incorrect lengths and overlapping buffers are argument errors.
    /// </remarks>
    double Evaluate(ReadOnlySpan<double> position, Span<double> gradient);
}
