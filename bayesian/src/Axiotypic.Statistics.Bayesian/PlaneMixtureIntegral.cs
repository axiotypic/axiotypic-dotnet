// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Integrates a function with mixtures as factors over the plane, one point at a time.</summary>
/// <remarks>
/// <para>
/// A mixture is a sum of parts. One part can have a much narrower peak than another. All points of a lattice that fits the
/// wide part can miss that peak, and then no comparison of sums shows an error. A lattice that fits the narrow part would
/// need too many points to cover the wide one.
/// </para>
/// <para>
/// At each point the parts of a mixture have shares that add up to one. So the integral is a sum of integrals, each of the
/// function times the share of one part. Each of those has a lattice of its own, which fits that part. This splits a
/// mixture only where it has to, because most mixtures need only one lattice:
/// </para>
/// <list type="bullet">
/// <item>
/// The lattice adds up the share of each part too. If it has few points near the peak of a part, or that peak seems to be
/// outside the lattice, a search for the peak tells how much the part holds. If the lattice missed something that matters,
/// the part gets its own integral.
/// </item>
/// <item>
/// A part with long tails, such as a Student t distribution, can be narrow and still look wide to a lattice that misses its
/// top. Such a part bends upward away from the top. So before each lattice, values around the peak show which parts do. A
/// part of a row usually depends on one combination of the two variables, and is then highest along a line. Two searches
/// find that line, and a third one finds the peak near it.
/// </item>
/// <item>
/// Narrow parts of two mixtures can have a peak together that neither has alone, where their two lines cross. So the same
/// search follows for pairs of parts from two mixtures. The first pairs have two parts that the lattice could have missed,
/// and the others have one. If there are very many mixtures, a limit leaves out the last pairs.
/// </item>
/// <item>If a lattice gets large and the parts of a mixture would need fewer points in separate ones, they get those.</item>
/// <item>
/// If one of several integrals fails, this starts again with one integral for everything. With long tails, that can need
/// fewer points.
/// </item>
/// <item>
/// Some mixtures have too many parts to split. They only get the checks. If a lattice missed something, one with shorter steps
/// starts there. It can then need too many points for the rest, and so this fails instead of giving a wrong value.
/// </item>
/// </list>
/// </remarks>
internal sealed class PlaneMixtureIntegral
{
    /// <summary>The most points for one function, over all of its integrals.</summary>
    internal const int MaximumEvaluations = 4 * PlaneIntegral.MaximumPoints;

    // What all parts without an integral of their own can hold together, as a share of the largest integral.
    private const double LeftOut = PlaneIntegral.Tolerance / 4;

    // A lattice can miss a part that spreads over few of its steps in some direction. This is the smallest variance in
    // steps that a normal density needs for an accurate sum. A lattice that fits the density gives 2.2. If the points nearest
    // to a very narrow part are all on one line, the variance is 0. If they are on both sides of it, it is 0.25.
    private const double SmallestVariance = 0.4;

    // The peak of a part can be outside the lattice if the negligible points at the edge hold more of it than this share.
    private const double EdgeShare = 1e-3;

    // Look for a mixture to split when a lattice has more points than this. Split it if that should leave no more than this
    // share of the points.
    private const int LargeCount = 1024;
    private const double WorthSplitting = 1.0 / 3;

    // The most points for searches of pairs after one lattice. Six mixtures of three parts usually need fewer.
    private const int MaximumOfPairs = 4096;

    // Around the peak, values at these distances in three directions show whether a part bends upward. The distance is that
    // between two points of the first lattice, in widths.
    private const double ProbeStep = 0.55;
    private const int ProbeReach = 2;
    private const int ProbeDirections = 3;
    private const int ProbePoints = 1 + (2 * ProbeReach * ProbeDirections);

    // How often one integral can start again at a narrower peak. Each of two long tails needs one, and their crossing one.
    private const int MaximumRestarts = 3;

    // The estimate of an integral from its peak and widths can be too low by about this factor.
    private const double Caution = 100;

    // The first part of each mixture, and the number of all parts.
    private readonly int[] _starts;
    private readonly int[] _mixtureOf;

    // The number of mixtures that can split. The others are after them.
    private readonly int _splittable;
    private readonly PlaneIntegral _integral = new();
    private readonly PartSum[] _parts;
    private readonly double[] _shares;

