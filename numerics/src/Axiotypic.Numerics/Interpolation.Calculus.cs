// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.Integration;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

public sealed partial class Interpolation
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // The first parameters of these differ in type or in number, so no such call exists.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    /// <summary>
    /// Evaluates a derivative of the curve at one point: its slope by default. Outside the samples the default result
    /// is NaN.
    /// </summary>
    /// <remarks>
    /// A derivative can jump at a knot. There the result belongs to the interval on the right, or to the last interval
    /// at the last knot. Straight segments have only a slope, and orders above three are zero.
    /// Outside the samples, <see cref="Extrapolation.Clamp"/> gives zero, <see cref="Extrapolation.Extend"/>
    /// differentiates the polynomial, <see cref="Extrapolation.Tangent"/> keeps the slope of the nearest endpoint and
    /// <see cref="Extrapolation.Periodic"/> repeats the derivatives within the samples.
    /// A NaN query always returns NaN. Only clamping gives a value for an infinite query.
    /// </remarks>
    /// <param name="point">The query.</param>
    /// <param name="order">One for the slope, two for its rate of change, and so on.</param>
    /// <param name="extrapolation">How to continue the curve outside the samples.</param>
    /// <exception cref="ArgumentOutOfRangeException">The order is not positive, or the extrapolation is not a named
    /// one.</exception>
    public double Derivative(double point, int order = 1, Extrapolation extrapolation = Extrapolation.None)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(order);
        Validate(extrapolation);
        var interval = 0;
        return DerivativeCore(point, order, extrapolation, ref interval);
    }

    /// <summary>Returns one derivative per query, in input order.</summary>
    /// <param name="points">The queries.</param>
    /// <param name="order">One for the slope, two for its rate of change, and so on.</param>
    /// <param name="extrapolation">How to continue the curve outside the samples.</param>
    /// <exception cref="ArgumentOutOfRangeException">The order is not positive, or the extrapolation is not a named
    /// one.</exception>
    /// <inheritdoc cref="Derivative(double, int, Extrapolation)" path="/remarks"/>
    public double[] Derivative(ReadOnlySpan<double> points, int order = 1,
        Extrapolation extrapolation = Extrapolation.None)
    {
        var result = new double[points.Length];
        Derivative(points, result, order, extrapolation);
        return result;
    }

    /// <summary>
    /// Evaluates a derivative at each query in order. Input and output can start at the same address.
    /// </summary>
    /// <param name="points">The queries.</param>
    /// <param name="destination">Receives one derivative per query.</param>
    /// <param name="order">One for the slope, two for its rate of change, and so on.</param>
    /// <param name="extrapolation">How to continue the curve outside the samples.</param>
    /// <exception cref="NumericsArgumentException">The destination is too short or overlaps at an offset.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The order is not positive, or the extrapolation is not a named
    /// one.</exception>
    /// <inheritdoc cref="Derivative(double, int, Extrapolation)" path="/remarks"/>
    public void Derivative(ReadOnlySpan<double> points, Span<double> destination, int order = 1,
        Extrapolation extrapolation = Extrapolation.None)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(order);
        Validate(extrapolation);
        ValidateDestination(points, destination);
        var interval = 0;
        for (var i = 0; i < points.Length; i++)
        {
            destination[i] = DerivativeCore(points[i], order, extrapolation, ref interval);
        }
    }

