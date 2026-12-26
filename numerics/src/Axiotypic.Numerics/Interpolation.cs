// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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

    /// <summary>Continue in a straight line with the slope at the nearest endpoint.</summary>
    Tangent,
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

    private bool IsUnscaled => _xScale == 1 && _yScale == 1;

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

    /// <summary>The first knot. The samples say nothing about the curve before it.</summary>
    public double Start => _start;

    /// <summary>The last knot. The samples say nothing about the curve after it.</summary>
    public double End => _end;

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
        ValidateDestination(points, destination);
        var interval = 0;
        for (var i = 0; i < points.Length; i++)
        {
            destination[i] = EvaluateCore(points[i], extrapolation, ref interval);
        }
    }

    private static void Validate(Extrapolation extrapolation) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)extrapolation, (uint)Extrapolation.Tangent,
            nameof(extrapolation));

    private static void ValidateDestination(ReadOnlySpan<double> points, Span<double> destination)
    {
        if (destination.Length < points.Length || SpanViews.OverlapsAtOffset(points, destination[..points.Length]))
        {
            throw new NumericsArgumentException("Supply space for every query, separately or in place.",
                nameof(destination));
        }
    }

    // The interval that holds a point within the samples, or the one on the right of a knot.
    private int Locate(double point, int previous)
    {
        var interval = Search(point * _xScale, previous);
        // A point just left of a knot at zero can round to it when the axis is scaled down.
        return _xScale < 1 && point < _x[interval] / _xScale ? interval - 1 : interval;
    }

    // Dense sorted grids usually stay in the same interval as the last query or advance by one.
    private int Search(double x, int previous)
    {
        var knots = _x;
        if (x >= knots[previous])
        {
            if (previous + 2 >= knots.Length || x < knots[previous + 1])
            {
                return previous;
            }

            if (previous + 3 >= knots.Length || x < knots[previous + 2])
            {
                return previous + 1;
            }
        }

        // Multiply by the comparison instead of branching on it. A processor cannot predict that branch for
        // scattered queries, and each wrong guess costs more than the rest of the step.
        var first = 0;
        for (var count = knots.Length - 1; count > 1;)
        {
            var half = count >> 1;
            first += (knots[first + half] <= x ? 1 : 0) * half;
            count -= half;
        }

        return first;
    }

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
        else
        {
            interval = Locate(point, interval);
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
            if (double.IsNormal(t) && double.IsFinite(value)
                && (Math.Abs(value) > 1e-8 * Math.Abs(y0) || IsRoundedOnce(x, x0, x1, y0, y1)))
            {
                return value;
            }

            return ExactLinear(x, x0, x1, y0, y1);
        }

        var a = _coefficients[reverse ? interval + 1 : interval];
        var b = _coefficients[reverse ? interval : interval + 1];
        var delta = y1 - y0;
        if (extrapolation == Extrapolation.Tangent && (point < _start || point > _end))
        {
            // Use the slope that Derivative gives. A different rounding of it would grow with the distance.
            var secant = delta / width;
            var slope = Slope(0, width, secant, a, b);
            var value = Math.FusedMultiplyAdd(slope, x - x0, y0);
            return KeepsDigits(slope, secant, delta) && double.IsFinite(value)
                && (IsUnscaled || (double.IsNormal(value) && x / _xScale == point))
                ? value / _yScale
                : Exact(point, x0, x1, y0, y1, a, b, order: 0, tangent: true);
        }

        // From the nearer endpoint extrapolation has negative t. Beyond
        // 2^26 intervals, cancellation in the cubic terms can cost over
        // half the significand. Even x or t itself can overflow.
        if (t < -(1 << 26))
        {
            return Exact(point, x0, x1, y0, y1, a, b, order: 0);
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

        // The curve is y0 + t * change.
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
        if ((!double.IsNormal(t) || !double.IsFinite(result) || (_yScale < 1 && !double.IsNormal(result)))
            && double.IsFinite(change))
        {
            return RestoreCubic(point, x0, x1, y0, y1, change);
        }

        if (_preserveShape && t >= 0)
        {
            result = Math.Clamp(result, Math.Min(y0, y1), Math.Max(y0, y1));
        }

        return result / _yScale;
    }

    // Whether the fraction of the interval and the rise across it are exact, so that evaluating the line rounds
    // only once. Then even a result near a zero crossing is correct. Samples on a regular grid are often like this.
    private static bool IsRoundedOnce(double x, double x0, double x1, double y0, double y1)
    {
        var width = x1 - x0;
        var offset = x - x0;
        // The remainder of a tiny offset can underflow to zero and look exact.
        return Math.Abs(offset) > 1e-290
            && FloatingPointSummation<double>.RoundingError(x1, -x0, width) == 0
            && FloatingPointSummation<double>.RoundingError(x, -x0, offset) == 0
            && FloatingPointSummation<double>.RoundingError(y1, -y0, y1 - y0) == 0
            && Math.FusedMultiplyAdd(offset / width, width, -offset) == 0;
    }

    // An overflowing width, a subnormal fraction or cancellation at a
    // zero crossing can erase the result even when it is representable.
    private static double ExactLinear(double x, double x0, double x1, double y0, double y1)
    {
        var numerator = new ExactProductSum();
        numerator.AddProduct(x1, y0);
        numerator.AddProduct(-x, y0);
        numerator.AddProduct(x, y1);
        numerator.AddProduct(-x0, y1);
        return numerator.GetSum(ExactDifference(x1, x0));
    }

    // Either difference can overflow although the slope fits.
    private static double ExactSlope(double x0, double x1, double y0, double y1) =>
        ExactDifference(y1, y0).GetSum(ExactDifference(x1, x0));

    private static ExactProductSum ExactDifference(double left, double right)
    {
        var difference = new ExactProductSum();
        difference.AddProduct(left, 1);
        difference.AddProduct(right, -1);
        return difference;
    }

    // Evaluate the fitted polynomial or a derivative in the original interval
    // fraction t = offset / span. Clear its denominator before Horner evaluation
    // so neither t nor any power of it needs to fit in a double.
    private double Exact(double point, double x0, double x1, double y0, double y1, double a, double b, int order,
        bool tangent = false)
    {
        if (IsLinear(x0, x1, y0, y1, a, b))
        {
            return order switch
            {
                0 => ExactLinear(point, x0 / _xScale, x1 / _xScale, y0 / _yScale, y1 / _yScale),
                1 => ExactSlope(x0 / _xScale, x1 / _xScale, y0 / _yScale, y1 / _yScale),
                _ => 0,
            };
        }

        var start = InSubnormalUnits(x0 / _xScale);
        var offset = InSubnormalUnits(point) - start;
        var span = InSubnormalUnits(x1 / _xScale) - start;
        var (c0, c1, c2, c3, scale) = ExactCoefficients(x0, x1, y0, y1, a, b);
        if (tangent)
        {
            c2 = c3 = 0;
        }

        var square = span * span;
        var cube = square * span;
        // Each derivative divides by the interval once more. The interval is in subnormal units.
        var unit = InSubnormalUnits(1);
        var numerator = order switch
        {
            0 => ((c3 * offset + c2 * span) * offset + c1 * square) * offset + c0 * cube,
            1 => ((3 * c3 * offset + 2 * c2 * span) * offset + c1 * square) * unit,
            2 => (6 * c3 * offset + 2 * c2 * span) * unit * unit,
            _ => 6 * c3 * unit * unit * unit,
        };
        var shift = Math.ILogB(_yScale);
        return DivideInSubnormalUnits(numerator << Math.Max(0, -shift), (cube * scale) << Math.Max(0, shift));
    }

    private bool IsLinear(double x0, double x1, double y0, double y1, double a, double b)
    {
        if (!_preserveShape)
        {
            return a == 0 && b == 0;
        }

        // Fitting rounds the slope of a line, so compare rounded slopes. One below the normal range can round to zero,
        // which is also the slope at a peak, so there the slope must give the rise exactly.
        var secant = (y1 - y0) / (x1 - x0);
        return a == b && a == secant && (double.IsNormal(secant)
            || InSubnormalUnits(a) * InSubnormalUnits(x1 - x0)
                == (InSubnormalUnits(y1) - InSubnormalUnits(y0)) * InSubnormalUnits(1));
    }

    // Coefficients of the powers of the interval fraction. Convert slopes times width, or curvatures
    // times width squared, to a common integer scale with the two ordinates.
    private (BigInteger C0, BigInteger C1, BigInteger C2, BigInteger C3, BigInteger Scale) ExactCoefficients(
        double x0, double x1, double y0, double y1, double a, double b)
    {
        var unit = InSubnormalUnits(1);
        var w = InSubnormalUnits(x1 - x0);
        var scale = _preserveShape ? unit : unit * unit;
        var factor = _preserveShape ? w : w * w;
        var left = InSubnormalUnits(a) * factor;
        var right = InSubnormalUnits(b) * factor;
        var c0 = InSubnormalUnits(y0) * scale;
        var delta = InSubnormalUnits(y1) * scale - c0;
        return _preserveShape
            ? (c0, left, 3 * delta - 2 * left - right, left + right - 2 * delta, scale)
            : (c0, delta - 2 * left - right, 3 * left, right - left, scale);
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
