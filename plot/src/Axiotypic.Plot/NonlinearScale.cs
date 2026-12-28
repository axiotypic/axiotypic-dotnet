// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Maps exact data values to fractions of a nonlinear axis. Ticks and marks use the same projection.</summary>
internal sealed class NonlinearScale
{
    private readonly PreparedDomain _domain;
    private readonly ExactNumber? _decades;
    private readonly ExactNumber _rootChange;

    public NonlinearScale(PreparedDomain domain, ScaleKind kind)
    {
        _domain = domain;
        if (kind == ScaleKind.Log10)
        {
            _decades = LogRatio(domain.End, domain.Start);
        }
        else if (!domain.Start.IsZero)
        {
            _rootChange = RelativeRootChange(domain.End);
        }
    }

    public bool IsSquareRoot => _decades is null;

    public double Share(ExactNumber value)
    {
        var (start, end) = _domain;
        if (value == start || value == end)
        {
            return value == start ? 0 : 1;
        }

        if (_decades is { } decades)
        {
            if (value.Sign <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A logarithmic axis needs a positive value.");
            }

            return (LogRatio(value, start) / decades).ToDouble();
        }

        ArgumentOutOfRangeException.ThrowIfNegative(value.Sign, nameof(value));
        return start.IsZero
            ? Root(value / end).ToDouble()
            : (RelativeRootChange(value) / _rootChange).ToDouble();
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
            var power = distance * decades;
            var exponent = power.ToDouble();
            if (Math.Abs(exponent) < 0.1)
            {
                // Recover the change even when raising ten to this power would round to one.
                var change = Math.Abs(exponent) < 1e-9
                    ? power / ExactNumber.FromDouble(2 / Math.Log(10))
                    : ExactNumber.FromDouble(Math.Tanh(exponent * Math.Log(10) / 2));
                return origin * (one + change) / (one - change);
            }

            // Keep powers of ten exact across the full domain. Bound the work for arbitrary off-page positions.
            if (fromEnd ? exponent > 1024 : exponent < -1024)
            {
                throw new OverflowException("The position extrapolates too far beyond the logarithmic axis.");
            }

            var whole = checked((int)Math.Floor(exponent));
            return origin * ExactNumber.PowerOfTen(whole) * ExactNumber.FromDouble(Math.Pow(10, exponent - whole));
        }

        if (_domain.Start.IsZero)
        {
            return _domain.End * share * share;
        }

        // Express the change in roots relative to the chosen endpoint.
        var step = fromEnd ? _rootChange / (one + _rootChange) : _rootChange;
        var ratio = one + (distance * step);
        return origin * ratio * ratio;
    }

    // Rationalize sqrt(value / start) - 1 before rounding. This keeps adjacent large integers apart
    // and avoids rounding two irrational roots separately when their ratio is exact.
    private ExactNumber RelativeRootChange(ExactNumber value) =>
        (value - _domain.Start) / (_domain.Start + Root(value * _domain.Start));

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

    private static ExactNumber LogRatio(ExactNumber value, ExactNumber start)
    {
        var ratio = value / start;
        var number = ratio.ToDouble();
        if (number is > 0.5 and < 2)
        {
            // log(x/y) = 2 atanh((x-y)/(x+y)). Subtract before rounding for narrow domains.
            // Below 1e-9 the cubic correction is less than double precision. Keep the fraction even if it
            // underflows, as it can be the entire span between two large integers.
            var difference = (value - start) / (value + start);
            var fraction = difference.ToDouble();
            return Math.Abs(fraction) < 1e-9
                ? difference * ExactNumber.FromDouble(2 / Math.Log(10))
                : ExactNumber.FromDouble(2 * Math.Atanh(fraction) / Math.Log(10));
        }

        if (double.IsNormal(number))
        {
            return ExactNumber.FromDouble(Math.Log10(number));
        }

        var power = ratio.FloorLog10();
        return ExactNumber.FromDouble(power + Math.Log10((ratio / ExactNumber.PowerOfTen(power)).ToDouble()));
    }
}