    // The integrals that are left, each with a start and the parts that it includes.
    private readonly Stack<(PlaneFrame Start, bool[] Included)> _pending = new();
    private bool[] _included;

    // Searches for the peak of one part, or of two parts from different mixtures. It is not in use if they are -1.
    private PlaneIntegral? _search;
    private int _searched = -1;
    private int _second = -1;

    // The next pair of parts to search for, and the number of points for pairs since the last lattice.
    private (bool IsSecondSeen, int First, int Second) _nextPair;
    private int _pointsOfPairs;

    // Whether the present integral is too small to need a lattice, so that only the searches for its parts are left.
    private bool _isSmall;

    // The values of each part around the peak, one part after another, and the next of those points. That is −1 if there
    // are no points left, and the number of points before the first one.
    private readonly double[] _probes;
    private int _probe = -1;
    private bool _isProbed;

    // The parts with long tails: the next one to look at, the search for where it is highest, and the results.
    private readonly LineSearch _line = new();
    private readonly Ridge?[] _ridges;
    private int _nextRidge;
    private int _direction;
    private (double X, double Y) _base;
    private (double X, double Y)? _top;
    private double _topWidth;
    private bool _isOnLine;
    private int _restarts;

    // Where the whole integral starts, whether it can still split, and whether it has.
    private PlaneFrame _start;
    private bool _canSplit;
    private bool _hasSplit;

    private PlaneFrame _prior;
    private int _largeCount;
    private double _largest;
    private double _leftOut;
    private double _total;

    /// <summary>Creates an integral that can be used again for functions with the same mixtures.</summary>
    /// <param name="sizes">The number of parts of each mixture.</param>
    /// <param name="splittable">The number of mixtures that can split. The others are after them, and only get checks.</param>
    internal PlaneMixtureIntegral(ReadOnlySpan<int> sizes, int splittable = int.MaxValue)
    {
        _splittable = splittable;
        _starts = new int[sizes.Length + 1];
        for (var m = 0; m < sizes.Length; m++)
        {
            _starts[m + 1] = _starts[m] + sizes[m];
        }

        _mixtureOf = [.. sizes.ToArray().SelectMany((size, m) => Enumerable.Repeat(m, size))];
        _parts = new PartSum[_starts[^1]];
        _included = new bool[_starts[^1]];
        _shares = new double[sizes.Length];
        _probes = new double[ProbePoints * _starts[^1]];
        _ridges = new Ridge?[_starts[^1]];
    }

    /// <summary>Gets whether the integral needs the value at another point.</summary>
    internal bool IsActive { get; private set; }

    /// <summary>Gets whether every sum settled. If not, there is no accurate value.</summary>
    internal bool IsSettled { get; private set; }

    /// <summary>Gets the first coordinate of the next point.</summary>
    internal double X { get; private set; }

    /// <summary>Gets the second coordinate of the next point.</summary>
    internal double Y { get; private set; }

    /// <summary>Gets the logarithm of the integral.</summary>
    internal double Value => IsSettled ? _total : double.NaN;

    /// <summary>Gets the number of points since the start, including those of all searches.</summary>
    internal int Evaluations { get; private set; }

    /// <summary>Starts another integral.</summary>
    /// <param name="start">A point where the function is not zero, with a guess of the widths of the peak.</param>
    /// <param name="prior">The normal density that is a factor of the function.</param>
    internal void Start(PlaneFrame start, PlaneFrame prior)
    {
        (_start, _prior, Evaluations, _canSplit) = (start, prior, 0, true);
        Array.Clear(_ridges);
        StartAll();
        GoTo(_integral);
    }

    private void StartAll()
    {
        (_searched, _second, _restarts, _hasSplit, IsSettled) = (-1, -1, 0, false, false);
        (_largest, _leftOut, _total) = (double.NegativeInfinity, 0, double.NegativeInfinity);
        _pending.Clear();
        _included = new bool[_parts.Length];
        Array.Fill(_included, true);
        Reset();
        _integral.Start(_start, _prior);
    }

