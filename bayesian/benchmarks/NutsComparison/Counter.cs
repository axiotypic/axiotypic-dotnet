// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Use one counter per worker. Count before calling even if the target throws.
internal sealed class Counter(ILogDensity target) : ILogDensity
{
    public int CoordinateCount => target.CoordinateCount;
    internal long Calls { get; private set; }
    internal long NonfiniteCalls { get; private set; }

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        Calls++;
        var value = target.Evaluate(position, gradient);
        if (!double.IsFinite(value) || gradient.ContainsAnyExceptInRange(-double.MaxValue, double.MaxValue))
        {
            NonfiniteCalls++;
        }

        return value;
    }
}
