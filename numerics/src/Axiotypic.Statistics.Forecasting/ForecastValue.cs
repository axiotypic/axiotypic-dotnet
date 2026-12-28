// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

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

        return new StudentTForecastValue(
            point, new Scaled(standardError, 0).Normalize(), new StudentTQuantile(degreesOfFreedom));
    }

    /// <summary>
    /// Creates a Student t forecast whose standard error can be too large or too small for a <see cref="double"/>. The
    /// value beside its power of two must be of ordinary size. The values of one forecast can share a quantile.
    /// </summary>
    internal static ForecastValue FromStudentT(double point, Scaled standardError, StudentTQuantile quantile)
        => new StudentTForecastValue(point, standardError, quantile);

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

    /// <summary>Tries to get a range that should hold the outcome with a given probability.</summary>
    /// <param name="level">The probability, greater than 0 and less than 1.</param>
    /// <param name="interval">The ends returned by <see cref="GetInterval"/>. Both are NaN if there is no range.</param>
    /// <returns><see langword="true"/> if the forecast has a range, even if its ends are equal or an end is infinite.
    /// A forecast that gives only a point returns <see langword="false"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not between 0 and 1.</exception>
    public bool TryGetInterval(double level, out (double Lower, double Upper) interval)
    {
        interval = GetInterval(level);

        return !double.IsNaN(interval.Lower) && !double.IsNaN(interval.Upper);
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

    private sealed class StudentTForecastValue(double point, Scaled standardError, StudentTQuantile central)
        : ForecastValue(point)
    {
        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            if (standardError.Value == 0.0)
            {
                return (Point, Point);
            }

            var (quantile, exponent) = central.Get(level);

            return double.IsInfinity(quantile)
                ? (double.NegativeInfinity, double.PositiveInfinity)
                : (GetEnd(-quantile), GetEnd(quantile));

            // The product can be out of range where the end is not, so round only the end.
            double GetEnd(double signed)
            {
                var end = new ExactProductSum();
                end.AddProduct(Point, 1.0);
                end.AddProduct(signed, standardError.Value, exponent + standardError.Exponent);

                return end.GetSum();
            }
        }
    }
}