    /// <summary>Takes the logarithm of the function at the next point, and chooses the one after it.</summary>
    /// <param name="value">The logarithm of the function.</param>
    /// <param name="shares">The logarithm of the share of each part in its mixture. Minus infinity is a share of zero.</param>
    /// <param name="logs">
    /// The logarithm of each part, to look for long tails. For a mixture that only gets checks, this can leave out factors of
    /// the part that are mixtures too.
    /// </param>
    internal void Add(double value, ReadOnlySpan<double> shares, ReadOnlySpan<double> logs)
    {
        Evaluations++;
        if (_isOnLine)
        {
            _line.Add(logs[_nextRidge]);
            GoOn();
            return;
        }

        for (var m = 0; m < _shares.Length; m++)
        {
            _shares[m] = ShareOfIncluded(m, shares);
            value += _shares[m];
        }

        if (_probe >= 0)
        {
            for (var p = 0; p < _parts.Length; p++)
            {
                _probes[(p * ProbePoints) + _probe] = logs[p];
            }

            _probe++;
        }
        else if (_searched >= 0)
        {
            value = ValueOf(_searched, value, shares);
            _pointsOfPairs += _second < 0 ? 0 : 1;
            _search!.Add(_second < 0 ? value : ValueOf(_second, value, shares));
        }
        else if (_integral.IsSumming)
        {
            var (x, y) = (X, Y);
            _integral.Add(value);
            AddParts(x, y, value, shares);
        }
        else
        {
            _integral.Add(value);
        }

        GoOn();
    }

    private double ShareOfIncluded(int mixture, ReadOnlySpan<double> shares)
    {
        var (first, end) = (_starts[mixture], _starts[mixture + 1]);
        if (!_included.AsSpan(first, end - first).Contains(false))
        {
            return 0;
        }

        var highest = double.NegativeInfinity;
        for (var p = first; p < end; p++)
        {
            highest = _included[p] ? Math.Max(highest, shares[p]) : highest;
        }

        if (double.IsNegativeInfinity(highest))
        {
            return highest;
        }

        var sum = 0.0;
        for (var p = first; p < end; p++)
        {
            sum += _included[p] ? Math.Exp(shares[p] - highest) : 0;
        }

        return highest + Math.Log(sum);
    }

    // The present function with only this part of its mixture.
    private double ValueOf(int part, double value, ReadOnlySpan<double> shares) =>
        double.IsNegativeInfinity(shares[part]) ? double.NegativeInfinity : value + (shares[part] - _shares[_mixtureOf[part]]);

    private void AddParts(double x, double y, double value, ReadOnlySpan<double> shares)
    {
        for (var m = 0; m < _shares.Length; m++)
        {
            if (_included.AsSpan(_starts[m], _starts[m + 1] - _starts[m]).Count(true) < 2)
            {
                continue;
            }

            for (var p = _starts[m]; p < _starts[m + 1]; p++)
            {
                if (_included[p])
                {
                    _parts[p].Add(ValueOf(p, value, shares), x - _integral.Frame.X, y - _integral.Frame.Y,
                        _integral.IsLastNegligible);
                }
            }
        }
    }

    // Whether at least two parts of a mixture hold something.
    private bool HasParts(int mixture)
    {
        var count = 0;
        for (var p = _starts[mixture]; p < _starts[mixture + 1]; p++)
        {
            count += Matters(p) ? 1 : 0;
        }

        return count > 1;
    }

    private bool CanSplit(int mixture) => _canSplit && mixture < _splittable;

    // Whether the present integral includes a part that is not zero at every point of the lattice.
    private bool Matters(int part) => _included[part] && (_isSmall || !double.IsNegativeInfinity(_parts[part].Highest));

