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
/// </remarks>
internal sealed class PlaneIntegral
{
    /// <summary>The largest difference between the logarithms of the sum and of a coarser one.</summary>
    internal const double Tolerance = 1e-6;

    /// <summary>The most points in the lattice of one function.</summary>
    internal const int MaximumPoints = 1 << 16;

    // The distance between neighbors, in standard deviations of a normal density with the same peak. For a normal density,
    // the coarser sums have a relative error of 2 exp(-2π² / (3 Spacing²)), or 7e-10. That leaves room for others: with
    // yes or no answers, a longer step needs fewer points at first, but then a refinement for most groups.
    private const double Spacing = 0.55;

    // A point is negligible below exp(-23), or 1e-10, of the peak. For a normal density that is also the share of the
    // integral beyond such points.
    private const double Negligible = 23;

    // The number of looks at the peak that ask for a close fit.
    private const int CloseLooks = 5;

    private const int MaximumLooks = 100;

    // The largest multiple of a step in the first lattice that needs no larger table of points, and the largest of all.
    private const int FirstExtent = 16;
    private const int MaximumExtent = 2048;

    // Move the reference before a value this far above it can make the sums overflow.
    private const double HighestValue = 300;

    // The points of one look, in the present directions and widths. The next point is the proposed center.
    private static readonly (int First, int Second)[] s_look = [(-1, 0), (1, 0), (0, -1), (0, 1), (1, 1)];

    private readonly double[] _look = new double[s_look.Length];
    private Phase _phase = Phase.Settled;
    private int _looks;
    private int _looked;

    // The center and the two steps from it. While searching, a step is one width long.
    private double _centerX;
    private double _centerY;
    private Step _first;
    private Step _second;
    private double _peak;

    // The proposal of the last look: the move in units of the old steps, the new steps, and how far the widths changed.
    private double _moveFirst;
    private double _moveSecond;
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

    // Whether each point within the extent is in the list.
    private bool[] _known = [];
    private int _extent;

    // The sum of all terms, and the sums over the points where the first multiple, the second one or their sum is even.
    private double _sum;
    private double _evenFirst;
    private double _evenSecond;
    private double _evenBoth;

    private enum Phase { Center, Look, Proposal, Lattice, Settled, Failed }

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
    internal bool IsActive => _phase < Phase.Settled;

    /// <summary>Gets whether the sum settled. If it did not, there is no accurate value.</summary>
    internal bool IsSettled => _phase == Phase.Settled;

    /// <summary>Gets the first coordinate of the next point.</summary>
    internal double X { get; private set; }

    /// <summary>Gets the second coordinate of the next point.</summary>
    internal double Y { get; private set; }

    /// <summary>Gets the logarithm of the integral.</summary>
    internal double Value { get; private set; } = double.NaN;

    /// <summary>Gets the number of points since the start, including those of the search.</summary>
    internal int Evaluations { get; private set; }

    /// <summary>Starts another integral.</summary>
    /// <param name="x">The first coordinate of a point where the function is not zero.</param>
    /// <param name="y">The second coordinate of that point.</param>
    /// <param name="widthX">A guess of the standard deviation of the first variable.</param>
    /// <param name="widthY">A guess of the standard deviation of the second variable.</param>
    /// <param name="correlation">A guess of their correlation, between −1 and 1 but not equal to either.</param>
    internal void Start(double x, double y, double widthX, double widthY, double correlation)
    {
        (_centerX, _centerY) = (x, y);
        _first = new Step(widthX, correlation * widthY, 1, 0);
        _second = new Step(0, Math.Sqrt((1 - correlation) * (1 + correlation)) * widthY, 0, 1);
        (_looks, _looked, Evaluations) = (0, 0, 0);
        _phase = Phase.Center;
        (X, Y) = (x, y);
        Value = double.NaN;
    }

