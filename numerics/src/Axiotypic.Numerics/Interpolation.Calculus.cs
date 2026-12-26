// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;

namespace Axiotypic.Numerics;

public sealed partial class Interpolation
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // The first parameters of these differ in type or in number, so no such call exists.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    /// <summary>
    /// Evaluates a derivative of the curve at one point: its slope by default. Outside the samples the default result is
    /// NaN.
    /// </summary>
    /// <remarks>
    /// A derivative can jump at a knot. There the result belongs to the interval on the right, or to the last interval at
    /// the last knot. Straight segments have only a slope, and orders above three are zero.
    /// Outside the samples, <see cref="Extrapolation.Clamp"/> gives zero, <see cref="Extrapolation.Extend"/>
    /// differentiates the polynomial and <see cref="Extrapolation.Tangent"/> keeps the slope of the nearest endpoint.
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
    /// The time is proportional to the number of knots between the limits.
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

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        if (from < _start)
        {
            sum.Add(PartialArea(from, Math.Min(to, _start), extrapolation));
        }

        if (to > _end)
        {
            sum.Add(PartialArea(Math.Max(from, _end), to, extrapolation));
        }

        from = Math.Max(from, _start);
        to = Math.Min(to, _end);
        if (from < to)
        {
            var first = Locate(from * _xScale, 0);
            var last = Locate(to * _xScale, first);
            var left = _x[first] / _xScale;
            for (var i = first; i <= last; i++)
            {
                var right = _x[i + 1] / _xScale;
                var whole = (i != first || from == left) && (i != last || to == right);
                sum.Add(whole ? Integrate.Area(left, right, Mean(i))
                    : PartialArea(i == first ? from : left, i == last ? to : right, extrapolation));
                left = right;
            }
        }

        return lower <= upper ? sum.GetSum() : 0 - sum.GetSum();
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
            interval = Locate(point * _xScale, interval);
            // A query just left of a knot can round to it when the axis is scaled down.
            if (_xScale < 1 && point < _x[interval] / _xScale)
            {
                interval--;
            }
        }

        if (order > 3)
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
        if (!_preserveShape)
        {
            // Spline coefficients are the knot curvatures divided by six, and vary linearly in between.
            result = order switch
            {
                1 => secant + width * (t * (6 * a + 3 * t * (b - a)) - 2 * a - b),
                2 => 6 * (a + t * (b - a)),
                _ => 6 * (b - a) / width,
            };
        }
        else
        {
            // PCHIP coefficients are first derivatives. Their differences from the secant are zero on a line.
            var p = a - secant;
            var q = b - secant;
            result = order switch
            {
                1 => a - t * (2 * (2 * p + q) - 3 * t * (p + q)),
                2 => (6 * t * (p + q) - 2 * (2 * p + q)) / width,
                _ => 6 * (p + q) / width / width,
            };
        }

        // An intermediate value can overflow, and a small secant can underflow, although the derivative fits.
        result = double.IsFinite(result) && (double.IsNormal(secant) || y0 == y1)
            ? Math.ScaleB(result, order * Math.ILogB(_xScale) - Math.ILogB(_yScale))
            : Exact(point, x0, x1, y0, y1, a, b, order);

        // Rounding must not turn a monotone interval around.
        return _preserveShape && order == 1 && point >= _start && point <= _end
            && Math.Sign(result) * Math.Sign(y1 - y0) * Math.Sign(width) < 0 ? 0 : result;
    }

    // Average height of the fitted polynomial over a whole interval.
    private double Mean(int interval)
    {
        var y0 = _y[interval];
        var y1 = _y[interval + 1];
        var total = y0 + y1;
        var mean = double.IsFinite(total) ? 0.5 * total : 0.5 * y0 + 0.5 * y1;
        if (_coefficients is null)
        {
            return mean;
        }

        // The rest of the integral of a cubic depends on the coefficients at both ends.
        var width = _x[interval + 1] - _x[interval];
        var a = width * _coefficients[interval];
        var b = width * _coefficients[interval + 1];
        return (_preserveShape ? mean + (a - b) / 12 : mean - width * (0.25 * a + 0.25 * b)) / _yScale;
    }

    // Area over part of an interval, or beyond the samples. One polynomial covers
    // it, and Simpson's rule is exact for a polynomial of degree three or less.
    private double PartialArea(double from, double to, Extrapolation extrapolation)
    {
        var middle = Evaluate(Integrate.Midpoint(from, to), extrapolation);
        var left = Evaluate(from, extrapolation) - middle;
        var right = Evaluate(to, extrapolation) - middle;
        // Differences from the middle value preserve constants and lines.
        return Integrate.Area(from, to, middle + (left + right) / 6);
    }
}