    // Goes on until a point needs a value or everything is done.
    private void GoOn()
    {
        while (true)
        {
            if (_probe >= 0)
            {
                if (_probe < ProbePoints)
                {
                    var (x, y) = ProbePoint(_probe);
                    GoTo(x, y);
                    return;
                }

                (_probe, _isProbed) = (-1, true);
            }
            else if (_isOnLine)
            {
                if (_line.IsActive)
                {
                    var (x, y) = PointOnLine();
                    GoTo(x, y);
                    return;
                }

                TakeLine();
            }
            else if (_searched >= 0)
            {
                if (_search!.IsActive)
                {
                    GoTo(_search);
                    return;
                }

                // Only the searches for parts with long tails come before the lattice.
                var isRidge = _integral.IsFound && !_isSmall;
                if (_search.IsFound)
                {
                    if (!(isRidge ? TakeRidge() : TakePeak()) && !Retry())
                    {
                        return;
                    }
                }
                else if (_search.IsZero)
                {
                    // There is no peak to find from here. A lattice that saw only this of a part has not missed anything.
                    if (_second < 0 && !isRidge)
                    {
                        _parts[_searched].Highest = double.NegativeInfinity;
                    }

                    (_searched, _second) = (-1, -1);
                }
                else if (!Retry())
                {
                    return;
                }
            }
            else if (_integral.IsActive)
            {
                if (_integral.IsSumming && _integral.Count > _largeCount)
                {
                    _largeCount *= 2;
                    if (Split(WorthSplitting))
                    {
                        StartNext();
                        continue;
                    }
                }

                GoTo(_integral);
                return;
            }
            else if (_isSmall)
            {
                if (!SearchUnseen() && !StartNext())
                {
                    return;
                }
            }
            else if (_integral.IsFound && SearchRidges())
            {
                continue;
            }
            else if (_integral.IsFound)
            {
                var share = Caution * Math.Exp(_integral.Value - _largest);
                if (_leftOut + share <= LeftOut)
                {
                    // The other parts of its mixture matter, but this one does not, unless it has another peak.
                    _leftOut += share;
                    _isSmall = true;
                }
                else
                {
                    _integral.Continue(-Math.Log(share));
                }
            }
            else if (_integral.IsSummed)
            {
                _largest = Math.Max(_largest, _integral.Value);
                if (!SearchUnseen())
                {
                    _integral.Continue();
                }
            }
            else if (_integral.IsSettled)
            {
                _total = _total > _integral.Value ? _total + double.LogP1(Math.Exp(_integral.Value - _total))
                    : _integral.Value + double.LogP1(Math.Exp(_total - _integral.Value));
                if (!StartNext())
                {
                    return;
                }
            }
            else if (Split(1))
            {
                StartNext();
            }
            else if (!Retry())
            {
                return;
            }
        }
    }

    private void GoTo(PlaneIntegral next) => GoTo(next.X, next.Y);

    private void GoTo(double x, double y)
    {
        if (Evaluations == MaximumEvaluations)
        {
            Stop(isSettled: false);
            return;
        }

        IsActive = true;
        (X, Y) = (x, y);
    }

    private void Stop(bool isSettled) => (IsActive, IsSettled) = (false, isSettled);

    // After a failure, starts again if a split could be the reason. Otherwise this stops.
    private bool Retry()
    {
        if (!_canSplit || !_hasSplit)
        {
            Stop(isSettled: false);
            return false;
        }

        _canSplit = false;
        StartAll();
        return true;
    }

    // Starts the present integral again at a narrow peak. A lattice for that peak sees the rest too, because the check of
    // what is outside does not miss a wide one. Returns false if this has happened too often.
    private bool Restart(PlaneFrame start)
    {
        Reset();
        _integral.Start(start, _prior, double.PositiveInfinity);
        return ++_restarts <= MaximumRestarts;
    }

    // Starts the next integral. If there is none, the whole one is complete.
    private bool StartNext()
    {
        if (!_pending.TryPop(out var next))
        {
            Stop(isSettled: true);
            return false;
        }

        (_included, _restarts) = (next.Included, 0);
        Reset();
        _integral.Start(next.Start, _prior, double.PositiveInfinity);
        return true;
    }

    private void Reset()
    {
        Array.Fill(_parts, PartSum.Empty);
        (_isProbed, _nextRidge, _top) = (false, 0, null);
        (_largeCount, _nextPair, _pointsOfPairs, _isSmall) = (LargeCount, default, 0, false);
    }

    // The place of a point around the peak. The first one is the peak, and then each direction has the points in order.
    private (double X, double Y) ProbePoint(int point)
    {
        var frame = _integral.Frame;
        if (point == 0)
        {
            return (frame.X, frame.Y);
        }

        var (direction, i) = Math.DivRem(point - 1, 2 * ProbeReach);
        var steps = i < ProbeReach ? i - ProbeReach : i - ProbeReach + 1;
        var (x, y) = StepIn(direction);
        return (frame.X + (steps * x), frame.Y + (steps * y));
    }

    private (double X, double Y) StepIn(int direction)
    {
        var frame = _integral.Frame;
        var (sine, cosine) = Math.SinCos(direction * Math.PI / ProbeDirections);
        return (ProbeStep * ((cosine * frame.FirstX) + (sine * frame.SecondX)), ProbeStep * ((cosine * frame.FirstY) + (sine * frame.SecondY)));
    }

