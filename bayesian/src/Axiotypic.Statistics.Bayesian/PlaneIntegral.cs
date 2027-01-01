// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Integrates a positive function of two variables over the plane, one point at a time.</summary>
/// <remarks>
/// <para>
/// The caller evaluates the logarithm of the function at (<see cref="X"/>, <see cref="Y"/>) and passes it to
/// <see cref="Add"/>, until <see cref="IsActive"/> is false. So a caller with many functions can evaluate the next point
/// of all of them in one pass, however many points each one needs.
/// </para>
/// <para>
/// The search first looks for the peak, and for the directions and widths that make the function there look like a
/// standard normal density. The integral is then a sum over the points of a triangular lattice in those directions. For a
/// smooth function that falls to zero on every side, the error of this sum falls exponentially as the points get closer.
/// See Trefethen and Weideman (2014), https://doi.org/10.1137/130932132. The lattice grows outward from the peak until
/// every point on its edge is negligible.
/// </para>
/// <para>
/// The points of a lattice lie on parallel lines in three ways. Leaving out every second line gives a lattice with half of
/// the points, and so three coarser sums that need no new point. The sum has settled when its logarithm differs from all
/// three by no more than <see cref="Tolerance"/>. One of them is not enough. If the function is rough in one direction
/// only, a coarser lattice can have the same spacing in that direction, and then has the same error. Until the sum has
/// settled, each refinement doubles the number of points in the two directions with the largest differences.
/// </para>
/// <para>
/// Two more checks catch what these comparisons cannot see. A ripple that fits the lattice also fits the coarser ones, so
/// lattices in one or two other places must give the same sum. And around a very narrow peak, a wide part that is too low for the
/// lattice can still hold a lot. If the points outside the lattice suggest that, the lattice grows until it includes that
/// part or has too many points.
/// </para>
/// <para>
/// The calculation pauses when it has found the peak, and again when the sum has settled but the region outside the
/// lattice is not checked yet. The caller can then stop or call <see cref="Continue"/>.
/// </para>
/// </remarks>
internal sealed class PlaneIntegral
{
    /// <summary>The largest difference between the logarithms of the sum and of a coarser one.</summary>
    internal const double Tolerance = 1e-6;

    /// <summary>The number of points in the first lattice that stand for the area of a normal density.</summary>
    /// <remarks>That is the integral of the density divided by its peak and by the area for each point.</remarks>
    internal const double UsualSum = 24;

    /// <summary>The most points in the lattice of one function.</summary>
    internal const int MaximumPoints = 1 << 16;

    // The distance between neighbors, in standard deviations of a normal density with the same peak. For a normal density,
    // the coarser sums have a relative error of 2 exp(-2π² / (3 Spacing²)), or 7e-10. That leaves room for others: with
    // yes or no answers, a longer step needs fewer points at first, but then a refinement for most groups.
    private const double Spacing = 0.55;

    // A point is negligible below exp(-23), or 1e-10, of the peak. For a normal density that is also the share of the
    // integral beyond such points.
    internal const double Negligible = 23;

    // How far to move the lattice for the two other places that check a sum, in multiples of its two steps. A ripple with m
    // and n waves in the two steps adds the same error at each point of a lattice, and the move changes that error. With one
    // other place, the errors can be equal, just before and after the top of a wave. A numerical search found these two. For
    // all m and n up to six, if the errors at both are within 1e-6 of the one at the first place, that one is below 1.3e-5.
    private static readonly (double First, double Second)[] s_places =
        [(0.7967794613151014, 0.857485845756469), (0.6739250690939304, 0.5715446280733264)];

    // The third place is not necessary if the first two agree so closely that the function is almost certainly smooth.
    private const double Coincidence = Tolerance / 100;

    // How far from its mean a normal prior reaches, in standard deviations. The probability of a value further away is
    // about 1e-14.
    internal const double Farthest = 8;

    // The number of points on each side of a box around the lattice.
    private const int SidePoints = 8;

    // The number of looks at the peak that ask for a close fit.
    private const int CloseLooks = 5;

    private const int MaximumLooks = 100;

    // By how much a value can be higher than the fit before the search looks again.
    private const double HighestSurprise = 0.5;

    // Below this, rounding errors in the values are not small next to one. The function can then seem to have a peak
    // anywhere on the side of a very narrow one.
    private const double LowestPeak = -1e13;

