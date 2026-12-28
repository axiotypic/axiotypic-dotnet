// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Maps exact data values to fractions of a nonlinear axis. Ticks and marks use the same projection.</summary>
internal sealed class NonlinearScale
{
    private readonly PreparedDomain _domain;
    private readonly ExactNumber _width;
    private readonly ExactNumber? _decades;
    private readonly ExactNumber _firstRoot;
    private readonly ExactNumber _rootSum;

    public NonlinearScale(PreparedDomain domain, ScaleKind kind)
    {
        _domain = domain;
        _width = domain.End - domain.Start;
        if (kind == ScaleKind.Log10)
        {
            _decades = LogRatio(domain.End, domain.Start);
        }
        else
        {
            _firstRoot = Root(domain.Start);
            _rootSum = _firstRoot + Root(domain.End);
        }
    }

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

        // Rationalize both differences of roots before rounding. Even adjacent integers can have the same rounded root.
        return (((value - start) * _rootSum) / (_width * (Root(value) + _firstRoot))).ToDouble();
    }

    public ExactNumber Invert(ExactNumber share)
    {
        var one = ExactNumber.FromInteger(1);
        if (share.IsZero || share == one)
        {
            return share.IsZero ? _domain.Start : _domain.End;
        }

        if (_decades is { } decades)
        {
            var power = share * decades;
            var exponent = power.ToDouble();
            if (Math.Abs(exponent) < 0.1)
            {
                // Recover the change even when raising ten to this power would round to one.
                var change = Math.Abs(exponent) < 1e-9
                    ? power / ExactNumber.FromDouble(2 / Math.Log(10))
                    : ExactNumber.FromDouble(Math.Tanh(exponent * Math.Log(10) / 2));
                return _domain.Start * (one + change) / (one - change);
            }

            // Keep powers of ten exact across the full domain. Bound the work for arbitrary off-page positions.
            if (exponent < -1024 || exponent > decades.ToDouble() + 1024)
            {
                throw new OverflowException("The position extrapolates too far beyond the logarithmic axis.");
            }

            var whole = checked((int)Math.Floor(exponent));
            return _domain.Start * ExactNumber.PowerOfTen(whole) * ExactNumber.FromDouble(Math.Pow(10, exponent - whole));
        }

        var changeInRoot = share * _width / _rootSum;
        var root = _firstRoot + changeInRoot;
        if (root.Sign < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(share), "This position would require a negative square root.");
        }

        return share.Sign < 0 ? root * root : _domain.Start + (changeInRoot * (root + _firstRoot));
    }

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
