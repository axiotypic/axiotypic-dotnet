// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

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
    /// Gets the distance from zero that holds a value of the distribution with probability <paramref name="level"/>. It
    /// is the value times the factor.
    /// </summary>
    public (double Value, double Factor) Get(double level)
    {
        var last = _last;
        if (last is null || last.Level != level)
        {
            var (value, factor) = Calculate(level);
            _last = last = new Result(level, value, factor);
        }

        return (last.Value, last.Factor);
    }

    private (double Value, double Factor) Calculate(double level)
    {
        if (level >= 0.5)
        {
            // 1 - level is exact here.
            return (_distribution.UpperQuantile(0.5 * (1.0 - level)), 1.0);
        }

        // 1 - level loses the digits of a small level. The square of t has an F distribution, and the square of a
        // normal value a chi-squared distribution.
        if (level >= 1e-10)
        {
            var square = double.IsPositiveInfinity(degreesOfFreedom)
                ? new ChiSquaredDistribution(1.0).Quantile(level)
                : new FDistribution(1.0, degreesOfFreedom).Quantile(level);
            return (Math.Sqrt(square), 1.0);
        }

        // The density is flat this close to zero, and the square could be too small for a double.
        return (level, 0.5 / _distribution.Density(0.0));
    }

    private sealed record Result(double Level, double Value, double Factor);
}