    // Finds the direction that crosses the lines of equal values of a part at the largest angle, and whether the part bends
    // upward in any direction. The part has its lowest value in that direction, because it is furthest from its top there.
    private (int Direction, bool HasLongTail) Look(int part)
    {
        var values = _probes.AsSpan(part * ProbePoints, ProbePoints);
        Span<double> line = stackalloc double[(2 * ProbeReach) + 1];
        var (best, lowest, hasLongTail) = (0, double.PositiveInfinity, false);
        for (var direction = 0; direction < ProbeDirections; direction++)
        {
            var own = values.Slice(1 + (direction * 2 * ProbeReach), 2 * ProbeReach);
            own[..ProbeReach].CopyTo(line);
            line[ProbeReach] = values[0];
            own[ProbeReach..].CopyTo(line[(ProbeReach + 1)..]);
            var end = Math.Min(line[0], line[^1]);
            (best, lowest) = end < lowest ? (direction, end) : (best, lowest);

            for (var i = 1; i < line.Length - 1; i++)
            {
                hasLongTail |= line[i - 1] - line[i] + (line[i + 1] - line[i]) > 1e-9 * (1 + Math.Abs(line[i - 1]) + Math.Abs(line[i + 1]));
            }
        }

        return (best, hasLongTail);
    }

    // Looks for parts with long tails that are narrower than a lattice around this peak would show. Returns whether another
    // point or another integral comes before that lattice.
    private bool SearchRidges()
    {
        if (_parts.Length == 0 || _isSmall)
        {
            return false;
        }

        if (!_isProbed)
        {
            _probe = 0;
            return true;
        }

        for (; _nextRidge < _parts.Length; _nextRidge++)
        {
            var p = _nextRidge;
            if (!_included[p] || _parts[p].IsChecked)
            {
                continue;
            }

            if (_ridges[p] is { } ridge)
            {
                var (frame, width) = FrameOn(ridge);
                if (width < ProbeStep)
                {
                    _parts[p].IsChecked = true;
                    StartSearch(p, -1, frame);
                    return true;
                }
            }
            else if (Look(p) is (var direction, true))
            {
                (_direction, _top) = (direction, null);
                StartLine(_integral.Frame.X, _integral.Frame.Y);
                return true;
            }
        }

        return false;
    }

    // Starts a search for the highest value of a part along a line through a place.
    private void StartLine(double x, double y)
    {
        // The top does not matter if it is further from the mean of the prior than its values reach.
        var (stepX, stepY) = StepIn(_direction);
        var (fromX, fromY) = Relative(_prior, x - _prior.X, y - _prior.Y);
        var (alongX, alongY) = Relative(_prior, stepX, stepY);
        (_base, _isOnLine) = ((x, y), true);
        _line.Start((PlaneIntegral.Farthest + double.Hypot(fromX, fromY)) / double.Hypot(alongX, alongY));
    }

    private void TakeLine()
    {
        _isOnLine = false;
        if (!_line.IsFound || (_top is null && _line.Width >= 1))
        {
            // The top is too far away, or so wide that a lattice cannot miss it.
            _nextRidge++;
            return;
        }

        var (x, y) = PointOnLine();
        if (_top is not { } first)
        {
            // A second place shows the direction of the line where the part is highest. So search along a parallel line that
            // is one standard deviation of the prior away. If the two places were closer, the direction would be less exact.
            var (stepX, stepY) = StepIn(_direction);
            var (u, v) = Relative(_prior, stepX, stepY);
            var length = double.Hypot(u, v);
            (u, v) = (u / length, v / length);
            (_top, _topWidth) = ((x, y), _line.Width);
            StartLine(_base.X - (v * _prior.FirstX) + (u * _prior.SecondX), _base.Y - (v * _prior.FirstY) + (u * _prior.SecondY));
            return;
        }

        var (widthX, widthY) = StepIn(_direction);
        _ridges[_nextRidge] = new Ridge(first.X, first.Y, x - first.X, y - first.Y, _topWidth * widthX, _topWidth * widthY);
    }

    private (double X, double Y) PointOnLine()
    {
        var (x, y) = StepIn(_direction);
        return (_base.X + (_line.Position * x), _base.Y + (_line.Position * y));
    }