    // The largest multiple of a step in the first lattice that needs no larger table of points, and the largest of all.
    private const int FirstExtent = 16;
    private const int MaximumExtent = 2048;

    // Move the reference before a value this far above it can make the sums overflow.
    private const double HighestValue = 300;

    // The logarithm of the most by which the error of a small part can be larger. It still has an accuracy of 1%.
    private static readonly double s_highestExcess = Math.Log(0.01 / Tolerance);

    // The points of one look, in the present directions and widths. The next point is the proposed center.
    private static readonly (int First, int Second)[] s_look = [(-1, 0), (1, 0), (0, -1), (0, 1), (1, 1)];

    private readonly double[] _look = new double[s_look.Length];
    private Phase _phase = Phase.Settled;
    private int _looks;
    private int _looked;
    private double _farthestMove;

    // The normal prior, which limits the region where the function can matter.
    private PlaneFrame _prior;

    // The center and the two steps from it. While searching, a step is one width long.
    private double _centerX;
    private double _centerY;
    private Step _first;
    private Step _second;
    private double _peak;

    // The proposal of the last look: the move in units of the old steps, how much higher the function should be there, the
    // new steps, and how far the widths changed.
    private double _moveFirst;
    private double _moveSecond;
    private double _rise;
    private Step _nextFirst;
    private Step _nextSecond;
    private double _change;

    // The points of the lattice in the order found, as multiples of the two steps. The first _added have a term, which is
    // exp(value - _reference). A term above the limit is not negligible.
    private (int First, int Second)[] _points = new (int, int)[512];
    private double[] _terms = new double[512];
    private int _count;
    private int _added;
    private double _reference;
    private double _limit;

    // The largest difference between sums, how far below the peak a value is negligible, and whether that is further than
    // at the start.
    private double _tolerance;
    private double _negligible;
    private bool _isLowered;

    // The sum over the moved lattice, and the next of its points. That is a point of the list with both multiples even, or
    // with the given ones odd.
    private double _movedSum;
    private int _place;
    private int _moved;
    private int _oddFirst;
    private int _oddSecond;

    private Surroundings _outside;

    // Whether each point within the extent is in the list.
    private bool[] _known = [];
    private int _extent;

    // The sum of all terms, and the sums over the points where the first multiple, the second one or their sum is even.
    private double _sum;
    private double _evenFirst;
    private double _evenSecond;
    private double _evenBoth;

    // The first phases need the value at a point. The calculation pauses at Found and at Summed.
    private enum Phase { Center, Look, Proposal, Lattice, Moved, Outside, Found, Summed, Settled, Failed }

    // A step in the two variables of the function, and in units of the widths at the peak.
    private readonly record struct Step(double X, double Y, double Across, double Along)
    {
        public static Step operator +(Step left, Step right) =>
            new(left.X + right.X, left.Y + right.Y, left.Across + right.Across, left.Along + right.Along);

        public static Step operator *(double scale, Step step) =>
            new(scale * step.X, scale * step.Y, scale * step.Across, scale * step.Along);

        internal double Dot(Step other) => (Across * other.Across) + (Along * other.Along);
    }

    /// <summary>Gets whether the integral needs the value at another point.</summary>
    internal bool IsActive => _phase < Phase.Found;

    /// <summary>Gets whether the search is over and the sum has not started.</summary>
    internal bool IsFound => _phase == Phase.Found;

    /// <summary>Gets whether the next point belongs to the lattice.</summary>
    internal bool IsSumming => _phase == Phase.Lattice;

    /// <summary>Gets whether the search failed because the function is zero around the start.</summary>
    /// <remarks>
    /// A very low value also counts as zero if it is the same at every point. So the function has no slope there to climb.
    /// </remarks>
    internal bool IsZero { get; private set; }

    /// <summary>Gets whether the sum over the lattice settled, but the region outside is not checked yet.</summary>
    internal bool IsSummed => _phase == Phase.Summed;

    /// <summary>Gets whether the sum settled. If it did not, there is no accurate value.</summary>
    internal bool IsSettled => _phase == Phase.Settled;

    /// <summary>Gets the first coordinate of the next point.</summary>
    internal double X { get; private set; }

    /// <summary>Gets the second coordinate of the next point.</summary>
    internal double Y { get; private set; }

    /// <summary>Gets the logarithm of the integral.</summary>
    /// <remarks>
    /// After the search, this is the integral of a normal density with the same peak and widths. It is only an estimate
    /// until <see cref="IsSettled"/> is true.
    /// </remarks>
    internal double Value { get; private set; } = double.NaN;

