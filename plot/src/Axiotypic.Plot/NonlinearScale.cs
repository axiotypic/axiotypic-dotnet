// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Maps exact data values to fractions of a nonlinear axis. Ticks and marks use the same projection.</summary>
internal sealed class NonlinearScale
{
    // Below this the cubic term is negligible. Multiplying by a power of two keeps the
    // linear term exact at the switch from a fraction to a double.
    private const double SmallestFraction = 1.0 / (1 << 30);

    private readonly PreparedDomain _domain;

    // The number of decades or the change in interpolated roots relative to the first root.
    private readonly ExactNumber _span;
    private RootSteps? _rootSteps;
    private LogCutLimits? _logCuts;

    // The numbers that every share needs, when a double can hold them. They find the same shares, but far faster.
    private readonly double? _startDouble;
    private readonly double? _endDouble;
    private readonly double? _decadesDouble;

    public NonlinearScale(PreparedDomain domain, ScaleKind kind)
    {
        _domain = domain;
        _startDouble = domain.Start.ToShort().Double;
        _endDouble = domain.End.ToShort().Double;
        IsSquareRoot = kind == ScaleKind.SquareRoot;
        if (!IsSquareRoot)
        {
            _span = LogRatio(domain.End, domain.Start);
            _decadesDouble = _span.ToShort().Double;
        }
        else if (!domain.Start.IsZero)
        {
            _span = domain.End.RootRatio(domain.Start) - ExactNumber.FromInteger(1);
        }
    }

    public bool IsSquareRoot { get; }

    /// <summary>Says why a value has no place on the axis, or returns null when it has one.</summary>
    public string? Problem(ExactNumber value) => IsSquareRoot
        ? value.Sign < 0 ? "A square-root axis takes no negative value." : null
        : value.Sign <= 0 ? "A logarithmic axis needs a positive value." : null;

    private void RequireValid(ExactNumber value)
    {
        if (Problem(value) is { } problem)
        {
            throw new ArgumentOutOfRangeException(nameof(value), problem);
        }
    }

    /// <summary>Returns the share of the axis as a double, without reducing the final fraction.</summary>
    public double Share(ExactNumber value)
    {
        var (start, end) = _domain;
        if (!IsSquareRoot)
        {
            return LogRatio(value, start).ToShare(ExactNumber.FromInteger(0), _span);
        }

        RequireValid(value);
        return start.IsZero ? Root(value / end).ToDouble() : value.ToRootShare(start, _span);
    }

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
        if (NearOne(ratio))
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

    /// <summary>Keeps the distance to a limit even when both ends of a segment round to it on the page.</summary>
    public ExactNumber CutShare(ExactNumber value)
    {
        var (start, end) = _domain;
        if (!IsSquareRoot)
        {
            var (middle, span) = Volatile.Read(ref _logCuts) ?? LazyInitializer.EnsureInitialized(ref _logCuts, FindLogCutLimits);
            return value.CompareTo(middle) > 0
                ? ExactNumber.FromInteger(1) + (LogRatio(value, end) / span)
                : LogRatio(value, start) / span;
        }

        RequireValid(value);
        return start.IsZero ? value.RootRatio(end) : (value.RootRatio(start) - ExactNumber.FromInteger(1)) / _span;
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
            var reachesZero = IsSquareRoot && (below * InverseSteps.FromStart).CompareTo(ExactNumber.FromInteger(1)) >= 0;
            var (start, fromDouble) = reachesZero
                ? (ExactNumber.FromInteger(0), false)
                : Round(IsSquareRoot
                    ? Invert(ExactNumber.FromInteger(0) - below)
                    : Shift(_domain.Start, ExactNumber.FromInteger(0) - (below * _span)), _domain.Start);
            domain = domain with { Start = start, StartFromDouble = fromDouble };
        }

        if (!above.IsZero)
        {
            var (end, fromDouble) = Round(IsSquareRoot
                ? Invert(ExactNumber.FromInteger(1) + above)
                : Shift(_domain.End, above * _span), _domain.End);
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
        if (!IsSquareRoot)
        {
            // Bound the work for arbitrary off-page positions.
            var power = distance * _span;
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
        var step = fromEnd ? InverseSteps.FromEnd : InverseSteps.FromStart;
        var ratio = one + (distance * step);
        return origin * ratio * ratio;
    }

    private sealed record RootSteps(ExactNumber FromStart, ExactNumber FromEnd);

    // Drawing points and choosing ticks need only the forward projection.
    private RootSteps InverseSteps =>
        Volatile.Read(ref _rootSteps) ?? LazyInitializer.EnsureInitialized(ref _rootSteps, FindRootSteps);

    private RootSteps FindRootSteps()
    {
        // Invert with the product of the limits. Its root can be exact even when the
        // ratio of the roots is not binary, and rounding it can change an integer tie.
        var (start, end) = _domain;
        var change = (end - start) / (start + Root(start * end));
        // The final root is 1 + change times the first root.
        return new(change, change / (ExactNumber.FromInteger(1) + change));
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

    // Use the same binary interpolation across exponents when a double would lose the input.
    internal static ExactNumber Root(ExactNumber value)
    {
        if (value.IsZero)
        {
            return value;
        }

        var number = value.ToDouble();
        return double.IsNormal(number)
            ? ExactNumber.FromDouble(Math.Sqrt(number))
            : value.RootRatio(ExactNumber.FromInteger(1));
    }

    private sealed record LogCutLimits(ExactNumber Middle, ExactNumber Span);

    private LogCutLimits FindLogCutLimits()
    {
        // The two rounded logarithms need not differ by exactly the logarithm of end / start.
        // Use their actual difference so the two projections meet exactly at the switch.
        var (start, end) = _domain;
        var middle = (start + end) / ExactNumber.FromInteger(2);
        return new(middle, LogRatio(middle, start) - LogRatio(middle, end));
    }

    private static bool NearOne(double ratio) => ratio is > 15.0 / 16 and < 17.0 / 16;

    private static double LogFromFraction(double fraction)
    {
        // For these ratios |fraction| <= 1/31. The terms of atanh after x^11 contribute
        // less than 2e-19 of x. Positive coefficients keep the result ordered even when
        // the platform's Atanh reverses two adjacent inputs.
        var square = fraction * fraction;
        var tail = (1.0 / 9) + (square / 11);
        tail = (1.0 / 7) + (square * tail);
        tail = (1.0 / 5) + (square * tail);
        tail = (1.0 / 3) + (square * tail);
        return (fraction * (2 / Math.Log(10))) * (1 + (square * tail));
    }

    private static ExactNumber LogRatio(ExactNumber value, ExactNumber start)
    {
        if (value.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "A logarithmic axis needs a positive value.");
        }

        var ratio = value / start;
        var number = ratio.ToDouble();
        if (NearOne(number))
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
