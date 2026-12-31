// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One continuous observation, known exactly or only to lie between two inclusive limits.</summary>
/// <remarks>Equal limits specify an exact measurement. The default value means an exact zero.</remarks>
public readonly record struct ValueRange
{
    /// <summary>Records a finite value.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public ValueRange(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        Lower = Upper = value;
    }

    /// <summary>Records an interval. One limit may be infinite in the direction of the open end.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The limits are unordered, both infinite or include NaN.</exception>
    public ValueRange(double lower, double upper)
    {
        if (!(lower < double.PositiveInfinity))
        {
            throw new ArgumentOutOfRangeException(nameof(lower));
        }

        if (!(upper >= lower) || (!double.IsFinite(lower) && !double.IsFinite(upper)))
        {
            throw new ArgumentOutOfRangeException(nameof(upper));
        }

        Lower = lower;
        Upper = upper;
    }

    /// <summary>Records an exact finite measurement.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public static ValueRange Exactly(double value) => new(value);

    /// <summary>Records a value at or above a finite lower limit.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not finite.</exception>
    public static ValueRange Above(double lower) => double.IsFinite(lower)
        ? new(lower, double.PositiveInfinity)
        : throw new ArgumentOutOfRangeException(nameof(lower));

    /// <summary>Records a value at or below a finite upper limit.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not finite.</exception>
    public static ValueRange Below(double upper) => double.IsFinite(upper)
        ? new(double.NegativeInfinity, upper)
        : throw new ArgumentOutOfRangeException(nameof(upper));

    /// <summary>Gets the lower limit, or negative infinity for an open end.</summary>
    public double Lower { get; }

    /// <summary>Gets the upper limit, or positive infinity for an open end.</summary>
    public double Upper { get; }

    /// <summary>Returns whether a finite value, such as a simulated measurement, falls in this range.</summary>
    public bool Contains(double value) => double.IsFinite(value) && value >= Lower && value <= Upper;
}