    /// <summary>Takes the logarithm of the function at the next point, and chooses the one after it.</summary>
    internal void Add(double value)
    {
        Evaluations++;
        switch (_phase)
        {
            case Phase.Center:
                _peak = value;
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
            default:
                throw new InvalidOperationException("The integral needs no other point.");
        }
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
        }

        _phase = Phase.Proposal;
        MoveTo(_moveFirst, _moveSecond);
    }

    // Returns the top and the width of a parabola with this curvature and slope at the center, in units of the old width.
    // The change is infinite if there is no top.
    private (double Move, double Width, double Change) Fit(double curvature, double slope)
    {
        if (!(curvature > 0))
        {
            // The function bends upward here, or is flat. Climb with longer steps.
            return (Math.Sign(slope), 2, double.PositiveInfinity);
        }

        var width = Math.Min(1 / Math.Sqrt(curvature), 8);
        var change = Math.Max(width, 1 / width);
        // Where the function has nearly a corner, its curvature between three points depends on their distance. Full
        // changes can then go back and forth between a small and a large width, so make smaller ones.
        return (Math.Clamp(slope / curvature, -4, 4), _looks < CloseLooks ? width : Math.Sqrt(width), change);
    }

    // Moves to the proposed center unless another point is higher. So every move climbs, and the search cannot go back and
    // forth where the function is far from a quadratic one.
    private void Accept(double value)
    {
        var (first, second) = (0.0, 0.0);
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
        if (_change <= ratio && (first * first) + (second * second) <= distance * distance)
        {
            StartLattice();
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

    private void StartLattice()
    {
        if (!double.IsFinite(_peak))
        {
            _phase = Phase.Failed;
            return;
        }

        // Two steps of equal length with an angle of 60 degrees between them.
        var (across, along) = (_first with { Across = 1, Along = 0 }, _second with { Across = 0, Along = 1 });
        _first = Spacing * across;
        _second = Spacing * ((0.5 * across) + (Math.Sqrt(0.75) * along));
        (_reference, _limit) = (_peak, Math.Exp(-Negligible));
        (_count, _added, _extent) = (0, 0, FirstExtent);
        MarkKnown(0);
        Find(0, 0);
        (_terms[_added++], _sum, _evenFirst, _evenSecond, _evenBoth) = (1, 1, 1, 1, 1);
        FindNeighbors(0, 0);
        _phase = Phase.Lattice;
        MoveTo(_points[_added].First, _points[_added].Second);
    }

    private void AddPoint(double value)
    {
        // This also refuses NaN.
        if (!(value < double.PositiveInfinity))
        {
            _phase = Phase.Failed;
            return;
        }

        if (value > _peak)
        {
            _peak = value;
            if (value > _reference + HighestValue)
            {
                ChangeReference(value);
            }

            _limit = Math.Exp(_peak - _reference - Negligible);
        }

        var term = Math.Exp(value - _reference);
        var (first, second) = _points[_added];
        _terms[_added++] = term;
        Count(first, second, term);
        if (term > _limit)
        {
            FindNeighbors(first, second);
        }

        while (_added == _count && _phase == Phase.Lattice)
        {
            // Each point of a coarser lattice stands for twice the area.
            var (first2, second2, both2) = (Difference(_evenFirst), Difference(_evenSecond), Difference(_evenBoth));
            if (Math.Max(first2, Math.Max(second2, both2)) <= Tolerance)
            {
                Value = _reference + Math.Log(_sum) + Math.Log(Math.Abs((_first.X * _second.Y) - (_first.Y * _second.X)));
                _phase = double.IsFinite(Value) ? Phase.Settled : Phase.Failed;
                return;
            }

            Refine(first2, second2, both2);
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

    private double Difference(double even) => Math.Abs(Math.Log(_sum) - Math.Log(2 * even));

    private void Count(int first, int second, double term)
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
            Count(first, second, _terms[i]);
        }

        MarkKnown(farthest);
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
}