#pragma warning restore RS0026

    /// <summary>
    /// Integrates the curve between two limits: the area under it, with parts below zero counted as negative.
    /// </summary>
    /// <remarks>
    /// The formula is exact for the fitted curve apart from rounding. Reversing the limits changes the sign. If a limit
    /// is outside the samples the default result is NaN. The other extrapolations integrate the curve that
    /// <see cref="Evaluate(double, Extrapolation)"/> describes. A limit that is NaN or infinite gives NaN.
    /// The time is proportional to the number of knots between the limits, and at most to the number in one period for
    /// a curve that repeats.
    /// </remarks>
    /// <param name="lower">Where to start.</param>
    /// <param name="upper">Where to stop.</param>
    /// <param name="extrapolation">How to continue the curve outside the samples.</param>
    /// <exception cref="ArgumentOutOfRangeException">The extrapolation is not a named one.</exception>
    public double Integral(double lower, double upper, Extrapolation extrapolation = Extrapolation.None)
    {
        Validate(extrapolation);
        if (!double.IsFinite(lower) || !double.IsFinite(upper))
        {
            return double.NaN;
        }

        var (from, to) = lower <= upper ? (lower, upper) : (upper, lower);
        if (extrapolation == Extrapolation.None && (from < _start || to > _end))
        {
            return double.NaN;
        }

        if (from == to)
        {
            return 0;
        }

        var area = Area(from, to, extrapolation, exponent: 0);
        if (!double.IsFinite(area))
        {
            // One part or a running total can overflow although the area fits. Repeat with every part much smaller.
            const int Headroom = 1100;
            area = Math.ScaleB(Area(from, to, extrapolation, -Headroom), Headroom);
        }

        return lower <= upper ? area : 0 - area;
    }

    private double DerivativeCore(double point, int order, Extrapolation extrapolation, ref int interval)
    {
        if (double.IsNaN(point))
        {
            return double.NaN;
        }

        if (point < _start || point > _end)
        {
            if (extrapolation == Extrapolation.Clamp)
            {
                return 0;
            }

            if (extrapolation == Extrapolation.None || !double.IsFinite(point))
            {
                return double.NaN;
            }

            if (extrapolation == Extrapolation.Periodic)
            {
                return DerivativeCore(Wrap(point, out _, out _), order, Extrapolation.None, ref interval);
            }

            interval = point < _start ? 0 : _x.Length - 2;
            if (extrapolation == Extrapolation.Tangent)
            {
                if (order > 1)
                {
                    return 0;
                }

                point = Math.Clamp(point, _start, _end);
            }
        }
        else
        {
            interval = Locate(point, interval);
        }

        if (order > 3 || _isStep)
        {
            return 0;
        }

        var x = point * _xScale;
        var x0 = _x[interval];
        var x1 = _x[interval + 1];
        var y0 = _y[interval];
        var y1 = _y[interval + 1];

        // As for a value, work from the nearer end to keep precision close to a knot.
        var reverse = x - x0 > x1 - x;
        if (reverse)
        {
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
        }

        var width = x1 - x0;
        var secant = (y1 - y0) / width;
        if (_coefficients is null)
        {
            if (order > 1)
            {
                return 0;
            }

            return double.IsFinite(y1 - y0) && double.IsFinite(width) ? secant : ExactSlope(x0, x1, y0, y1);
        }

        var a = _coefficients[reverse ? interval + 1 : interval];
        var b = _coefficients[reverse ? interval : interval + 1];
        var t = (x - x0) / width;
        double result;
        if (order == 1)
        {
            result = Slope(t, width, secant, a, b);
        }
        else if (!_storesSlopes)
        {
            result = order == 2 ? 6 * (a + t * (b - a)) : 6 * (b - a) / width;
        }
        else
        {
            var p = a - secant;
            var q = b - secant;
            result = order == 2 ? (6 * t * (p + q) - 2 * (2 * p + q)) / width : 6 * (p + q) / width / width;
        }

        // An intermediate value can overflow or underflow, and so can the scaled query, although the derivative fits.
        if (!KeepsDigits(result, secant, y1 - y0) || (x != x0 && !double.IsNormal(t))
            || (!IsUnscaled && x / _xScale != point))
        {
            result = Exact(point, x0, x1, y0, y1, a, b, order);
        }
        else if (!IsUnscaled)
        {
            result = Math.ScaleB(result, order * Math.ILogB(_xScale) - Math.ILogB(_yScale));
        }

        // Rounding must not turn a monotone interval around.
        return _preserveShape && order == 1 && point >= _start && point <= _end
            && Math.Sign(result) * Math.Sign(y1 - y0) * Math.Sign(width) < 0 ? 0 : result;
    }

    // The slope of the scaled curve at a fraction of an interval.
    private double Slope(double t, double width, double secant, double a, double b)
    {
        if (!_storesSlopes)
        {
            // The curvature varies linearly between the knots.
            return secant + width * (t * (6 * a + 3 * t * (b - a)) - 2 * a - b);
        }

        // The differences of the slopes from the secant are zero on a line.
        var p = a - secant;
        var q = b - secant;
        return a - t * (2 * (2 * p + q) - 3 * t * (p + q));
    }

    // Whether a derivative of the scaled curve is as good as the original one. If not, use the exact calculation.
    private bool KeepsDigits(double derivative, double secant, double rise) =>
        double.IsFinite(derivative) && (double.IsNormal(secant) || rise == 0)
            && (IsUnscaled || double.IsNormal(derivative));

    // The area between two limits in increasing order, times 2^exponent.
    private double Area(double from, double to, Extrapolation extrapolation, int exponent)
    {
        if (extrapolation == Extrapolation.Periodic && (from < _start || to > _end))
        {
            return PeriodicArea(from, to, exponent);
        }

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        if (from < _start)
        {
            sum.Add(Area(0, from, Math.Min(to, _start), extrapolation, exponent));
        }

        if (to > _end)
        {
            sum.Add(Area(_x.Length - 2, Math.Max(from, _end), to, extrapolation, exponent));
        }

        from = Math.Max(from, _start);
        to = Math.Min(to, _end);
        if (from < to)
        {
            var first = Locate(from, 0);
            var last = Locate(to, first);
            for (var i = first; i <= last; i++)
            {
                var right = i == last ? to : _x[i + 1] / _xScale;
                sum.Add(Area(i, from, right, extrapolation, exponent));
                from = right;
            }
        }

        return sum.GetSum();
    }

    // The area over an interval or part of it, or beyond the samples on its side, times 2^exponent.
    private double Area(int interval, double from, double to, Extrapolation extrapolation, int exponent)
    {
        var x0 = _x[interval];
        var x1 = _x[interval + 1];
        var y0 = _y[interval];
        var y1 = _y[interval + 1];
        if (_isStep)
        {
            // The last value holds from the last knot. Every other holds until the next knot.
            (y0, y1) = to > _end ? (y1, y1) : (y0, y0);
        }

        double a = 0;
        double b = 0;
        if (_coefficients is null)
        {
            // Fitting scales the values of a cubic, but not those of straight segments.
            var scale = Integrate.NormalizationExponent(Math.Max(Math.Abs(y0), Math.Abs(y1)));
            if (scale != 0)
            {
                y0 = Math.ScaleB(y0, -scale);
                y1 = Math.ScaleB(y1, -scale);
                exponent += scale;
            }
        }
        else
        {
            a = _coefficients[interval];
            b = _coefficients[interval + 1];
            exponent -= Math.ILogB(_yScale);
        }

        var outside = from < _start || to > _end;
        if ((y0 == y1 && a == 0 && b == 0) || (outside && extrapolation == Extrapolation.Clamp))
        {
            return Integrate.ScaleByHalfWidth(from, to, 2 * (from < _start ? y0 : y1), exponent);
        }

        var left = x0 / _xScale;
        var right = x1 / _xScale;
        if (from != left || to != right)
        {
            return PartialArea(from, to, left, right, x0, x1, y0, y1, a, b,
                outside && extrapolation == Extrapolation.Tangent, exponent);
        }

        // Twice the average height, because halving a tiny one could lose a digit.
        var height = y0 + y1;
        if (_coefficients is not null)
        {
            var width = x1 - x0;
            height += _storesSlopes ? (width * a - width * b) / 6
                : -width * (0.5 * (width * a) + 0.5 * (width * b));
        }

        // Heights that cancel can give zero. Otherwise zero means that they were too small for a double.
        return double.IsNormal(height) || (height == 0 && double.IsNormal(y0))
            ? Integrate.ScaleByHalfWidth(from, to, height, exponent)
            : ExactArea(from, to, x0, x1, y0, y1, a, b, tangent: false, exponent);
    }

    private double PartialArea(double from, double to, double left, double right, double x0, double x1, double y0,
        double y1, double a, double b, bool tangent, int exponent)
    {
        // As for a value, work from the nearer end. Measure both limits from there. A point halfway between
        // them can need more digits than a double has when the knots are far from zero.
        if (Integrate.Midpoint(from, to) > Integrate.Midpoint(left, right))
        {
            (left, right) = (right, left);
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
            (a, b) = (b, a);
        }

        var width = x1 - x0;
        var u = Fraction(from, left, right);
        var v = Fraction(to, left, right);
        // A limit very close to a knot can be too small a fraction of a wide interval.
        var accurate = (from == left || double.IsNormal(u)) && (to == left || double.IsNormal(v));
        var rise = y1 - y0;
        double height;
        if (_coefficients is null)
        {
            height = 2 * y0 + (u + v) * rise;
        }
        else if (tangent)
        {
            var secant = rise / width;
            var slope = Slope(0, width, secant, a, b);
            var change = width * slope;
            height = 2 * y0 + (u + v) * change;
            accurate &= KeepsDigits(slope, secant, rise) && (slope == 0 || double.IsNormal(change));
        }
        else
        {
            // The curve is a line from y0 to y1 plus c1 * t + c2 * t^2 + c3 * t^3. Differences from the secant
            // are zero for slopes on a line.
            var secant = rise / width;
            var p = width * (_storesSlopes ? a - secant : width * a);
            var q = width * (_storesSlopes ? b - secant : width * b);
            var c1 = _storesSlopes ? p : -2 * p - q;
            var c2 = _storesSlopes ? -2 * p - q : 3 * p;
            var c3 = _storesSlopes ? p + q : width * (width * (b - a));
            height = 2 * y0 + (u + v) * rise + (u + v) * c1
                + (u * u + u * v + v * v) * c2 * (2.0 / 3) + (u + v) * (u * u + v * v) * c3 * 0.5;
            accurate &= (!_storesSlopes || double.IsNormal(secant) || rise == 0)
                && Math.Min(u, v) >= -(1 << 26);
        }

        return accurate && (double.IsNormal(height) || (height == 0 && double.IsNormal(y0)))
            ? Integrate.ScaleByHalfWidth(from, to, height, exponent)
            : ExactArea(from, to, x0, x1, y0, y1, a, b, tangent, exponent);
    }

    // Where a point lies in an interval, from zero at one end to one at the other.
    private static double Fraction(double point, double left, double right)
    {
        var offset = point - left;
        var width = right - left;
        return double.IsFinite(offset) && double.IsFinite(width) ? offset / width
            : (0.5 * point - 0.5 * left) / (0.5 * right - 0.5 * left);
    }

    // The difference between two values of the antiderivative, rounded once.
    private double ExactArea(double from, double to, double x0, double x1, double y0, double y1, double a, double b,
        bool tangent, int exponent)
    {
        var start = InSubnormalUnits(x0 / _xScale);
        var span = InSubnormalUnits(x1 / _xScale) - start;
        var linear = IsLinear(x0, x1, y0, y1, a, b);
        var (c0, c1, c2, c3, scale) = linear
            ? (InSubnormalUnits(y0), InSubnormalUnits(y1) - InSubnormalUnits(y0), 0, 0, 1)
            : ExactCoefficients(x0, x1, y0, y1, a, b);
        if (tangent)
        {
            c2 = c3 = 0;
        }

        var square = span * span;
        var cube = square * span;
        var numerator = Antiderivative(to) - Antiderivative(from);
        var divisor = 12 * cube * scale * InSubnormalUnits(1);
        return DivideInSubnormalUnits(numerator << Math.Max(0, exponent), divisor << Math.Max(0, -exponent));

        // Times twelve, to clear the denominators.
        BigInteger Antiderivative(double point)
        {
            var offset = InSubnormalUnits(point) - start;
            return (((3 * c3 * offset + 4 * c2 * span) * offset + 6 * c1 * square) * offset + 12 * c0 * cube) * offset;
        }
    }
}