    /// <summary>Gets the peak that the search found, with the directions and widths there.</summary>
    internal PlaneFrame Frame { get; private set; }

    /// <summary>Gets the number of points in the lattice, including those that have no value yet.</summary>
    internal int Count => _count;

    /// <summary>Gets the inverse of the two steps of the lattice, which turns a move in the plane into a number of steps.</summary>
    internal (double FirstX, double FirstY, double SecondX, double SecondY) StepsPerUnit
    {
        get
        {
            var determinant = (_first.X * _second.Y) - (_first.Y * _second.X);
            return (_second.Y / determinant, -_second.X / determinant, -_first.Y / determinant, _first.X / determinant);
        }
    }

    /// <summary>Gets the logarithm of the area that each point of the lattice stands for.</summary>
    internal double LogCell => Math.Log(Math.Abs((_first.X * _second.Y) - (_first.Y * _second.X)));

    /// <summary>Gets the logarithm of the lowest value that is not negligible in the lattice.</summary>
    internal double Lowest => _peak - _negligible;

    /// <summary>Gets whether the last value of the lattice was too low to add its neighbors.</summary>
    internal bool IsLastNegligible { get; private set; }

    /// <summary>Gets the number of points since the start, including those of the search.</summary>
    internal int Evaluations { get; private set; }

    /// <summary>Starts another integral.</summary>
    /// <param name="start">A point where the function is not zero, with a guess of the widths of the peak.</param>
    /// <param name="prior">The normal density that is a factor of the function.</param>
    /// <param name="farthestMove">The longest move of the search, in widths.</param>
    internal void Start(PlaneFrame start, PlaneFrame prior, double farthestMove = 4)
    {
        (_centerX, _centerY) = (start.X, start.Y);
        _first = new Step(start.FirstX, start.FirstY, 1, 0);
        _second = new Step(start.SecondX, start.SecondY, 0, 1);
        (_looks, _looked, Evaluations, _count) = (0, 0, 0, 0);
        (_prior, _farthestMove) = (prior, farthestMove);
        _phase = Phase.Center;
        (X, Y) = (start.X, start.Y);
        (Value, IsZero) = (double.NaN, false);
    }

    /// <summary>Goes on after a pause. Returns whether that needs another point.</summary>
    /// <param name="logExcess">
    /// The logarithm of how much larger a total is, if this integral is a small part of it. The error can then be larger too.
    /// </param>
    internal bool Continue(double logExcess = 0)
    {
        if (_phase == Phase.Found)
        {
            StartLattice(Math.Clamp(logExcess, 0, s_highestExcess));
        }
        else if (_phase == Phase.Summed)
        {
            StartOutside();
        }

        return IsActive;
    }

    /// <summary>Takes the logarithm of the function at the next point, and chooses the one after it.</summary>
    internal void Add(double value)
    {
        Evaluations++;
        switch (_phase)
        {
            case Phase.Center:
                _peak = value;
                if (double.IsNegativeInfinity(value))
                {
                    (_phase, IsZero) = (Phase.Failed, true);
                    return;
                }

                StartLook();
                return;
            case Phase.Look:
                _look[_looked++] = value;
                if (_looked < s_look.Length)
                {
                    MoveTo(s_look[_looked].First, s_look[_looked].Second);
                    return;
                }

                Propose();
                return;
            case Phase.Proposal:
                Accept(value);
                return;
            case Phase.Lattice:
                AddPoint(value);
                return;
            case Phase.Moved:
                AddMoved(value);
                return;
            case Phase.Outside:
                AddOutside(value);
                return;
            default:
                throw new InvalidOperationException("The integral needs no other point.");
        }
    }

    /// <summary>Returns whether the point of the lattice that is nearest to a place has a value.</summary>
    internal bool Contains(double x, double y)
    {
        var (first, second) = Nearest(x, y);
        return Math.Max(Math.Abs(first), Math.Abs(second)) <= _extent && _known[Index((int)first, (int)second)];
    }

    private (double First, double Second) Nearest(double x, double y)
    {
        var (moveX, moveY, inverse) = (x - _centerX, y - _centerY, StepsPerUnit);
        return (Math.Round((moveX * inverse.FirstX) + (moveY * inverse.FirstY)),
            Math.Round((moveX * inverse.SecondX) + (moveY * inverse.SecondY)));
    }

