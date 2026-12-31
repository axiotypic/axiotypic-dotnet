// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Finds the top of a function of one variable with one peak, one point at a time.</summary>
/// <remarks>
/// The search makes no use of slopes or curvature until it is close to the top. Those are misleading on a long tail, which
/// looks the same at every scale. It compares values only. Each one makes the interval around the top about 0.6 times as
/// long, so a peak a million times as narrow as the first step takes about 30 points.
/// </remarks>
internal sealed class LineSearch
{
    // The next point divides the longer side of the interval in this ratio.
    private const double Golden = 0.38196601125010515;

    // The search stops when both ends of the interval are this close to the top, as logarithms. On a tail that is a power
    // of the distance, an end is always further below.
    private const double Close = 0.5;

    private const int MaximumPoints = 200;

    // The interval around the highest point so far.
    private (double Position, double Value) _low;
    private (double Position, double Value) _middle;
    private (double Position, double Value) _high;
    private double _limit;
    private int _count;
    private Phase _phase = Phase.Found;

    private enum Phase { Middle, High, Low, Rise, Narrow, Found, Failed }

    /// <summary>Gets whether the search needs the value at another point.</summary>
    internal bool IsActive => _phase < Phase.Found;

    /// <summary>Gets whether the search found a top. If not, that is beyond the limit.</summary>
    internal bool IsFound => _phase == Phase.Found;

    /// <summary>Gets the next point. After the search, this is the top.</summary>
    internal double Position { get; private set; }

    /// <summary>Gets the standard deviation of a normal density with the same curvature at the top.</summary>
    internal double Width { get; private set; }

    /// <summary>Starts at zero, with a first step of one.</summary>
    /// <param name="limit">The search finds any top up to this distance from zero. Its points can be four times as far.</param>
    internal void Start(double limit)
    {
        (_limit, _count, _phase, Position, Width) = (limit, 0, Phase.Middle, 0, double.NaN);
    }

    /// <summary>Takes the logarithm of the function at the next point, and chooses the one after it.</summary>
    internal void Add(double value)
    {
        _count++;
        var point = (Position, double.IsNaN(value) ? double.NegativeInfinity : value);
        switch (_phase)
        {
            case Phase.Middle:
                _middle = point;
                (_phase, Position) = (Phase.High, 1);
                return;
            case Phase.High:
                _high = point;
                if (_high.Value > _middle.Value)
                {
                    (_low, _middle) = (_middle, _high);
                    Rise(_low.Position);
                    return;
                }

                (_phase, Position) = (Phase.Low, -1);
                return;
            case Phase.Low:
                _low = point;
                if (_low.Value > _middle.Value)
                {
                    (_high, _middle) = (_middle, _low);
                    Rise(_high.Position);
                    return;
                }

                Narrow();
                return;
            case Phase.Rise:
                AddRise(point);
                return;
            default:
                AddInside(point);
                return;
        }
    }

    // Takes a step twice as long as the last one, which went up.
    private void Rise(double last)
    {
        // The top is beyond the last point but one. The highest point can be on the other side of it.
        Position = _middle.Position + (2 * (_middle.Position - last));
        _phase = Math.Abs(last) < _limit ? Phase.Rise : Phase.Failed;
    }

    private void AddRise((double Position, double Value) point)
    {
        var isUp = point.Position > _middle.Position;
        if (point.Value > _middle.Value)
        {
            var last = _middle;
            _middle = point;
            (_low, _high) = isUp ? (last, _high) : (_low, last);
            Rise(last.Position);
            return;
        }

        (_low, _high) = isUp ? (_low, point) : (point, _high);
        Narrow();
    }

    private void AddInside((double Position, double Value) point)
    {
        var isAbove = point.Position > _middle.Position;
        if (point.Value > _middle.Value)
        {
            (_low, _middle, _high) = isAbove ? (_middle, point, _high) : (_low, point, _middle);
        }
        else
        {
            (_low, _high) = isAbove ? (_low, point) : (point, _high);
        }

        Narrow();
    }

    private void Narrow()
    {
        var (below, above) = (_middle.Position - _low.Position, _high.Position - _middle.Position);
        Position = above > below ? _middle.Position + (Golden * above) : _middle.Position - (Golden * below);
        var isClose = _middle.Value - Math.Min(_low.Value, _high.Value) <= Close;
        if (!isClose && Position != _middle.Position && _count < MaximumPoints)
        {
            _phase = Phase.Narrow;
            return;
        }

        // The top of a parabola through the three points. If rounding ended the search, the interval is the best estimate.
        var (slopeBelow, slopeAbove) = ((_middle.Value - _low.Value) / below, (_high.Value - _middle.Value) / above);
        var curvature = 2 * (slopeBelow - slopeAbove) / (below + above);
        (Position, Width) = isClose && curvature > 0
            ? (_middle.Position + ((((slopeBelow * above) + (slopeAbove * below)) / (below + above)) / curvature), 1 / Math.Sqrt(curvature))
            : (_middle.Position, isClose ? double.PositiveInfinity : below + above);
        _phase = Phase.Found;
    }
}
