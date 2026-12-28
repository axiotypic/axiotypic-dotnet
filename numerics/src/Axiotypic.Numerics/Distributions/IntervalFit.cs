// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics.Distributions;

/// <summary>The steps that distributions share when they are fitted to a range with a known probability.</summary>
/// <remarks>The exceptions name the parameters <c>lower</c>, <c>upper</c> and <c>level</c>, so callers must too.</remarks>
internal static class IntervalFit
{
    private const double SmallestShape = ContinuousDistribution.SmallestShape;
    private const double LargestShape = ContinuousDistribution.LargestShape;

    // Two units in the last place, so the search ends when it can no longer improve the shape.
    private static readonly ScalarSolverOptions s_options = new()
    {
        AbsoluteTolerance = 0.0,
        RelativeTolerance = 2.0 * DoubleConstants.MachineEpsilon,
    };

    /// <summary>Checks a range whose ends must be inside the limits of a distribution.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    public static void Validate(double lower, double upper, double level, double minimum, double maximum)
    {
        ValidateEnd(lower, minimum, maximum, nameof(lower));
        ValidateEnd(upper, minimum, maximum, nameof(upper));

        if (upper <= lower)
        {
            throw new ArgumentOutOfRangeException(nameof(upper), upper, "The upper end must be above the lower one.");
        }

        StudentTInference.ValidateLevel(level);
    }

    /// <summary>Gets the middle of a range without overflow.</summary>
    public static double GetCenter(double lower, double upper)
    {
        var sum = lower + upper;
        return double.IsInfinity(sum) ? (0.5 * lower) + (0.5 * upper) : 0.5 * sum;
    }

    /// <summary>Gets the normal or t scale that fits a central range.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The scale is zero or infinite.</exception>
    public static double GetScale(double lower, double upper, double level, HalfStudentTDistribution? student = null)
    {
        var width = upper - lower;
        var (distance, units) = GetDistance(level, student);
        double scale;

        if (width < 2.0 * DoubleConstants.SmallestNormal)
        {
            // Half the width can round to zero even when the scale is near one.
            scale = width * units / (2.0 * distance);
        }
        else
        {
            var halfWidth = double.IsInfinity(width) ? (0.5 * upper) - (0.5 * lower) : 0.5 * width;
            scale = halfWidth * units / distance;

            if (double.IsInfinity(distance) && student is not null)
            {
                // A t quantile can exceed the largest double. Use the smallest scale and split it into
                // two equal factors to keep the intermediate product in range.
                var root = Math.ScaleB(1.0, -537);
                var tiny = new HalfStudentTDistribution(student.DegreesOfFreedom, double.Epsilon);
                scale = halfWidth * root / tiny.Quantile(level) * root;
            }
        }

        return scale > 0.0 && double.IsFinite(scale)
            ? scale
            : throw new ArgumentOutOfRangeException(
                nameof(level), level, "No distribution in the range of a double has this level for these ends.");
    }

    /// <summary>Gets the distance from the center of a standard normal or t distribution, multiplied by units.</summary>
    public static (double Distance, double Units) GetDistance(double level, HalfStudentTDistribution? student = null)
    {
        // At a tiny level the density is flat to double precision. Scale the level before finding the distance
        // so that even the smallest level retains all its digits.
        var units = level < 1e-300 ? 1L << 60 : 1.0;
        var probability = level * units;
        return (student?.Quantile(probability) ?? NormalFunctions.MagnitudeWithin(probability), units);
    }

    /// <summary>Gets both ends even when the product alone overflows.</summary>
    public static (double Lower, double Upper) GetRange(double center, double scale, double distance)
    {
        return (Math.FusedMultiplyAdd(-distance, scale, center), Math.FusedMultiplyAdd(distance, scale, center));
    }

    /// <summary>
    /// Gets the standard deviation of a normal distribution whose range for a level has a given width. It is only an
    /// estimate, and never so large that its square overflows.
    /// </summary>
    public static double GetSpread(double width, double level)
    {
        return Math.Min(0.5 * width / NormalFunctions.MagnitudeWithin(level), 1e150);
    }

    /// <summary>
    /// Gets the logarithm of a tail over the one it should be. A tail too small for a normal number counts as the smallest
    /// one, so the result is finite.
    /// </summary>
    public static double LogRatioOfTails(double tail, double target)
    {
        return Math.Log(Math.Max(tail, DoubleConstants.SmallestNormal) / target);
    }

    public static double ClampShape(double value) => Math.Clamp(value, SmallestShape, LargestShape);

    /// <summary>Gets whether a shape is inside the range and not at either end of it, where a search stops.</summary>
    public static bool IsInside(double shape) => shape is > SmallestShape and < LargestShape;

    /// <summary>
    /// Gets whether a distribution has the right probability beyond both ends of a range, apart from rounding. A search
    /// that stops at the limit of a shape has either found the answer there or missed it.
    /// </summary>
    public static bool Fits(ContinuousDistribution distribution, double lower, double upper, double tail)
    {
        return IsRight(lower, distribution.CumulativeProbability(lower))
            && IsRight(upper, distribution.UpperProbability(upper));

        bool IsRight(double end, double actual)
        {
            // The end is rounded too, and a narrow distribution magnifies that.
            var condition = Math.Exp(Math.Log(end) + distribution.LogDensity(end)) / tail;
            return Math.Abs(actual - tail) <= tail * (1e-12 + (8.0 * DoubleConstants.MachineEpsilon * condition));
        }
    }

    /// <summary>
    /// Finds the shape at which a function that falls as the shape rises is zero. If that is outside the range of a
    /// shape, this gives the nearest end.
    /// </summary>
    /// <param name="falling">The function, whose values are finite.</param>
    /// <param name="start">An estimate of the shape. The closer it is, the shorter the search.</param>
    public static double SolveShape(Func<double, double> falling, double start)
    {
        // This starts with small steps because the estimate is usually close, and it is squared each time.
        var factor = 1.1;
        var low = ClampShape(start);
        var high = low;
        var value = falling(low);

        if (value > 0.0)
        {
            for (; value > 0.0; value = falling(high))
            {
                if (high == LargestShape)
                {
                    return high;
                }

                low = high;
                high = Math.Min(high * factor, LargestShape);
                factor *= factor;
            }
        }
        else
        {
            for (; value < 0.0; value = falling(low))
            {
                if (low == SmallestShape)
                {
                    return low;
                }

                high = low;
                low = Math.Max(low / factor, SmallestShape);
                factor *= factor;
            }
        }

        return low == high ? low : RootFinding.Brent(falling, low, high, s_options).X;
    }

    /// <summary>Gets the exception for a range that no shape fits.</summary>
    public static ArgumentOutOfRangeException NoFit(double upper)
    {
        return new ArgumentOutOfRangeException(
            nameof(upper), upper, "The ends are too close together, or too far apart, for this distribution.");
    }

    private static void ValidateEnd(double value, double minimum, double maximum, string name)
    {
        if (!(value > minimum && value < maximum))
        {
            throw new ArgumentOutOfRangeException(name, value,
                double.IsInfinity(minimum) ? "The value must be finite."
                    : double.IsInfinity(maximum) ? "The value must be positive and finite."
                    : "The value must be between 0 and 1.");
        }
    }
}
