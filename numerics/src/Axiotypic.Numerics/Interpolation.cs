// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

/// <summary>How to evaluate a curve outside its sample interval.</summary>
public enum Extrapolation
{
    /// <summary>Return NaN.</summary>
    None,

    /// <summary>Return the value at the nearest endpoint.</summary>
    Clamp,

    /// <summary>Continue the polynomial from the nearest interval.</summary>
    Extend,
}

/// <summary>Conditions at the ends of a cubic spline.</summary>
public enum SplineBoundaryCondition
{
    /// <summary>The first two intervals share a cubic, as do the last two.</summary>
    NotAKnot,

    /// <summary>The second derivative is zero at both endpoints.</summary>
    Natural,
}

/// <summary>A piecewise polynomial passing through a set of one-dimensional samples.</summary>
/// <remarks>
/// The factories copy at least two finite pairs in strictly increasing x order. The curve can then be
/// evaluated concurrently. Each knot returns the corresponding sample value exactly.
/// </remarks>
public sealed partial class Interpolation
{
    private readonly double[] _x;
    private readonly double[] _y;
    private readonly double[]? _coefficients;
    private readonly double _start;
    private readonly double _end;
    private readonly double _xScale = 1;
    private readonly double _yScale = 1;
    private readonly bool _preserveShape;

    private Interpolation(ReadOnlySpan<double> x, ReadOnlySpan<double> y, bool cubic, bool preserveShape = false,
        SplineBoundaryCondition boundary = SplineBoundaryCondition.NotAKnot)
    {
        if (x.Length < 2 || x.Length != y.Length)
        {
            NumericsArgumentException.Throw("Interpolation needs at least two pairs and equal sample lengths.");
        }

        double magnitude = 0;
        for (var i = 0; i < x.Length; i++)
        {
            if (!double.IsFinite(x[i]) || (i != 0 && x[i] <= x[i - 1]))
            {
                throw new NumericsArgumentException("The knots must be finite and strictly increasing.", nameof(x));
            }

            if (!double.IsFinite(y[i]))
            {
                throw new NumericsArgumentException("All sample values must be finite.", nameof(y));
            }

            magnitude = Math.Max(magnitude, Math.Abs(y[i]));
        }

        _x = x.ToArray();
        _y = y.ToArray();
        _start = x[0];
        _end = x[^1];
        if (cubic && x.Length > 2)
        {
            _preserveShape = preserveShape;
            _xScale = ScaleSamples(_x, Math.Max(Math.Abs(x[0]), Math.Abs(x[^1])));
            _yScale = ScaleSamples(_y, magnitude);
            _coefficients = new double[x.Length];
            if (preserveShape)
            {
                FitPchip(_x, _y, _coefficients);
            }
            else
            {
                FitSpline(_x, _y, _coefficients, boundary);
            }

            if (!VectorKernels.AllFinite(_coefficients))
            {
                throw new ArithmeticException("A cubic coefficient is outside the supported numeric range.");
            }
        }
    }

