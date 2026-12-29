// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A refit in bootstrap stream order or jackknife omission order.</summary>
/// <remarks>
/// A resample can leave out an entire category and make its coefficient impossible to estimate.
/// Check <see cref="Succeeded"/> before indexing <see cref="Estimates"/>.
/// </remarks>
public sealed class PairsBootstrapReplicate
{
    private readonly double[]? _estimates;

    internal PairsBootstrapReplicate(FitStatus? status, double[]? estimates)
        => (Status, _estimates) = (status, estimates);

    /// <summary>Gets the fit status, or null when arithmetic failed before a fit was available.</summary>
    public FitStatus? Status { get; }
    /// <summary>Whether the refit and all requested estimates succeeded.</summary>
    public bool Succeeded => _estimates is not null;
    /// <summary>Gets the estimates in label order, empty when the replicate failed.</summary>
    public ReadOnlySpan<double> Estimates => _estimates;

    internal void Replace(int index, double estimate) => _estimates?[index] = estimate;
}