    private void MoveTo(double first, double second)
    {
        X = _centerX + (first * _first.X) + (second * _second.X);
        Y = _centerY + (first * _first.Y) + (second * _second.Y);
    }

    private void StartLook()
    {
        (_phase, _looked) = (Phase.Look, 0);
        MoveTo(s_look[0].First, s_look[0].Second);
    }

    // Fits a quadratic function through the center and the points of the look. Its top becomes the center, and its
    // curvature gives the directions and widths.
    private void Propose()
    {
        var (left, right, below, above, corner) = (_look[0], _look[1], _look[2], _look[3], _look[4]);
        if (_looks == 0 && !(_peak > LowestPeak) && !_look.AsSpan().ContainsAnyExcept(_peak))
        {
            (_phase, IsZero) = (Phase.Failed, true);
            return;
        }

        // The fitted function is peak + g't - t'Mt / 2. These are the elements of M.
        var first = _peak - left + (_peak - right);
        var second = _peak - below + (_peak - above);
        var both = right - _peak + (above - corner);
        if (!double.IsFinite(first + second + both))
        {
            // A point outside the possible values, or with a likelihood of NaN, says nothing about the function near the
            // center, so look closer.
            (_moveFirst, _moveSecond, _change) = (0, 0, double.PositiveInfinity);
            (_nextFirst, _nextSecond) = (0.25 * _first, 0.25 * _second);
        }
        else
        {
            // Turn to the two directions in which the fitted function has no product term.
            var (sine, cosine) = Math.SinCos(0.5 * Math.Atan2(2 * both, first - second));
            var (slopeFirst, slopeSecond) = ((right - left) / 2, (above - below) / 2);
            var product = 2 * sine * cosine * both;
            var major = Fit((cosine * cosine * first) + product + (sine * sine * second),
                (cosine * slopeFirst) + (sine * slopeSecond));
            var minor = Fit((sine * sine * first) - product + (cosine * cosine * second),
                (cosine * slopeSecond) - (sine * slopeFirst));
            _moveFirst = (cosine * major.Move) - (sine * minor.Move);
            _moveSecond = (sine * major.Move) + (cosine * minor.Move);
            _nextFirst = major.Width * ((cosine * _first) + (sine * _second));
            _nextSecond = minor.Width * ((cosine * _second) + (-sine * _first));
            _change = Math.Max(major.Change, minor.Change);
            _rise = major.Rise + minor.Rise;
        }

        _phase = Phase.Proposal;
        MoveTo(_moveFirst, _moveSecond);
    }

    // Returns the top and the width of a parabola with this curvature and slope at the center, in units of the old width,
    // and how much higher the top is. The change is infinite if there is no top.
    private (double Move, double Rise, double Width, double Change) Fit(double curvature, double slope)
    {
        if (!(curvature > 0))
        {
            // The function bends upward here, or is flat. Climb with longer steps.
            return (Math.Sign(slope), 0, 2, double.PositiveInfinity);
        }

        var width = Math.Min(1 / Math.Sqrt(curvature), 8);
        var change = Math.Max(width, 1 / width);
        // Where the function has nearly a corner, its curvature between three points depends on their distance. Full
        // changes can then go back and forth between a small and a large width, so make smaller ones.
        var move = Math.Clamp(slope / curvature, -_farthestMove, _farthestMove);
        return (move, move * (slope - (0.5 * curvature * move)), _looks < CloseLooks ? width : Math.Sqrt(width), change);
    }

    // Moves to the proposed center unless another point is higher. So every move climbs, and the search cannot go back and
    // forth where the function is far from a quadratic one.
    private void Accept(double value)
    {
        var (first, second) = (0.0, 0.0);
        // The top of a wide peak can be on a narrow one that every look has missed. So the widths fit only if the function is
        // about as high there as the fit says.
        var isFit = !(value - _peak > _rise + HighestSurprise);
        if (value >= _peak)
        {
            (_peak, first, second) = (value, _moveFirst, _moveSecond);
        }

        for (var i = 0; i < s_look.Length; i++)
        {
            if (_look[i] > _peak)
            {
                (_peak, first, second) = (_look[i], s_look[i].First, s_look[i].Second);
            }
        }

        MoveTo(first, second);
        (_centerX, _centerY) = (X, Y);
        (_first, _second) = (_nextFirst, _nextSecond);

        // Points far from the peak of a skewed function give widths that are too large, and a lattice with long steps then
        // needs a refinement, which costs more than another look. At a corner the fit may never come this close, so after a
        // few looks accept a rougher one.
        var (ratio, distance) = _looks < CloseLooks ? (1.5, 0.5) : (4, 3);
        if (isFit && _change <= ratio && (first * first) + (second * second) <= distance * distance)
        {
            Frame = new PlaneFrame(_centerX, _centerY, _first.X, _first.Y, _second.X, _second.Y);
            Value = _peak + Math.Log(2 * Math.PI) + LogCell;
            _phase = _peak > LowestPeak && double.IsFinite(Value) ? Phase.Found : Phase.Failed;
        }
        else if (++_looks == MaximumLooks)
        {
            _phase = Phase.Failed;
        }
        else
        {
            StartLook();
        }
    }