    /// <summary>Joins each pair of successive samples by a straight line.</summary>
    /// <exception cref="NumericsArgumentException">The sample pairs are invalid.</exception>
    public static Interpolation Linear(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        new(x, y, cubic: false);

    /// <summary>Fits a cubic spline with continuous first and second derivatives.</summary>
    /// <remarks>Two points give a line. Three points with not-a-knot conditions give a parabola.</remarks>
    /// <exception cref="NumericsArgumentException">The sample pairs are invalid.</exception>
    /// <exception cref="ArithmeticException">The samples cannot be scaled or fitted in double precision.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The boundary condition is not a named one.</exception>
    public static Interpolation CubicSpline(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        SplineBoundaryCondition boundary = SplineBoundaryCondition.NotAKnot)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)boundary, (uint)SplineBoundaryCondition.Natural,
            nameof(boundary));
        return new(x, y, cubic: true, boundary: boundary);
    }

    /// <summary>Fits a shape-preserving piecewise cubic Hermite interpolating polynomial (PCHIP).</summary>
    /// <remarks>First derivatives are continuous. Each interval stays between its endpoint values.</remarks>
    /// <exception cref="NumericsArgumentException">The sample pairs are invalid.</exception>
    /// <exception cref="ArithmeticException">The samples cannot be scaled or fitted in double precision.</exception>
    public static Interpolation Pchip(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        new(x, y, cubic: true, preserveShape: true);

    /// <summary>Evaluates the curve at one point. Outside the samples the default result is NaN.</summary>
    /// <remarks>A NaN query always returns NaN. Only clamping gives a value for an infinite query.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The extrapolation is not a named one.</exception>
    public double Evaluate(double point, Extrapolation extrapolation = Extrapolation.None)
    {
        Validate(extrapolation);
        var interval = 0;
        return EvaluateCore(point, extrapolation, ref interval);
    }

    /// <summary>Returns one value per query, in input order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The extrapolation is not a named one.</exception>
    public double[] Evaluate(ReadOnlySpan<double> points, Extrapolation extrapolation = Extrapolation.None)
    {
        var result = new double[points.Length];
        Evaluate(points, result, extrapolation);
        return result;
    }

    /// <summary>Evaluates queries in order. Input and output can start at the same address.</summary>
    /// <exception cref="NumericsArgumentException">The destination is too short or overlaps at an offset.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The extrapolation is not a named one.</exception>
    public void Evaluate(ReadOnlySpan<double> points, Span<double> destination,
        Extrapolation extrapolation = Extrapolation.None)
    {
        Validate(extrapolation);
        if (destination.Length < points.Length ||
            (points.Overlaps(destination[..points.Length], out var offset) && offset != 0))
        {
            throw new NumericsArgumentException("Supply space for every query, separately or in place.",
                nameof(destination));
        }

        var interval = 0;
        for (var i = 0; i < points.Length; i++)
        {
            destination[i] = EvaluateCore(points[i], extrapolation, ref interval);
        }
    }

    private static void Validate(Extrapolation extrapolation) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)extrapolation, (uint)Extrapolation.Extend,
            nameof(extrapolation));

    private double EvaluateCore(double point, Extrapolation extrapolation, ref int interval)
    {
        var x = point * _xScale;
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        // Compare the unscaled coordinates so that an out-of-range query cannot
        // round to an endpoint when the axis is scaled down.
        if (point < _start || point > _end)
        {
            if (extrapolation == Extrapolation.Clamp)
            {
                return (point < _start ? _y[0] : _y[^1]) / _yScale;
            }

            if (extrapolation == Extrapolation.None || !double.IsFinite(point))
            {
                return double.NaN;
            }

            interval = point < _start ? 0 : _x.Length - 2;
        }
        else if (x < _x[interval] || x > _x[interval + 1])
        {
            // Dense sorted grids usually stay in the same interval or advance by one.
            if (x > _x[interval + 1] && x <= _x[interval + 2])
            {
                interval++;
            }
            else
            {
                var index = Array.BinarySearch(_x, x);
                interval = index >= 0 ? Math.Min(index, _x.Length - 2) : ~index - 1;
            }
        }

        var x0 = _x[interval];
        var x1 = _x[interval + 1];
        var y0 = _y[interval];
        var y1 = _y[interval + 1];
        if (x == x0 && point == x0 / _xScale)
        {
            return y0 / _yScale;
        }

        if (x == x1 && point == x1 / _xScale)
        {
            return y1 / _yScale;
        }

        // Evaluate from the nearer end to keep precision close to a knot.
        var reverse = x - x0 > x1 - x;
        if (reverse)
        {
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
        }

        var width = x1 - x0;
        var t = (x - x0) / width;
        if (_coefficients is null)
        {
            if (y0 == y1)
            {
                return y0;
            }

            var value = Math.FusedMultiplyAdd(t, y1 - y0, y0);
            if (double.IsNormal(t) && double.IsFinite(value) && Math.Abs(value) > 1e-8 * Math.Abs(y0))
            {
                return value;
            }

            return ExactLinear(x, x0, x1, y0, y1);
        }

        var a = _coefficients[reverse ? interval + 1 : interval];
        var b = _coefficients[reverse ? interval : interval + 1];
        var delta = y1 - y0;
        // From the nearer endpoint extrapolation has negative t. Beyond
        // 2^26 intervals, cancellation in the cubic terms can cost over
        // half the significand. Even x or t itself can overflow.
        if (t < -(1 << 26))
        {
            return ExtendDistant(point, x0, x1, y0, y1, a, b);
        }

        if (_xScale < 1 && !double.IsNormal(x))
        {
            // A query near zero can lose bits when the knots are scaled.
            var originalWidth = x1 / _xScale - x0 / _xScale;
            if (double.IsFinite(originalWidth))
            {
                t = (point - x0 / _xScale) / originalWidth;
            }
        }

        double change;
        if (!_preserveShape)
        {
            // Spline coefficients are the knot curvatures divided by six. Multiply
            // each by the width before multiplying again to avoid squaring the width.
            var correction = (2 - t) * (width * a) + (1 + t) * (width * b);
            change = delta + (t - 1) * width * correction;
        }
        else
        {
            // PCHIP coefficients are first derivatives. Express them relative to t.
            a *= width;
            b *= width;
            change = a + t * (3 * delta - 2 * a - b + t * (a + b - 2 * delta));
        }

        var result = y0 + t * change;
        if ((!double.IsNormal(t) || (_yScale < 1 && !double.IsNormal(result))) && double.IsFinite(change))
        {
            return RestoreCubic(point, x0, x1, y0, y1, change);
        }

        if (_preserveShape && t >= 0)
        {
            result = Math.Clamp(result, Math.Min(y0, y1), Math.Max(y0, y1));
        }

        return result / _yScale;
    }

    // An overflowing width, a subnormal fraction or cancellation at a
    // zero crossing can erase the result even when it is representable.
    private static double ExactLinear(double x, double x0, double x1, double y0, double y1)
    {
        var point = InSubnormalUnits(x);
        var left = InSubnormalUnits(x0);
        var right = InSubnormalUnits(x1);
        var numerator = (right - point) * InSubnormalUnits(y0) + (point - left) * InSubnormalUnits(y1);
        return DivideInSubnormalUnits(numerator, right - left);
    }

    // Evaluate the fitted end polynomial in the original interval fraction
    // t = offset / span. Clear its denominator before Horner evaluation so
    // neither t nor any power of it needs to fit in a double.
    private double ExtendDistant(double point, double x0, double x1, double y0, double y1, double a, double b)
    {
        var width = x1 - x0;
        var linear = _preserveShape ? a == b && a == (y1 - y0) / width : a == 0 && b == 0;
        if (linear)
        {
            return ExactLinear(point, x0 / _xScale, x1 / _xScale, y0 / _yScale, y1 / _yScale);
        }

        var start = InSubnormalUnits(x0 / _xScale);
        var offset = InSubnormalUnits(point) - start;
        var span = InSubnormalUnits(x1 / _xScale) - start;

        // Convert slopes times width, or curvatures times width squared,
        // to a common integer scale with the two ordinates.
        var unit = InSubnormalUnits(1);
        var w = InSubnormalUnits(width);
        var scale = _preserveShape ? unit : unit * unit;
        var factor = _preserveShape ? w : w * w;
        var left = InSubnormalUnits(a) * factor;
        var right = InSubnormalUnits(b) * factor;
        var c0 = InSubnormalUnits(y0) * scale;
        var delta = InSubnormalUnits(y1) * scale - c0;
        var c1 = _preserveShape ? left : delta - 2 * left - right;
        var c2 = _preserveShape ? 3 * delta - 2 * left - right : 3 * left;
        var c3 = _preserveShape ? left + right - 2 * delta : right - left;
        var square = span * span;
        var cube = square * span;
        var numerator = ((c3 * offset + c2 * span) * offset + c1 * square) * offset + c0 * cube;
        var shift = Math.ILogB(_yScale);
        return DivideInSubnormalUnits(numerator << Math.Max(0, -shift), (cube * scale) << Math.Max(0, shift));
    }

    // The fraction or its product can underflow before the ordinate
    // scale is restored. Form the final affine step in original units.
    private double RestoreCubic(double point, double x0, double x1, double y0, double y1, double change)
    {
        var start = InSubnormalUnits(x0 / _xScale);
        var span = InSubnormalUnits(x1 / _xScale) - start;
        var numerator = span * InSubnormalUnits(y0) + (InSubnormalUnits(point) - start) * InSubnormalUnits(change);
        var shift = Math.ILogB(_yScale);
        var restored = DivideInSubnormalUnits(numerator << Math.Max(0, -shift), span << Math.Max(0, shift));
        return _preserveShape && point >= _start && point <= _end
            ? Math.Clamp(restored, Math.Min(y0, y1) / _yScale, Math.Max(y0, y1) / _yScale)
            : restored;
    }
}