    // The place on a line that is nearest to the peak, in widths of the peak. The first direction is across the line, with
    // the width of the part.
    private (PlaneFrame Frame, double Width) FrameOn(Ridge ridge)
    {
        var frame = _integral.Frame;
        var (x, y) = Relative(frame, ridge.X - frame.X, ridge.Y - frame.Y);
        var (alongX, alongY) = Relative(frame, ridge.AlongX, ridge.AlongY);
        var (widthX, widthY) = Relative(frame, ridge.WidthX, ridge.WidthY);
        var length = double.Hypot(alongX, alongY);
        (alongX, alongY) = (alongX / length, alongY / length);
        var (distance, width) = ((x * alongX) + (y * alongY), Math.Abs((widthX * alongY) - (widthY * alongX)));
        var (nearestX, nearestY) = Absolute(x - (distance * alongX), y - (distance * alongY));
        var (firstX, firstY) = Absolute(width * alongY, -width * alongX);
        var (secondX, secondY) = Absolute(alongX, alongY);
        return (new PlaneFrame(frame.X + nearestX, frame.Y + nearestY, firstX, firstY, secondX, secondY), width);

        (double, double) Absolute(double first, double second) =>
            ((first * frame.FirstX) + (second * frame.SecondX), (first * frame.FirstY) + (second * frame.SecondY));
    }

    // Turns a move in the plane into widths of a peak.
    private static (double First, double Second) Relative(PlaneFrame frame, double x, double y)
    {
        var determinant = (frame.FirstX * frame.SecondY) - (frame.FirstY * frame.SecondX);
        return (((x * frame.SecondY) - (y * frame.SecondX)) / determinant, ((y * frame.FirstX) - (x * frame.FirstY)) / determinant);
    }

    // Takes the peak near the line of a part with long tails. Returns false if this integral cannot include it.
    private bool TakeRidge()
    {
        var (p, holds, frame) = (_searched, _search!.Value, _search.Frame);
        _searched = -1;
        if (SmallestVarianceOf(frame, _integral.StepsPerUnit) / (ProbeStep * ProbeStep) >= SmallestVariance)
        {
            // A lattice around the present peak fits this one too, or they are the same.
            return true;
        }

        var share = Math.Exp(holds - Math.Max(_largest, _integral.Value));
        if (_leftOut + share <= LeftOut)
        {
            _leftOut += share;
            return true;
        }

        var mixture = _mixtureOf[p];
        if (!CanSplit(mixture) || _included.AsSpan(_starts[mixture], _starts[mixture + 1] - _starts[mixture]).Count(true) < 2)
        {
            return Restart(frame);
        }

        Separate(p, frame, isSummed: false);
        AddRest(mixture);
        StartNext();
        return true;
    }

    // Finds a part or a pair of parts that the lattice could have missed, and starts a search for its peak.
    private bool SearchUnseen()
    {
        for (var m = 0; m < _shares.Length; m++)
        {
            if (!HasParts(m))
            {
                continue;
            }

            for (var p = _starts[m]; p < _starts[m + 1]; p++)
            {
                ref var part = ref _parts[p];
                if (!part.IsChecked && Matters(p) && (_isSmall || part.Edge > EdgeShare * part.Sum
                    || part.SmallestVariance(_integral.StepsPerUnit) < SmallestVariance))
                {
                    part.IsChecked = true;
                    StartSearch(p, -1, FrameAt(part));
                    return true;
                }
            }
        }

        while (!_isSmall && _pointsOfPairs < MaximumOfPairs && NextPair() is var (first, second))
        {
            if (_mixtureOf[first] != _mixtureOf[second] && Matters(second) && HasParts(_mixtureOf[first])
                && HasParts(_mixtureOf[second]))
            {
                StartSearch(first, second, FrameAt(_parts[first]));
                return true;
            }
        }

        return false;
    }

    // Goes through the pairs whose first part had a search of its own. In the first round the second one had too.
    private (int First, int Second)? NextPair()
    {
        while (true)
        {
            var (isSecondSeen, first, second) = _nextPair;
            if (first == _parts.Length)
            {
                if (isSecondSeen)
                {
                    return null;
                }

                _nextPair = (true, 0, 0);
            }
            else if (second == _parts.Length || !_parts[first].IsChecked || !Matters(first))
            {
                _nextPair = (isSecondSeen, first + 1, isSecondSeen ? 0 : first + 2);
            }
            else
            {
                _nextPair.Second++;
                if (_parts[second].IsChecked != isSecondSeen)
                {
                    return (first, second);
                }
            }
        }
    }

