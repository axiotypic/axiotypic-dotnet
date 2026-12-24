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
    {
        if (!(standardError >= 0.0 && double.IsFinite(standardError)))
        {
            throw new ArgumentOutOfRangeException(
                nameof(standardError), standardError, "The standard error must be zero or more, and finite.");
        }

        return new StudentTForecastValue(point, new Scaled(standardError, 0).Normalize(), degreesOfFreedom);
    }

    /// <summary>
    /// Creates a Student t forecast whose standard error can be too large or too small for a <see cref="double"/>. The
    /// value beside its power of two must be of ordinary size.
    /// </summary>
    internal static ForecastValue FromStudentT(double point, Scaled standardError, double degreesOfFreedom)
        => new StudentTForecastValue(point, standardError, degreesOfFreedom);

    /// <summary>Gets a range that should hold the outcome with a given probability.</summary>
    /// <param name="level">The probability, such as 0.9 for a range that should hold 90 of 100 outcomes. It must be
    /// between 0 and 1.</param>
    /// <returns>The ends of the range. Both are NaN if the forecast has no range. An end that is too large for a
    /// <see cref="double"/> is infinite. So is each end if the point of the t distribution for the level is too large for
    /// one, which takes fewer than one degree of freedom.</returns>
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
        private readonly Scaled _standardError;
        private readonly double _degreesOfFreedom;
        private readonly ContinuousDistribution _distribution;

        public StudentTForecastValue(double point, Scaled standardError, double degreesOfFreedom)
            : base(point)
        {
            _standardError = standardError;
            _degreesOfFreedom = degreesOfFreedom;
            _distribution = double.IsPositiveInfinity(degreesOfFreedom)
                ? NormalDistribution.Standard
                : new StudentTDistribution(degreesOfFreedom);
        }

        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            if (_standardError.Value == 0.0)
            {
                return (Point, Point);
            }

            // The distance from the point to each end is quantile * factor * 2^exponent.
            var quantile = GetCentralQuantile(level, out var factor);
            factor *= _standardError.Value;

            return double.IsInfinity(quantile)
                ? (double.NegativeInfinity, double.PositiveInfinity)
                : (GetEnd(-quantile), GetEnd(quantile));

            // The product can be out of range where the end is not, so round only the end.
            double GetEnd(double signed)
            {
                var end = new ExactProductSum();
                end.AddProduct(Point, 1.0);
                end.AddProduct(signed, factor, _standardError.Exponent);

                return end.GetSum();
            }
        }

        /// <summary>
        /// Gets the distance from zero that holds a value of the distribution with probability <paramref name="level"/>.
        /// It is the result times <paramref name="factor"/>.
        /// </summary>
        private double GetCentralQuantile(double level, out double factor)
        {
            factor = 1.0;
            if (level >= 0.5)
            {
                // 1 - level is exact here.
                return _distribution.UpperQuantile(0.5 * (1.0 - level));
            }

            // 1 - level loses the digits of a small level. The square of t has an F distribution, and the square of a
            // normal value a chi-squared distribution.
            if (level >= 1e-10)
            {
                return Math.Sqrt(double.IsPositiveInfinity(_degreesOfFreedom)
                    ? new ChiSquaredDistribution(1.0).Quantile(level)
                    : new FDistribution(1.0, _degreesOfFreedom).Quantile(level));
            }

            // The density is flat this close to zero, and the square could be too small for a double.
            factor = 0.5 / _distribution.Density(0.0);

            return level;
        }
    }
}