    private void StartLattice(double logExcess)
    {
        // Two steps of equal length with an angle of 60 degrees between them.
        var (across, along) = (_first with { Across = 1, Along = 0 }, _second with { Across = 0, Along = 1 });
        _first = Spacing * across;
        _second = Spacing * ((0.5 * across) + (Math.Sqrt(0.75) * along));
        Value = double.NaN;
        (_tolerance, _negligible) = (Tolerance * Math.Exp(logExcess), Negligible - logExcess);
        (_reference, _limit) = (_peak, Math.Exp(-_negligible));
        _isLowered = false;
        (_count, _added, _extent) = (0, 0, FirstExtent);
        MarkKnown(0);
        Find(0, 0);
        _terms[_added++] = 1;
        (_sum, _evenFirst, _evenSecond, _evenBoth) = (1, 1, 1, 1);
        FindNeighbors(0, 0);
        _phase = Phase.Lattice;
        MoveTo(_points[_added].First, _points[_added].Second);
    }

    private void AddPoint(double value)
    {
        if (!Raise(value))
        {
            return;
        }

        var term = Math.Exp(value - _reference);
        var (first, second) = _points[_added];
        _terms[_added++] = term;
        AddTerm(first, second, term);
        IsLastNegligible = !(term > _limit);
        if (!IsLastNegligible)
        {
            FindNeighbors(first, second);
        }

        GoOn();
    }

    // Keeps the highest value, and the terms small enough to add up. Returns false if the value has no use.
    private bool Raise(double value)
    {
        // This also refuses NaN.
        if (!(value < double.PositiveInfinity))
        {
            _phase = Phase.Failed;
            return false;
        }

        if (value > _peak)
        {
            _peak = value;
            if (value > _reference + HighestValue)
            {
                ChangeReference(value);
            }

            _limit = Math.Exp(_peak - _reference - _negligible);
        }

        return true;
    }

    // Moves to the next point of the lattice. If there is none, compares the sums.
    private void GoOn()
    {
        while (_added == _count && _phase == Phase.Lattice)
        {
            // Each point of a coarser lattice stands for twice the area.
            var (first, second, both) = (Difference(2 * _evenFirst), Difference(2 * _evenSecond), Difference(2 * _evenBoth));
            if (Math.Max(first, Math.Max(second, both)) <= _tolerance)
            {
                _phase = Phase.Moved;
                StartMoved(0);
                return;
            }

            Refine(first, second, both);
        }

        if (_count > MaximumPoints)
        {
            _phase = Phase.Failed;
        }

        if (_phase == Phase.Lattice)
        {
            MoveTo(_points[_added].First, _points[_added].Second);
        }
    }

    // Adds up a lattice in another place, with steps twice as long both ways. It has a quarter of the points.
    private void StartMoved(int place)
    {
        (_place, _movedSum, _moved, _oddFirst, _oddSecond) = (place, 0, -1, 0, 0);
        NextMoved();
    }

    private void AddMoved(double value)
    {
        if (Raise(value))
        {
            _movedSum += Math.Exp(value - _reference);
            NextMoved();
        }
    }

