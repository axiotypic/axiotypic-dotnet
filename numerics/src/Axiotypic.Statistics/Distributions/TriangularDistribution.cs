// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// A distribution bounded by a low and a high value, with a peak at the mode. The density changes linearly on
/// either side of the peak, which can also lie at either end.
/// </summary>
/// <remarks>
/// <para>
/// No value is outside the low and the high value, so they are limits and not estimates that a value can pass. The
/// mean is the average of the three values, and it differs from the mode unless the two sides are equally wide.
/// </para>
/// <para>
/// The mode can equal the low or the high value. The density then has its peak at that end and only one side.
/// </para>
/// <para>
/// For the shape, see the notes on
/// <see href="https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.triang.html">triang in SciPy</see>.
/// </para>
/// </remarks>
public sealed class TriangularDistribution : ContinuousDistribution
{
    // Scale all three widths together so that even a subnormal width keeps its digits in the quantile.
    private readonly double _unit;
    private readonly double _width;
    private readonly double _below;
    private readonly double _above;

    /// <summary>Initializes a triangular distribution from three values in rising order.</summary>
    /// <param name="low">The lowest value.</param>
    /// <param name="mode">The most likely value, which can equal the lowest or the highest.</param>
    /// <param name="high">The highest value, which is greater than the lowest.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite, <paramref name="high"/> is not greater
    /// than <paramref name="low"/>, or <paramref name="mode"/> is not between them.</exception>
    public TriangularDistribution(double low, double mode, double high)
    {
        ValidateFinite(low, nameof(low));
        ValidateFinite(mode, nameof(mode));
        ValidateFinite(high, nameof(high));

        if (high <= low)
        {
            throw new ArgumentOutOfRangeException(nameof(high), high, "The high value must be greater than the low one.");
        }

        if (mode < low || mode > high)
        {
            throw new ArgumentOutOfRangeException(
                nameof(mode), mode, "The mode must be between the low and the high value.");
        }

        Low = low;
        Mode = mode;
        High = high;

        var width = high - low;
        _unit = double.IsInfinity(width) ? 2.0 : width < DoubleConstants.SmallestNormal ? 1.0 / (1L << 60) : 1.0;
        _width = GetDistance(low, high);
        _below = GetDistance(low, mode);
        _above = GetDistance(mode, high);
    }

    /// <summary>Gets the lowest value.</summary>
    public double Low { get; }

    /// <summary>Gets the mode, where the probability density is highest.</summary>
    public double Mode { get; }

    /// <summary>Gets the highest value.</summary>
    public double High { get; }

    /// <summary>Gets the mean, which is the average of the low value, the mode and the high value.</summary>
    public override double Mean
    {
        get
        {
            // Scaling large opposite ends down would lose a subnormal mode.
            if (Low == -High)
            {
                return Mode / 3.0;
            }

            // The sum of large values can overflow, and their rounding errors matter when they nearly cancel.
            var scale = Math.Max(Math.Abs(Low), Math.Abs(High)) > 1e307 ? 0.25 : 1.0;
            var (low, mode, high) = (scale * Low, scale * Mode, scale * High);
            var ends = low + high;
            var sum = ends + mode;
            var error = FloatingPointSummation<double>.RoundingError(low, high, ends)
                + FloatingPointSummation<double>.RoundingError(ends, mode, sum);
            return (sum + error) / (3.0 * scale);
        }
    }

    /// <summary>Gets the variance, which is infinite if it is too large for a <see cref="double"/>.</summary>
    public override double Variance
    {
        get
        {
            var width = _unit * _width;
            return width * GetVarianceOfUnitWidth() * width;
        }
    }

    /// <inheritdoc/>
    public override double StandardDeviation => Math.Sqrt(GetVarianceOfUnitWidth()) * _unit * _width;

    /// <inheritdoc/>
    public override double Minimum => Low;

    /// <inheritdoc/>
    public override double Maximum => High;

