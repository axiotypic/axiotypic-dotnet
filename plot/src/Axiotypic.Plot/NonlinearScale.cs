// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Maps exact data values to fractions of a nonlinear axis. Ticks and marks use the same projection.</summary>
internal sealed class NonlinearScale
{
    // Below this the cubic term of the inverse hyperbolic tangent is less than double precision.
    private const double SmallestFraction = 1e-9;

    private readonly PreparedDomain _domain;
    private readonly ExactNumber _midpoint;
    private readonly ExactNumber? _decades;
    private readonly ExactNumber _rootChange;
    private readonly ExactNumber _rootSpanAtEnd;

    // The numbers that every share needs, when a double can hold them. They find the same shares, but far faster.
    private readonly double? _startDouble;
    private readonly double? _endDouble;
    private readonly double? _decadesDouble;

    public NonlinearScale(PreparedDomain domain, ScaleKind kind)
    {
        _domain = domain;
        _midpoint = (domain.Start + domain.End) / ExactNumber.FromInteger(2);
        _startDouble = domain.Start.ToShort().Double;
        _endDouble = domain.End.ToShort().Double;
        if (kind == ScaleKind.Log10)
        {
            var decades = LogRatio(domain.End, domain.Start);
            _decades = decades;
            _decadesDouble = decades.ToShort().Double;
        }
        else if (!domain.Start.IsZero)
        {
            _rootChange = RelativeRootChange(domain.End, domain.Start);
            // The final root is 1 + _rootChange times the first root.
            _rootSpanAtEnd = _rootChange / (ExactNumber.FromInteger(1) + _rootChange);
        }
        else
        {
            _rootSpanAtEnd = ExactNumber.FromInteger(1);
        }
    }

    public bool IsSquareRoot => _decades is null;

    /// <summary>Returns the share of the axis, rounded once more to double.</summary>
    public double Share(ExactNumber value) => ExactShare(value, forCut: false).ToDouble();

    /// <summary>
    /// Finds the same share as <see cref="Share"/> without fractions. It returns false when it cannot, which includes every value
    /// on a square-root axis that does not start at zero.
    /// </summary>
    /// <remarks>
    /// Each division below is of two exact numbers, so it rounds once, as <see cref="ExactNumber.ToDouble"/> does. The rest repeats
    /// the calculations of <see cref="LogRatio"/> and <see cref="Root"/>.
    /// </remarks>
    public bool TryShare(double value, out double share)
    {
        share = 0;
        if (IsSquareRoot)
        {
            if (_endDouble is not { } end || !_domain.Start.IsZero || !(value > 0))
            {
                return false;
            }

            var part = value / end;
            share = Math.Sqrt(part);
            return double.IsNormal(part);
        }

        if (_startDouble is not { } start || _decadesDouble is not { } decades || !(value > 0))
        {
            return false;
        }

        var ratio = value / start;
        if (ratio is > 0.5 and < 2)
        {
            if (!DoublePair.Subtract(value, start).TryDivide(DoublePair.Subtract(value, -start), out var fraction)
                || Math.Abs(fraction) < SmallestFraction)
            {
                return false;
            }

            share = LogFromFraction(fraction) / decades;
            return true;
        }

        share = Math.Log10(ratio) / decades;
        return double.IsNormal(ratio);
    }