    private void StartSearch(int part, int second, PlaneFrame start)
    {
        (_searched, _second) = (part, second);
        _search ??= new PlaneIntegral();
        _search.Start(start, _prior, double.PositiveInfinity);
    }

    // Compares what a part holds with what the lattice has seen of it. Returns false if this integral cannot include it.
    private bool TakePeak()
    {
        var (p, second) = (_searched, _second);
        (_searched, _second) = (-1, -1);
        var (holds, frame) = (_search!.Value, _search.Frame);
        var seen = _isSmall ? double.NegativeInfinity : SeenOf(p);

        // If the lattice has seen enough, the comparisons of the sums show any error in this part.
        if (second < 0 ? holds <= seen + Math.Log(2) : _integral.Contains(frame.X, frame.Y)
            && SmallestVarianceOf(frame, _integral.StepsPerUnit) >= SmallestVariance)
        {
            return true;
        }

        var share = Math.Exp(holds - _largest);
        if (_leftOut + share <= LeftOut)
        {
            _leftOut += share;
            return true;
        }

        if (!CanSplit(_mixtureOf[p]) || (second >= 0 && !CanSplit(_mixtureOf[second])))
        {
            return Restart(frame);
        }

        if (second < 0)
        {
            Separate(p, frame);
        }
        else
        {
            // Take out the part that the lattice has seen less of. The other one then needs a split only for that part.
            if (_parts[second].IsChecked && SeenOf(second) < seen)
            {
                (p, second, seen) = (second, p, SeenOf(second));
            }

            Separate(p, FrameAt(_parts[p]));
            var (start, own) = _pending.Pop();
            var rest = _included;
            _included = own;
            Separate(second, frame);
            _pending.Push((start, _included));
            _included = rest;
        }

        if (seen > _largest + Math.Log(LeftOut / 4))
        {
            // The sum includes some of this part, so add up the others again.
            AddRest(_mixtureOf[p]);
            StartNext();
        }

        return true;
    }

    // What the lattice has seen of a part.
    private double SeenOf(int part) => _parts[part].Highest + Math.Log(_parts[part].Sum) + _integral.LogCell;

    // Splits the mixture that saves the most points, if that leaves no more than the given share of them. A narrow part
    // needs short steps, and a wide one then needs many of them. In a lattice of its own it can have longer steps. A part
    // that is negligible at every point does not count. If it matters elsewhere, it needs a lattice of its own anyway.
    private bool Split(double mostLeft)
    {
        var (best, fewest) = (-1, mostLeft * _integral.Count);
        for (var m = 0; m < _shares.Length && CanSplit(m); m++)
        {
            var (last, count, left) = (-1, 0, 0.0);
            for (var p = _starts[m]; p < _starts[m + 1]; p++)
            {
                if (_included[p] && _parts[p].Highest >= _integral.Lowest)
                {
                    (last, count, left) = (p, count + 1, left + _parts[p].PointsAlone);
                }
            }

            if (count > 1 && left <= fewest)
            {
                (best, fewest) = (last, left);
            }
        }

        if (best < 0)
        {
            return false;
        }

        Separate(best, FrameAt(_parts[best]));
        AddRest(_mixtureOf[best]);
        return true;
    }

    // Adds another integral of the present function, which has lost a part of this mixture. It starts at the highest value
    // of the parts that are left. Before the lattice, that is the present peak.
    private void AddRest(int mixture)
    {
        var highest = -1;
        for (var p = _starts[mixture]; p < _starts[mixture + 1]; p++)
        {
            highest = Matters(p) && (highest < 0 || _parts[p].Highest > _parts[highest].Highest) ? p : highest;
        }

        _pending.Push((highest < 0 ? _integral.Frame : FrameAt(_parts[highest]), _included));
    }

    private PlaneFrame FrameAt(in PartSum part) =>
        _integral.Frame with { X = _integral.Frame.X + part.X, Y = _integral.Frame.Y + part.Y };