    private protected override double GetDensity(double x)
    {
        if (x < Low || x > High)
        {
            return 0.0;
        }

        // One of the sides can have no width, and the density at that end is still the peak.
        if (x == Mode)
        {
            return 2.0 / _unit / _width;
        }

        var (fromEnd, side) = x < Mode ? (GetDistance(Low, x), _below) : (GetDistance(x, High), _above);
        var share = fromEnd / side;

        // A share too small for a normal number loses digits that dividing by a small width would bring into range.
        const double TwoToThe64 = 18446744073709551616.0;
        return share < 1e-290
            ? fromEnd * TwoToThe64 / side * (2.0 / _unit) / _width / TwoToThe64
            : share * (2.0 / _unit) / _width;
    }

    private protected override double GetLogDensity(double x)
    {
        // The density is a ratio of lengths, so its logarithm keeps its digits unless the ratio is out of range.
        var density = GetDensity(x);

        if (double.IsNormal(density) || x < Low || x > High)
        {
            return Math.Log(density);
        }

        var logPeak = Math.Log(2.0 / _unit) - Math.Log(_width);

        if (x == Mode)
        {
            return logPeak;
        }

        var (fromEnd, side) = x < Mode ? (GetDistance(Low, x), _below) : (GetDistance(x, High), _above);
        return logPeak + (Math.Log(fromEnd) - Math.Log(side));
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= Low)
        {
            return (0.0, whole);
        }

        if (x >= High)
        {
            return (whole, 0.0);
        }

        if (x <= Mode)
        {
            var (lower, upper) = GetTailsOnOneSide(GetDistance(Low, x), GetDistance(x, Mode), _below, _above);
            return (lower * whole, upper * whole);
        }
        else
        {
            var (upper, lower) = GetTailsOnOneSide(GetDistance(x, High), GetDistance(Mode, x), _above, _below);
            return (lower * whole, upper * whole);
        }
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // The distance is measured from the end or from the mode, whichever keeps its digits. The upper tail is the
        // mirror image of the lower one.
        var (end, side, otherSide, step) = upper ? (High, _above, _below, -_unit) : (Low, _below, _above, _unit);
        var excess = Math.FusedMultiplyAdd(probability, _width, -side);

        if (excess >= 0.0)
        {
            var share = Math.Sqrt(_width / otherSide * (1.0 - probability));
            return Math.FusedMultiplyAdd(step, excess / (1.0 + share), Mode);
        }

        // The product of the three alone can overflow or be too small for a normal number.
        var distance = Math.Sqrt(probability) * Math.Sqrt(_width) * Math.Sqrt(side);
        var value = Math.FusedMultiplyAdd(step, distance, end);
        return upper ? Math.Max(value, Mode) : Math.Min(value, Mode);
    }

    /// <summary>
    /// Gets the tail between a value and the end on its own side of the mode, and the other tail. No step subtracts
    /// two close numbers, so a small tail keeps its digits on either side.
    /// </summary>
    /// <param name="fromEnd">The distance from that end to the value.</param>
    /// <param name="toMode">The distance from the value to the mode.</param>
    /// <param name="side">The distance from that end to the mode.</param>
    /// <param name="otherSide">The distance from the mode to the other end.</param>
    private (double Near, double Far) GetTailsOnOneSide(double fromEnd, double toMode, double side, double otherSide)
    {
        var share = fromEnd / side;
        var near = fromEnd / _width * share;
        var far = near <= 0.5 ? 1.0 - near : (otherSide / _width) + (toMode / _width * (1.0 + share));
        return (near, far);
    }

    private double GetVarianceOfUnitWidth()
    {
        return (1.0 - (_below / _width * (_above / _width))) / 18.0;
    }

    /// <summary>Gets how far <paramref name="to"/> is above <paramref name="from"/>, with one rounding.</summary>
    private double GetDistance(double from, double to)
    {
        return _unit == 1.0 ? to - from : (to / _unit) - (from / _unit);
    }

    private static void ValidateFinite(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be finite.");
        }
    }
}