    /// <summary>
    /// Returns the share of the axis as a fraction. The logarithms and roots in it are rounded, but the division is not. The start
    /// of the axis is exactly zero and its end is exactly one.
    /// </summary>
    public ExactNumber ExactShare(ExactNumber value, bool forCut)
    {
        var (start, end) = _domain;
        // A cut needs the distance to the limit even when both ends of a line round to the same
        // position. Measure from the nearer limit in data units. Do this for ordinary positions
        // on a nonzero square-root axis too, where two rounded roots can reverse the distance.
        if ((forCut || (IsSquareRoot && !start.IsZero)) && value.CompareTo(_midpoint) > 0)
        {
            var distance = _decades is { } span
                ? LogRatio(value, end) / span
                : RelativeRootChange(value, end) / _rootSpanAtEnd;
            return ExactNumber.FromInteger(1) + distance;
        }

        if (_decades is { } decades)
        {
            if (value.Sign <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A logarithmic axis needs a positive value.");
            }

            return LogRatio(value, start) / decades;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(value.Sign, nameof(value));
        return start.IsZero ? Root(value / end) : RelativeRootChange(value, start) / _rootChange;
    }

    /// <summary>Moves the limits apart by shares of the axis, and never below zero on a square-root axis.</summary>
    /// <remarks>
    /// The power or square of a rounded number is not exact, and can differ in its last digit between platforms. So each limit is
    /// rounded to a decimal that keeps at least six significant digits, both of the limit and of its distance from the old one.
    /// It then becomes the nearest double, if a double keeps those digits.
    /// </remarks>
    /// <param name="below">The share to add before the start. With zero, the start stays as it is.</param>
    /// <param name="above">The share to add after the end.</param>
    public PreparedDomain Extend(ExactNumber below, ExactNumber above)
    {
        var domain = _domain;
        if (!below.IsZero && !_domain.Start.IsZero)
        {
            // The root of the start is one unit here, and the root change is the length of the axis in that unit.
            var reachesZero = IsSquareRoot && (below * _rootChange).CompareTo(ExactNumber.FromInteger(1)) >= 0;
            var (start, fromDouble) = reachesZero
                ? (ExactNumber.FromInteger(0), false)
                : Round(_decades is { } decades
                    ? Shift(_domain.Start, ExactNumber.FromInteger(0) - (below * decades))
                    : Invert(ExactNumber.FromInteger(0) - below), _domain.Start);
            domain = domain with { Start = start, StartFromDouble = fromDouble };
        }

        if (!above.IsZero)
        {
            var (end, fromDouble) = Round(_decades is { } decades
                ? Shift(_domain.End, above * decades)
                : Invert(ExactNumber.FromInteger(1) + above), _domain.End);
            domain = domain with { End = end, EndFromDouble = fromDouble };
        }

        return domain;

        static (ExactNumber Limit, bool FromDouble) Round(ExactNumber limit, ExactNumber from)
        {
            // The digits must be finer than the distance too. Otherwise the limits of a narrow axis could round onto the data.
            var distance = limit.CompareTo(from) < 0 ? from - limit : limit - from;
            var smaller = distance.CompareTo(limit) < 0 ? distance : limit;
            var unit = ExactNumber.PowerOfTen(smaller.FloorLog10() - 5);
            var rounded = Nearest(limit);
            var number = rounded.ToDouble();
            return double.IsFinite(number) && Nearest(ExactNumber.FromDouble(number)) == rounded
                ? (ExactNumber.FromDouble(number), true)
                : (rounded, false);

            ExactNumber Nearest(ExactNumber value) => ExactNumber.FromInteger((value / unit).RoundToInteger()) * unit;
        }
    }

    public ExactNumber Invert(ExactNumber share)
    {
        var one = ExactNumber.FromInteger(1);
        if (share.IsZero || share == one)
        {
            return share.IsZero ? _domain.Start : _domain.End;
        }

        // Measure from the nearer endpoint so an interior position cannot round past the largest
        // finite limit when the logarithm or root of that limit is only approximate.
        var fromEnd = (share + share).CompareTo(one) > 0;
        var distance = fromEnd ? share - one : share;
        var origin = fromEnd ? _domain.End : _domain.Start;
        if (_decades is { } decades)
        {
            // Bound the work for arbitrary off-page positions.
            var power = distance * decades;
            var exponent = power.ToDouble();
            return (fromEnd ? exponent > 1024 : exponent < -1024)
                ? throw new OverflowException("The position extrapolates too far beyond the logarithmic axis.")
                : Shift(origin, power);
        }

        if (_domain.Start.IsZero)
        {
            return _domain.End * share * share;
        }

        // Express the change in roots relative to the chosen endpoint.
        var step = fromEnd ? _rootSpanAtEnd : _rootChange;
        var ratio = one + (distance * step);
        return origin * ratio * ratio;
    }

    /// <summary>Moves a positive number by some decades, which can be negative.</summary>
    private static ExactNumber Shift(ExactNumber origin, ExactNumber decades)
    {
        var exponent = decades.ToDouble();
        if (Math.Abs(exponent) < 0.1)
        {
            // Recover the change even when raising ten to this power would round to one.
            var one = ExactNumber.FromInteger(1);
            var change = Math.Abs(exponent) < 1e-9
                ? decades / ExactNumber.FromDouble(2 / Math.Log(10))
                : ExactNumber.FromDouble(Math.Tanh(exponent * Math.Log(10) / 2));
            return origin * (one + change) / (one - change);
        }

        // Keep powers of ten exact across the full domain.
        var whole = checked((int)Math.Floor(exponent));
        return origin * ExactNumber.PowerOfTen(whole) * ExactNumber.FromDouble(Math.Pow(10, exponent - whole));
    }

    // Rationalize sqrt(value / start) - 1 before rounding. This keeps adjacent large integers apart
    // and avoids rounding two irrational roots separately when their ratio is exact.
    private static ExactNumber RelativeRootChange(ExactNumber value, ExactNumber start) =>
        (value - start) / (start + Root(value * start));

    // Scale by an even power of ten when the value itself is outside the normal range of a double.
    internal static ExactNumber Root(ExactNumber value)
    {
        if (value.IsZero)
        {
            return value;
        }

        var number = value.ToDouble();
        if (double.IsNormal(number))
        {
            return ExactNumber.FromDouble(Math.Sqrt(number));
        }

        var power = value.FloorLog10() / 2;
        var scaled = (value / ExactNumber.PowerOfTen(2 * power)).ToDouble();
        return ExactNumber.FromDouble(Math.Sqrt(scaled)) * ExactNumber.PowerOfTen(power);
    }

    private static double LogFromFraction(double fraction) => 2 * Math.Atanh(fraction) / Math.Log(10);

    private static ExactNumber LogRatio(ExactNumber value, ExactNumber start)
    {
        var ratio = value / start;
        var number = ratio.ToDouble();
        if (number is > 0.5 and < 2)
        {
            // log(x/y) = 2 atanh((x-y)/(x+y)). Subtract before rounding for narrow domains.
            // Keep a tiny fraction even if it underflows, as it can be the entire span between two large integers.
            var difference = (value - start) / (value + start);
            var fraction = difference.ToDouble();
            return Math.Abs(fraction) < SmallestFraction
                ? difference * ExactNumber.FromDouble(2 / Math.Log(10))
                : ExactNumber.FromDouble(LogFromFraction(fraction));
        }

        if (double.IsNormal(number))
        {
            return ExactNumber.FromDouble(Math.Log10(number));
        }

        var power = ratio.FloorLog10();
        return ExactNumber.FromDouble(power + Math.Log10((ratio / ExactNumber.PowerOfTen(power)).ToDouble()));
    }
}
