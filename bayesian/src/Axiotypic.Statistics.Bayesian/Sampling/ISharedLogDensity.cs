// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>A target that can use several workers for one evaluation. Their number does not change the result.</summary>
internal interface ISharedLogDensity : IDiagnosedLogDensity
{
    /// <summary>Gets whether more than one worker can make an evaluation faster.</summary>
    bool RepaysWorkers { get; }

    double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, int workers, out Rejection rejection);
}
