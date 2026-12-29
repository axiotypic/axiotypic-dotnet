// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Evaluates a compiled model with a share of the workers that the running chains leave free.</summary>
/// <remarks>
/// The share grows when a chain finishes. It can change at any time, because the number of workers does not change
/// a value or a gradient.
/// </remarks>
internal sealed class SpareWorkerTarget(CompiledModel model, int limit) : IDiagnosedLogDensity
{
    // The starting points are drawn one at a time, so the first evaluations can use every worker.
    private int _running = 1;

    public int CoordinateCount => model.CoordinateCount;

    /// <summary>Gets the workers for the next evaluation. The value is one when every chain has finished.</summary>
    internal int Workers => Volatile.Read(ref _running) is > 0 and var running ? Math.Max(1, limit / running) : 1;

    internal void Start(int chains) => Volatile.Write(ref _running, chains);

    internal void Finish() => Interlocked.Decrement(ref _running);

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient) => Evaluate(position, gradient, out _);

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, out Rejection rejection) =>
        model.Evaluate(position, gradient, Workers, out rejection);
}
