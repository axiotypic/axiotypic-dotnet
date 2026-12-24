// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>What a forecast says about one future number: the value of a period, or the total of several.</summary>
public abstract class ForecastValue
{
    /// <summary>Records the forecast as a single number.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not finite.</exception>
    protected ForecastValue(double point)
    {
        if (!double.IsFinite(point))
        {
            throw new ArgumentOutOfRangeException(nameof(point), point, "The forecast must be finite.");
        }

        Point = point;
    }

    /// <summary>Gets the forecast as a single number, which a test on past data compares with the outcome.</summary>
    public double Point { get; }

    /// <summary>Creates a forecast that is a single number with no range.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="point"/> is not finite.</exception>
    public static ForecastValue FromPoint(double point) => new PointForecastValue(point);

    /// <summary>
    /// Creates a forecast whose error, divided by its standard error, has a Student t distribution.
    /// </summary>
    /// <param name="point">The forecast as a single number, at the middle of every range.</param>
    /// <param name="standardError">The estimated standard deviation of the error. Zero gives a range of no width.</param>
    /// <param name="degreesOfFreedom">How much data the standard error rests on. Infinity gives a normal
    /// distribution.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="point"/> is not finite,
    /// <paramref name="standardError"/> is negative or not finite, or <paramref name="degreesOfFreedom"/> is neither
    /// infinity nor from 0.01 to 1e15.</exception>
    public static ForecastValue FromStudentT(double point, double standardError, double degreesOfFreedom)
        => new StudentTForecastValue(point, standardError, degreesOfFreedom);

    /// <summary>Gets a range that should hold the outcome with a given probability.</summary>
    /// <param name="level">The probability, such as 0.9 for a range that should hold 90 of 100 outcomes. It must be
    /// between 0 and 1.</param>
    /// <returns>The ends of the range. Both are NaN if the forecast has no range. An end that is too large for a
    /// <see cref="double"/> is infinite.</returns>
    /// <remarks>The probability holds only as far as the assumptions of the method do.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetInterval(double level)
    {
        ThrowIfInvalidLevel(level);

        return GetIntervalCore(level);
    }

    /// <summary>Gets the range for a level between 0 and 1, or NaN for both ends if there is none.</summary>
    protected abstract (double Lower, double Upper) GetIntervalCore(double level);

    internal static void ThrowIfInvalidLevel(double level)
    {
        if (level is not (> 0.0 and < 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be between 0 and 1.");
        }
    }

    private sealed class PointForecastValue(double point) : ForecastValue(point)
    {
        protected override (double Lower, double Upper) GetIntervalCore(double level) => (double.NaN, double.NaN);
    }

    private sealed class StudentTForecastValue : ForecastValue
    {
        private readonly double _standardError;
        private readonly ContinuousDistribution _distribution;

        public StudentTForecastValue(double point, double standardError, double degreesOfFreedom)
            : base(point)
        {
            if (!(standardError >= 0.0 && double.IsFinite(standardError)))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(standardError), standardError, "The standard error must be zero or more, and finite.");
            }

            _standardError = standardError;
            _distribution = double.IsPositiveInfinity(degreesOfFreedom)
                ? NormalDistribution.Standard
                : new StudentTDistribution(degreesOfFreedom);
        }

        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            // The quantile can be infinite for a level next to 1, and infinity times zero is NaN.
            var reach = _standardError == 0.0
                ? 0.0
                : _distribution.UpperQuantile(0.5 * (1.0 - level)) * _standardError;

            return (Point - reach, Point + reach);
        }
    }
}