    private void NextMoved()
    {
        while (++_moved < _count)
        {
            var (first, second) = _points[_moved];
            if ((first & 1) == _oddFirst && (second & 1) == _oddSecond)
            {
                MoveTo(first + s_places[_place].First, second + s_places[_place].Second);
                return;
            }
        }

        var isHalf = (_oddFirst | _oddSecond) != 0;
        var difference = Difference((isHalf ? 2 : 4) * _movedSum);
        var (evenFirst, evenSecond, evenBoth) = (Difference(2 * _evenFirst), Difference(2 * _evenSecond), Difference(2 * _evenBoth));
        if (difference <= _tolerance)
        {
            if (_place == 0 && difference > Coincidence)
            {
                StartMoved(1);
                return;
            }

            Value = _reference + Math.Log(_sum) + LogCell;
            _phase = double.IsFinite(Value) ? Phase.Summed : Phase.Failed;
            return;
        }

        if (!isHalf)
        {
            // These steps can be too long for a function that the coarser sums above get right. So add the points that
            // complete the best of those three lattices.
            (_oddFirst, _oddSecond) = evenBoth <= Math.Min(evenFirst, evenSecond) ? (1, 1) : evenFirst <= evenSecond ? (0, 1) : (1, 0);
            _moved = -1;
            NextMoved();
            return;
        }

        _phase = Phase.Lattice;
        Refine(evenFirst, evenSecond, evenBoth);
        GoOn();
    }

    // Checks whether the region outside the lattice can matter. The prior limits that region to an ellipse. Its axes and
    // half their lengths, in widths of the peak, come from the singular values of the prior relative to the peak.
    private void StartOutside()
    {
        var determinant = (Frame.FirstX * Frame.SecondY) - (Frame.FirstY * Frame.SecondX);
        var (a, c) = Relative(_prior.FirstX, _prior.FirstY);
        var (b, d) = Relative(_prior.SecondX, _prior.SecondY);
        var (x, y) = Relative(_prior.X - Frame.X, _prior.Y - Frame.Y);
        var (xx, yy, xy) = ((a * a) + (b * b), (c * c) + (d * d), (a * c) + (b * d));
        var longest = Math.Sqrt(((xx + yy) / 2) + double.Hypot((xx - yy) / 2, xy));
        var shortest = Math.Abs((a * d) - (b * c)) / longest;
        var (sine, cosine) = Math.SinCos(0.5 * Math.Atan2(2 * xy, xx - yy));
        var reachLong = (Farthest * longest) + Math.Abs((cosine * x) + (sine * y));
        var reachShort = (Farthest * shortest) + Math.Abs((cosine * y) - (sine * x));

        // The sum in the same units: the peak has a height of about one, and a width of one in every direction.
        var total = _sum * Math.Abs((_first.Across * _second.Along) - (_first.Along * _second.Across));
        var allowed = _tolerance * total;
        var area = 4 * reachLong * reachShort;
        if (_limit * area <= allowed && !_isLowered)
        {
            _phase = Phase.Settled;
            return;
        }

        if (!double.IsFinite(area))
        {
            _phase = Phase.Failed;
            return;
        }

        // Start with a box so small that half of the allowed error covers all negligible values in it.
        var side = Math.Sqrt(allowed / (8 * _limit));
        _outside = new Surroundings
        {
            LongX = (cosine * Frame.FirstX) + (sine * Frame.SecondX),
            LongY = (cosine * Frame.FirstY) + (sine * Frame.SecondY),
            ShortX = (cosine * Frame.SecondX) - (sine * Frame.FirstX),
            ShortY = (cosine * Frame.SecondY) - (sine * Frame.FirstY),
            ReachLong = reachLong,
            ReachShort = reachShort,
            Long = Math.Min(side, reachLong),
            Short = Math.Min(side, reachShort),
            Allowed = _isLowered ? double.PositiveInfinity : allowed / 2,
            Limit = allowed / area,
            Next = -1,
        };
        _phase = Phase.Outside;
        NextOutside();

        (double, double) Relative(double x, double y) =>
            (((x * Frame.SecondY) - (y * Frame.SecondX)) / determinant, ((y * Frame.FirstX) - (x * Frame.FirstY)) / determinant);
    }

    // Adds the part of the plane that a point outside the lattice stands for. If the function only falls outward, its
    // values between two boxes are no higher than those on the inner one.
    private void AddOutside(double value)
    {
        if (!Raise(value))
        {
            return;
        }

        var term = Math.Exp(value - _reference);
        if (term > _limit)
        {
            // This is not negligible. If it is not in the lattice, the lattice has to grow from here too.
            var (first, second) = Nearest(X, Y);
            if (!(Math.Max(Math.Abs(first), Math.Abs(second)) <= MaximumExtent))
            {
                _phase = Phase.Failed;
                return;
            }

            var count = _count;
            Find((int)first, (int)second);
            if (_count > count || _phase == Phase.Failed)
            {
                Grow();
                return;
            }
        }
        else
        {
            _outside.Sum += term * _outside.Area;
            _outside.Highest = Math.Max(_outside.Highest, term);
        }

        NextOutside();
    }

