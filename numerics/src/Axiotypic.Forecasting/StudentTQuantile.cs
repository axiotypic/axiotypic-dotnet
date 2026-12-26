// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Forecasting;

/// <summary>
/// The central quantile of a Student t distribution, or of a normal one for infinite degrees of freedom. It keeps the
/// last result, because the periods of a forecast share the distribution and mostly the level.
/// </summary>
internal sealed class StudentTQuantile(double degreesOfFreedom)
{
    private readonly ContinuousDistribution _distribution = double.IsPositiveInfinity(degreesOfFreedom)
        ? NormalDistribution.Standard
        : new StudentTDistribution(degreesOfFreedom);

    // One immutable object, so that threads which share a forecast can at worst repeat the calculation.
    private Result? _last;

    /// <summary>
    /// Gets the distance from zero that holds a value of the distribution with probability <paramref name="level"/>.
    /// </summary>
    public Scaled Get(double level)
    {
        var last = _last;
        if (last is null || last.Level != level)
        {
            _last = last = new Result(level, StudentTInference.GetCentralQuantile(_distribution, level));
        }

        return last.Quantile;
    }

    private sealed record Result(double Level, Scaled Quantile);
}
