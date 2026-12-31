// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Watches the parts of a mixture during a sum, to find any with a peak that all the points could miss.</summary>
    /// <remarks>
    /// <para>
    /// A part is a term of <see cref="Functions.LogAddExp"/> or <see cref="Functions.LogSumExp"/> that depends on the
    /// effect. The total hides a part wherever another one is much larger, but the part has a value of its own at each
    /// point. If it has a single peak, that peak is next to the point where the part is highest, or beyond the last point.
    /// </para>
    /// <para>
    /// The logarithm of a normal curve with standard deviation s is a parabola. At points h apart, twice a value less its
    /// two neighbors is then (h / s)². So three values say where the peak is and how far apart the points are for this
    /// part, even if all of them are far from the peak.
    /// </para>
    /// <para>
    /// A part with long tails, such as a Student t distribution, bends upward away from its top. Points far from the top
    /// can then look like points on a wide part. But no curve bends upward right beside the top if the points fit it.
    /// </para>
    /// </remarks>
    private sealed class MixtureParts
    {
        // The value of (h / s)² for points two standard deviations apart. One of them is then within one standard deviation
        // of the top, and halving the steps can show the rest.
        private const double Unseen = 4;

        private readonly double[] _workspace;
        private readonly (int Value, int Total, int Group)[] _parts;
        // Where a sum is inside a term of another sum: the term and the total of the other sum.
        private readonly Dictionary<int, (int Term, int Total)> _outer;
        // The total of the outermost sum of each part.
        private readonly int[] _rows;
        private readonly bool[] _isMissed;
        private readonly Dictionary<int, double> _shares = [];
        private readonly double[] _centers;
        private readonly double[] _previous;
        private readonly double[] _beforePrevious;
        private readonly double[] _highest;
        private readonly double[] _left;
        private readonly double[] _right;
        // The values one point beyond the neighbors of the highest one.
        private readonly double[] _second;
        private readonly double[] _outerSecond;
        private readonly int[] _points;
        private readonly int[] _chosen;
        private readonly double[] _heights;
        private readonly double[] _roundings;

        private MixtureParts(double[] workspace, (int Value, int Total, int Group)[] parts,
            Dictionary<int, (int Term, int Total)> outer, int groups)
        {
            _workspace = workspace;
            _parts = parts;
            _outer = outer;
            _rows = Array.ConvertAll(parts, part =>
            {
                var total = part.Total;
                while (outer.TryGetValue(total, out var sum))
                {
                    total = sum.Total;
                }

                return total;
            });
            _isMissed = new bool[parts.Length];
            _centers = new double[parts.Length];
            _previous = new double[parts.Length];
            _beforePrevious = new double[parts.Length];
            _highest = new double[parts.Length];
            _left = new double[parts.Length];
            _right = new double[parts.Length];
            _second = new double[parts.Length];
            _outerSecond = new double[parts.Length];
            _points = new int[parts.Length];
            _chosen = new int[groups];
            _heights = new double[groups];
            _roundings = new double[groups];
            Tops = new double[groups];
            Widths = new double[groups];
        }

        /// <summary>Gets about where the chosen part of each group has its top, in steps from the center.</summary>
        internal double[] Tops { get; }

        /// <summary>Gets about how wide the chosen part of each group is at its top, in steps.</summary>
        internal double[] Widths { get; }

        /// <summary>Finds the parts in the steps that depend on the effect. Returns null if there are none.</summary>
        internal static MixtureParts? Find(Step[] plan, Step[] dependent, int offset, int[] keys, double[] workspace)
        {
            if (!dependent.Any(step => IsLogSum(step.Node)))
            {
                return null;
            }

            var sources = ElementDependencies.Sources([.. plan.Select(step => step.Node)], offset);
            var groups = keys.Select((key, g) => (key, g)).ToDictionary(pair => pair.key, pair => pair.g);
            var parts = new List<(int, int, int)>();
            var starts = dependent.ToDictionary<Step, Expr, int>(step => step.Node, step => step.Start, ReferenceEqualityComparer.Instance);
            var outer = new Dictionary<int, (int, int)>();
            // Every sum comes after the sums inside it, so the first one to use a sum is the nearest around it.
            foreach (var step in dependent.Where(step => IsLogSum(step.Node)))
            {
                AddParts(step, step.Node.Left!, step.Left);
                if (step.Node.Right is { } right)
                {
                    AddParts(step, right, step.Right);
                }
            }

            return parts.Count == 0 ? null : new(workspace, [.. parts], outer, keys.Length);

            // Records which term and total each element of a sum inside the terms belongs to.
            void AddInnerSums(Step total, Expr terms, int start)
            {
                var order = Order([terms]);
                if (!order.Exists(IsLogSum))
                {
                    return;
                }

                foreach (var (node, users) in ElementDependencies.Users(order, terms, [.. Enumerable.Range(0, terms.Length)]))
                {
                    if (!IsLogSum(node) || !starts.TryGetValue(node, out var inner))
                    {
                        continue;
                    }

                    for (var i = 0; i < users.Length; i++)
                    {
                        // An element that several terms use has no single share.
                        if (users[i] >= 0 && (total.Node.Length == 1 || terms.Length == total.Node.Length))
                        {
                            outer.TryAdd(inner + i, (start + users[i], total.Start + (total.Node.Length == 1 ? 0 : users[i])));
                        }
                    }
                }
            }

            void AddParts(Step total, Expr terms, int start)
            {
                AddInnerSums(total, terms, start);

                // The terms of a sum inside a sum are parts themselves.
                if (IsLogSum(terms) || !sources.TryGetValue(terms, out var elements))
                {
                    return;
                }

                // A single term can belong to every row. It then has a different share of each.
                for (var i = 0; i < Math.Max(terms.Length, total.Node.Length); i++)
                {
                    var term = terms.Length == 1 ? 0 : i;
                    if (groups.TryGetValue(elements[term], out var group))
                    {
                        parts.Add((start + term, total.Start + (total.Node.Length == 1 ? 0 : i), group));
                    }
                }
            }
        }

        private static bool IsLogSum(Expr node) => ElementDependencies.IsLogSum(node);

        /// <summary>Starts a new sum with the values at the center.</summary>
        internal void Start()
        {
            for (var p = 0; p < _parts.Length; p++)
            {
                _centers[p] = _highest[p] = _workspace[_parts[p].Value];
            }

            // NaN stands for a value that is not known yet.
            Array.Fill(_left, double.NaN);
            Array.Fill(_right, double.NaN);
            Array.Fill(_second, double.NaN);
            Array.Fill(_outerSecond, double.NaN);
            _points.AsSpan().Clear();
            _isMissed.AsSpan().Clear();
        }

        /// <summary>Reads the values at the next point. Each side starts one step from the center.</summary>
        internal void Add(int point)
        {
            var (outer, inner) = point < 0 ? (_left, _right) : (_right, _left);
            var direction = Math.Sign(point);
            if (Math.Abs(point) == 1)
            {
                _centers.CopyTo(_previous, 0);
                for (var p = 0; p < _parts.Length; p++)
                {
                    _beforePrevious[p] = point > 0 && _points[p] == 0 ? _left[p] : double.NaN;
                }
            }

            for (var p = 0; p < _parts.Length; p++)
            {
                var value = _workspace[_parts[p].Value];
                if (value > _highest[p])
                {
                    (_highest[p], _points[p]) = (value, point);
                    (_second[p], inner[p], outer[p], _outerSecond[p]) = (_beforePrevious[p], _previous[p], double.NaN, double.NaN);
                }
                else if (_points[p] == point - direction)
                {
                    outer[p] = value;
                }
                else if (_points[p] == point - (2 * direction))
                {
                    // The left side comes first. A highest value there has its inner side on the right. The center has none, so
                    // take the left.
                    (point is 1 or -2 ? _second : _outerSecond)[p] = value;
                }

                (_beforePrevious[p], _previous[p]) = (_previous[p], value);
            }
        }

        /// <summary>
        /// Chooses the narrowest part of each group that the points could miss, and that was not chosen before. A part whose
        /// width the points do not show comes after the others.
        /// </summary>
        /// <returns>Whether any group has one.</returns>
        internal bool ChooseNarrowest()
        {
            Array.Fill(_chosen, -1);
            for (var p = 0; p < _parts.Length; p++)
            {
                var g = _parts[p].Group;
                var bend = Bend(Nearest(p));
                if ((bend > Unseen || HasLongTails(p)) && (_chosen[g] < 0 || bend > Bend(Nearest(_chosen[g]))))
                {
                    _chosen[g] = p;
                }
            }

            var any = false;
            for (var g = 0; g < _chosen.Length; g++)
            {
                if (_chosen[g] is >= 0 and var p)
                {
                    var values = Nearest(p);
                    var (bend, slope) = (Bend(values), (values.Right - values.Left) / 2);
                    // The top of a parabola through the three values. Where a part is impossible at one of them or has long
                    // tails, look closer. If the top is beyond the last point, take longer steps.
                    (Tops[g], Widths[g], _heights[g]) = double.IsFinite(bend) && bend > Unseen
                        ? (values.Point + (slope / bend), 1 / Math.Sqrt(bend), values.Middle + (slope * slope / (2 * bend)))
                        : (_points[p], double.IsNaN(_left[p]) || double.IsNaN(_right[p]) ? 2 : 0.25, double.NaN);
                    _roundings[g] = 1e-9 * (1 + Math.Abs(values.Left) + Math.Abs(values.Right));
                    _highest[p] = double.NaN;
                    any = true;
                }
            }

            return any;

            // If the top is more than about 1e7 steps away, only rounding is left of the bend. The points of an earlier sum
            // were further apart and showed it.
            static double Bend((int Point, double Left, double Middle, double Right) values)
            {
                var bend = values.Middle - values.Left + (values.Middle - values.Right);
                var rounding = 1e-14 * (Math.Abs(values.Left) + Math.Abs(values.Right));
                return double.IsFinite(bend) && Math.Abs(bend) <= rounding ? 0 : bend;
            }
        }

        // Returns the highest value and its two neighbors. If it is at the last point, that is the last three values, and the
        // top can be beyond them.
        private (int Point, double Left, double Middle, double Right) Nearest(int p) =>
            double.IsNaN(_left[p]) ? (_points[p] + 1, _highest[p], _right[p], _second[p])
            : double.IsNaN(_right[p]) ? (_points[p] - 1, _second[p], _left[p], _highest[p])
            : (_points[p], _left[p], _highest[p], _right[p]);

        // Whether the part bends upward beside its highest value, on either side.
        private bool HasLongTails(int p)
        {
            var (point, top) = (_points[p], _highest[p]);
            var (inner, outer) = point < 0 ? (_right[p], _left[p]) : (_left[p], _right[p]);
            return BendsUpward(top, inner, _second[p]) || BendsUpward(top, outer, _outerSecond[p]);

            static bool BendsUpward(double top, double next, double last) =>
                next - top + (next - last) < -1e-9 * (1 + Math.Abs(top) + Math.Abs(last));
        }

        internal bool IsChosen(int group) => _chosen[group] >= 0;

        /// <summary>Returns whether the chosen part of a group is as high at its supposed top as a parabola would be.</summary>
        internal bool IsParabola(int group) =>
            Math.Abs(_workspace[_parts[_chosen[group]].Value] - _heights[group]) <= _roundings[group];

        /// <summary>Replaces the result of each group that has a chosen part with the value of the part.</summary>
        internal void ReadChosen(Span<double> result)
        {
            for (var g = 0; g < _chosen.Length; g++)
            {
                if (IsChosen(g))
                {
                    result[g] = _workspace[_parts[_chosen[g]].Value];
                }
            }
        }

        /// <summary>Gets the logarithm of the share that the chosen part of a group has of the likelihood of its row.</summary>
        internal double LogShare(int group) => PartLogShare(_chosen[group]);

        // A sum can be inside a term of another one, so multiply the shares along the way.
        private double PartLogShare(int p)
        {
            var (value, total, _) = _parts[p];
            if (double.IsNegativeInfinity(_workspace[value]))
            {
                return double.NegativeInfinity;
            }

            var share = _workspace[value] - _workspace[total];
            while (_outer.TryGetValue(total, out var sum))
            {
                share += _workspace[sum.Term] - _workspace[sum.Total];
                total = sum.Total;
            }

            return share;
        }

        /// <summary>Records that the points miss the chosen part of a group.</summary>
        internal void MarkMissed(int group) => _isMissed[_chosen[group]] = true;

        /// <summary>
        /// Gets the share of the likelihood of a group at the last point that comes from its missed parts, and the share that
        /// comes from the missed parts of two rows or more.
        /// </summary>
        /// <remarks>
        /// The likelihood is a product of rows, and each row is a sum of parts. The product is thus a sum too, with a term
        /// for every way to take one part from each row. The shares are those of the terms with a missed part.
        /// </remarks>
        internal (double Any, double Several) MissedShares(int group)
        {
            _shares.Clear();
            for (var p = 0; p < _parts.Length; p++)
            {
                if (_isMissed[p] && _parts[p].Group == group)
                {
                    var known = _shares.GetValueOrDefault(_rows[p]);
                    _shares[_rows[p]] = Math.Min(1, known + Math.Exp(PartLogShare(p)));
                }
            }

            // Add one row at a time to the shares of the terms with no missed part, with one, and with more.
            var (none, one, several) = (1.0, 0.0, 0.0);
            foreach (var share in _shares.Values)
            {
                (none, one, several) = (none * (1 - share), (one * (1 - share)) + (none * share), several + (one * share));
            }

            return (one + several, several);
        }
    }
}
