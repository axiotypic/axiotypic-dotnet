// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// A kernel whose expanded expression is too large for the direct row routines.
// Delay compilation until evaluation, so appending a term never rebuilds the prefix.
internal sealed class PlannedKernel(Kernel left, Kernel right, bool product, CompositeKernel.Size size)
    : CompositeKernel(left, right, product, size)
{
    private KernelPlan? _plan;

    private KernelPlan Plan => Volatile.Read(ref _plan) ?? LazyInitializer.EnsureInitialized(ref _plan, Compile);

    private KernelPlan Compile() => new(this);

    internal override bool CanBeNegative => Plan.CanBeNegative;

    internal override double Maximum => Plan.Maximum;

    // For signed terms the plan resolves any cancellation before returning a value.
    // There is no remaining error from rounding the individual terms for Cancels to test.
    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Plan.Evaluate(x, y, 0);

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Plan.Evaluate(x, y, CompensatedSum.ScaledPower);

    internal override bool TryGetVariance(out ExactProductSum variance) => Plan.TryGetVariance(out variance);

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0) => Plan.Expand(x, y, weightPower);
}