    private void NextOutside()
    {
        ref var box = ref _outside;
        while (true)
        {
            var (nextLong, nextShort) = (Math.Min(2 * box.Long, box.ReachLong), Math.Min(2 * box.Short, box.ReachShort));
            if (++box.Next < 4 * SidePoints)
            {
                // Two points on opposite sides at a time. The first half is on the short sides of the box.
                var sign = (box.Next & 1) == 0 ? 1 : -1;
                var along = ((((box.Next >> 1) % SidePoints) + 0.5) * 2 / SidePoints) - 1;
                var isShort = box.Next < 2 * SidePoints;
                box.Area = (isShort ? (nextLong - box.Long) * nextShort : (nextShort - box.Short) * box.Long) * 2 / SidePoints;
                if (box.Area > 0)
                {
                    var (x, y) = isShort ? (sign * box.Long, along * nextShort) : (along * box.Long, sign * box.Short);
                    X = Frame.X + (x * box.LongX) + (y * box.ShortX);
                    Y = Frame.Y + (x * box.LongY) + (y * box.ShortY);
                    return;
                }

                continue;
            }

            var rest = 4 * ((box.ReachLong * box.ReachShort) - (nextLong * nextShort));
            if (box.Sum > box.Allowed)
            {
                // Lower the limit until all negligible values together are too small to matter. Then look at the boxes once
                // more, because the lattice may not reach what this look has found.
                _isLowered = true;
                _limit = box.Limit;
                _negligible = _peak - _reference - Math.Log(_limit);
                Grow();
                return;
            }

            if (box.Sum + (box.Highest * rest) <= box.Allowed)
            {
                _phase = Phase.Settled;
                return;
            }

            (box.Long, box.Short, box.Highest, box.Next) = (nextLong, nextShort, 0, -1);
        }
    }

    // Goes on with the lattice after the limit changed or a point was added.
    private void Grow()
    {
        if (_phase != Phase.Failed)
        {
            _phase = Phase.Lattice;
            Value = double.NaN;
            FindAllNeighbors();
            GoOn();
        }
    }

    private double Difference(double other) => Math.Abs(Math.Log(_sum) - Math.Log(other));

    private void AddTerm(int first, int second, double term)
    {
        _sum += term;
        _evenFirst += (first & 1) == 0 ? term : 0;
        _evenSecond += (second & 1) == 0 ? term : 0;
        _evenBoth += ((first + second) & 1) == 0 ? term : 0;
    }

    private void ChangeReference(double reference)
    {
        var scale = Math.Exp(_reference - reference);
        for (var i = 0; i < _added; i++)
        {
            _terms[i] *= scale;
        }

        (_sum, _evenFirst, _evenSecond, _evenBoth) = (_sum * scale, _evenFirst * scale, _evenSecond * scale, _evenBoth * scale);
        _movedSum *= scale;
        _outside.Sum *= scale;
        _outside.Highest *= scale;
        _outside.Allowed *= scale;
        _outside.Limit *= scale;
        _reference = reference;
    }

    // Doubles the number of points. Of the three ways to do so, each halves the distance between the lines in two of the
    // three directions. Leave the direction with the smallest difference as it is.
    private void Refine(double evenFirst, double evenSecond, double evenBoth)
    {
        // The old multiples (i, j) become (a i + b j, c i + d j).
        int a, b, c, d;
        if (evenBoth <= Math.Min(evenFirst, evenSecond))
        {
            (a, b, c, d) = (1, 1, 1, -1);
            (_first, _second) = (0.5 * (_first + _second), 0.5 * (_first + (-1 * _second)));
        }
        else if (evenSecond <= evenFirst)
        {
            (a, b, c, d) = (2, 0, 0, 1);
            _first = 0.5 * _first;
        }
        else
        {
            (a, b, c, d) = (1, 0, 0, 2);
            _second = 0.5 * _second;
        }

        // Choose the two shortest steps for the new lattice, with an angle of at most 90 degrees between them. The six
        // nearest neighbors of a point are then one step away, or one step forward and one back. This is Lagrange's method.
        while (true)
        {
            if (_first.Dot(_first) > _second.Dot(_second))
            {
                (_first, _second, a, b, c, d) = (_second, _first, c, d, a, b);
            }

            var turns = (int)Math.Round(_first.Dot(_second) / _first.Dot(_first));
            if (turns == 0)
            {
                break;
            }

            _second += -turns * _first;
            (a, b) = (a + (turns * c), b + (turns * d));
        }

        if (_first.Dot(_second) < 0)
        {
            _second = -1 * _second;
            (c, d) = (-c, -d);
        }

        var farthest = 0;
        (_sum, _evenFirst, _evenSecond, _evenBoth) = (0, 0, 0, 0);
        for (var i = 0; i < _count; i++)
        {
            var (first, second) = _points[i];
            (first, second) = ((a * first) + (b * second), (c * first) + (d * second));
            _points[i] = (first, second);
            farthest = Math.Max(farthest, Math.Max(Math.Abs(first), Math.Abs(second)));
            AddTerm(first, second, _terms[i]);
        }

        MarkKnown(farthest);
        FindAllNeighbors();
    }

