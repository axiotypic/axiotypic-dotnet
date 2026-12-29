// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>A function that returns the log density and its gradient at a proposed position.</summary>
/// <remarks>
/// Each coordinate can range over the real line. The gradient lists the partial derivatives in coordinate
/// order. For example, a standard normal target can return −x² / 2 with gradient −x. Adding a constant
/// independent of the position leaves sampling unchanged.
/// </remarks>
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
