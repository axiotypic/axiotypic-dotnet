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
    /// </remarks>
    private sealed class MixtureParts
    {
        // The value of (h / s)² for points two standard deviations apart. One of them is then within one standard deviation
        // of the top, and halving the steps can show the rest.
        private const double Unseen = 4;

        private readonly double[] _workspace;
        private readonly (int Value, int Total, int Group)[] _parts;
        private readonly double[] _centers;
        private readonly double[] _previous;
        private readonly double[] _beforePrevious;
        private readonly double[] _highest;
        private readonly double[] _left;
        private readonly double[] _right;
        private readonly double[] _second;
        private readonly int[] _points;
        private readonly int[] _chosen;
        private readonly double[] _heights;
        private readonly double[] _roundings;

        private MixtureParts(double[] workspace, (int Value, int Total, int Group)[] parts, int groups)
        {
            _workspace = workspace;
            _parts = parts;
            _centers = new double[parts.Length];
            _previous = new double[parts.Length];
            _beforePrevious = new double[parts.Length];
            _highest = new double[parts.Length];
            _left = new double[parts.Length];
            _right = new double[parts.Length];
            _second = new double[parts.Length];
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
            foreach (var step in dependent.Where(step => IsLogSum(step.Node)))
            {
                AddParts(step, step.Node.Left!, step.Left);
                if (step.Node.Right is { } right)
                {
                    AddParts(step, right, step.Right);
                }
            }

            return parts.Count == 0 ? null : new(workspace, [.. parts], keys.Length);

            void AddParts(Step total, Expr terms, int start)
            {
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

        private static bool IsLogSum(Expr node) => node.Operation is Operation.LogAddExp or Operation.LogSumExp;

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
            _points.AsSpan().Clear();
        }

        /// <summary>Reads the values at the next point. Each side starts one step from the center.</summary>
        internal void Add(int point)
        {
            var (outer, inner) = point < 0 ? (_left, _right) : (_right, _left);
            if (Math.Abs(point) == 1)
            {
                _centers.CopyTo(_previous, 0);
                Array.Fill(_beforePrevious, double.NaN);
            }

            for (var p = 0; p < _parts.Length; p++)
            {
                var value = _workspace[_parts[p].Value];
                if (value > _highest[p])
                {
                    (_highest[p], _points[p]) = (value, point);
                    (_second[p], inner[p], outer[p]) = (_beforePrevious[p], _previous[p], double.NaN);
                }
                else if (_points[p] == point - Math.Sign(point))
                {
                    outer[p] = value;
                }

                (_beforePrevious[p], _previous[p]) = (_previous[p], value);
            }
        }

        /// <summary>Chooses the narrowest part of each group that the points could miss, and that was not chosen before.</summary>
        /// <returns>Whether any group has one.</returns>
        internal bool ChooseNarrowest()
        {
            Array.Fill(_chosen, -1);
            for (var p = 0; p < _parts.Length; p++)
            {
                var g = _parts[p].Group;
                var bend = Bend(Nearest(p));
                if (bend > Unseen && (_chosen[g] < 0 || bend > Bend(Nearest(_chosen[g]))))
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
                    // The top of a parabola through the three values. Where a part is impossible at one of them, look closer.
                    (Tops[g], Widths[g], _heights[g]) = double.IsFinite(bend)
                        ? (values.Point + (slope / bend), 1 / Math.Sqrt(bend), values.Middle + (slope * slope / (2 * bend)))
                        : (_points[p], 0.25, double.NaN);
                    _roundings[g] = 1e-9 * (1 + Math.Abs(values.Left) + Math.Abs(values.Right));
                    _highest[p] = double.NaN;
                    any = true;
                }
            }

            return any;

            static double Bend((int Point, double Left, double Middle, double Right) values) =>
                values.Middle - values.Left + (values.Middle - values.Right);
        }

        // Returns the highest value and its two neighbors. If it is at the last point, that is the last three values, and the
        // top can be beyond them.
        private (int Point, double Left, double Middle, double Right) Nearest(int p) =>
            double.IsNaN(_left[p]) ? (_points[p] + 1, _highest[p], _right[p], _second[p])
            : double.IsNaN(_right[p]) ? (_points[p] - 1, _second[p], _left[p], _highest[p])
            : (_points[p], _left[p], _highest[p], _right[p]);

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

        /// <summary>Gets the logarithm of the share that the chosen part of a group has of its sum.</summary>
        internal double LogShare(int group)
        {
            var part = _parts[_chosen[group]];
            return _workspace[part.Value] - _workspace[part.Total];
        }
    }
}