    private void FindAllNeighbors()
    {
        for (var i = 0; i < _added && _phase == Phase.Lattice; i++)
        {
            if (_terms[i] > _limit)
            {
                FindNeighbors(_points[i].First, _points[i].Second);
            }
        }
    }

    private void FindNeighbors(int first, int second)
    {
        Find(first - 1, second);
        Find(first + 1, second);
        Find(first, second - 1);
        Find(first, second + 1);
        Find(first - 1, second + 1);
        Find(first + 1, second - 1);
    }

    // Puts a point in the list if it is not there yet.
    private void Find(int first, int second)
    {
        var farthest = Math.Max(Math.Abs(first), Math.Abs(second));
        if (farthest > _extent)
        {
            MarkKnown(farthest);
        }

        if (_phase == Phase.Failed)
        {
            return;
        }

        ref var known = ref _known[Index(first, second)];
        if (known)
        {
            return;
        }

        known = true;
        if (_count == _points.Length)
        {
            Array.Resize(ref _points, 2 * _count);
            Array.Resize(ref _terms, 2 * _count);
        }

        _points[_count++] = (first, second);
    }

    // Marks the points in the list, in a table that holds multiples of at least the given size.
    private void MarkKnown(int farthest)
    {
        if (farthest > MaximumExtent)
        {
            _phase = Phase.Failed;
            return;
        }

        while (_extent < farthest)
        {
            _extent *= 2;
        }

        var side = (2 * _extent) + 1;
        if (_known.Length < side * side)
        {
            _known = new bool[side * side];
        }
        else
        {
            _known.AsSpan(0, side * side).Clear();
        }

        for (var i = 0; i < _count; i++)
        {
            _known[Index(_points[i].First, _points[i].Second)] = true;
        }
    }

    private int Index(int first, int second) => ((first + _extent) * ((2 * _extent) + 1)) + second + _extent;

    // Boxes around the lattice, each twice as large as the one before, up to the reach of the prior. Lengths are in widths
    // of the peak, and Long and Short are half the sides of the present box.
    private struct Surroundings
    {
        internal double LongX;
        internal double LongY;
        internal double ShortX;
        internal double ShortY;
        internal double ReachLong;
        internal double ReachShort;
        internal double Long;
        internal double Short;

        // The next point on the box, and the area that the last one stands for.
        internal int Next;
        internal double Area;

        // The estimate of what lies outside the lattice so far, and the most it can be.
        internal double Sum;
        internal double Allowed;

        // The highest value on this box, and the limit below which no value in reach can matter.
        internal double Highest;
        internal double Limit;
    }
}

/// <summary>A point in the plane with two directions, each one standard deviation long.</summary>
/// <remarks>It describes a normal density. The covariance is the sum of the outer products of the two directions.</remarks>
internal readonly record struct PlaneFrame(double X, double Y, double FirstX, double FirstY, double SecondX, double SecondY)
{
    /// <summary>Describes a normal density by its means, standard deviations and correlation.</summary>
    /// <param name="x">The mean of the first variable.</param>
    /// <param name="y">The mean of the second variable.</param>
    /// <param name="widthX">The standard deviation of the first variable.</param>
    /// <param name="widthY">The standard deviation of the second variable.</param>
    /// <param name="correlation">Their correlation, between −1 and 1 but not equal to either.</param>
    internal static PlaneFrame Normal(double x, double y, double widthX, double widthY, double correlation) =>
        new(x, y, widthX, correlation * widthY, 0, Math.Sqrt((1 - correlation) * (1 + correlation)) * widthY);
}
