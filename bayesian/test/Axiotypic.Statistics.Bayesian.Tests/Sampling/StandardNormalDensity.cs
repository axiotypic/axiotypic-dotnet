// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Independent standard normal coordinates without a constant, for tests of the sampler alone.</summary>
internal sealed class StandardNormalDensity(int coordinateCount = 1) : ILogDensity
{
    public int CoordinateCount => coordinateCount;
    internal int Calls { get; private set; }

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        Calls++;
        var value = 0.0;
        for (var i = 0; i < position.Length; i++)
        {
            gradient[i] = -position[i];
            value -= 0.5 * position[i] * position[i];
        }

        return value;
    }
}