    // Gives a part its own integral, and takes it out of the present one. Parts of its mixture that are zero at every point
    // of the lattice go too.
    private void Separate(int part, PlaneFrame start, bool isSummed = true)
    {
        var mixture = _mixtureOf[part];
        var (own, rest) = (_included.ToArray(), _included.ToArray());
        for (var p = _starts[mixture]; p < _starts[mixture + 1]; p++)
        {
            (own[p], rest[p]) = (p == part, p != part && _included[p] && (!isSummed || Matters(p)));
        }

        _pending.Push((start, own));
        (_included, _hasSplit) = (rest, true);
    }

    private static double SmallestVarianceOf(PlaneFrame frame, (double, double, double, double) steps) =>
        SmallestVarianceOf((frame.FirstX * frame.FirstX) + (frame.SecondX * frame.SecondX),
            (frame.FirstY * frame.FirstY) + (frame.SecondY * frame.SecondY),
            (frame.FirstX * frame.FirstY) + (frame.SecondX * frame.SecondY), steps);

    // The smallest variance of a density in any direction, in steps of the lattice.
    private static double SmallestVarianceOf(double xx, double yy, double xy,
        (double FirstX, double FirstY, double SecondX, double SecondY) steps)
    {
        var first = Covariance(steps.FirstX, steps.FirstY, steps.FirstX, steps.FirstY);
        var second = Covariance(steps.SecondX, steps.SecondY, steps.SecondX, steps.SecondY);
        var both = Covariance(steps.FirstX, steps.FirstY, steps.SecondX, steps.SecondY);
        return ((first + second) / 2) - double.Hypot((first - second) / 2, both);

        double Covariance(double a, double b, double c, double d) => (a * c * xx) + (((a * d) + (b * c)) * xy) + (b * d * yy);
    }

    // The line where a part with long tails is highest: a place on it, a move along it, and a move away from it by the width
    // of the part.
    private readonly record struct Ridge(double X, double Y, double AlongX, double AlongY, double WidthX, double WidthY);

    // Sums over the lattice of the function with one part of a mixture, divided by its highest value. The first one is
    // about the number of points near its peak. The others give its mean and covariance.
    private struct PartSum
    {
        internal static readonly PartSum Empty = new() { Highest = double.NegativeInfinity };

        // The highest value, and where it is from the center of the lattice.
        internal double Highest;
        internal double X;
        internal double Y;

        internal double Sum;
        private double _sumX;
        private double _sumY;
        private double _sumXX;
        private double _sumYY;
        private double _sumXY;

        // The part of the sum at the edge of the lattice.
        internal double Edge;

        // The number of points where this part is not negligible.
        private int _count;
        internal bool IsChecked;

        // About how many points this part needs in a lattice that fits it.
        internal readonly double PointsAlone => _count * Math.Min(1, PlaneIntegral.UsualSum / Sum);

        internal void Add(double value, double x, double y, bool isEdge)
        {
            if (value > Highest)
            {
                var scale = Math.Exp(Highest - value);
                (Sum, Edge, _sumX, _sumY) = (Sum * scale, Edge * scale, _sumX * scale, _sumY * scale);
                (_sumXX, _sumYY, _sumXY) = (_sumXX * scale, _sumYY * scale, _sumXY * scale);
                (Highest, X, Y) = (value, x, y);
            }

            // This also leaves out NaN. A value of zero adds nothing, and has no ratio to a highest value of zero.
            if (value >= Highest - 40 && !double.IsNegativeInfinity(value))
            {
                var term = Math.Exp(value - Highest);
                _count += value >= Highest - PlaneIntegral.Negligible ? 1 : 0;
                Sum += term;
                Edge += isEdge ? term : 0;
                _sumX += term * x;
                _sumY += term * y;
                _sumXX += term * x * x;
                _sumYY += term * y * y;
                _sumXY += term * x * y;
            }
        }

        // The variance in steps of the lattice, in the direction where it is smallest.
        internal readonly double SmallestVariance((double FirstX, double FirstY, double SecondX, double SecondY) steps)
        {
            var (meanX, meanY) = (_sumX / Sum, _sumY / Sum);
            return SmallestVarianceOf((_sumXX / Sum) - (meanX * meanX), (_sumYY / Sum) - (meanY * meanY),
                (_sumXY / Sum) - (meanX * meanY), steps);
        }
    }
}
