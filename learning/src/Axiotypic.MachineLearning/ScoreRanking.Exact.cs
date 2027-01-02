// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

public sealed partial class ScoreRanking
{
    // Used when scaling can lose a class or a product, or a rounded cut can change a nearly canceled mean.
    // Every finite double is a whole number of units of double.Epsilon. Keep cumulative sums in
    // those units so a light row between two heavy ones still has its full weight.
    private sealed class ExactRanking
    {
        private readonly Threshold[] _thresholds;
        private readonly BigInteger[] _total;
        private readonly BigInteger[] _positive;

        internal ExactRanking(Threshold[] thresholds, ReadOnlySpan<double> ordered)
        {
            _thresholds = thresholds;
            _total = new BigInteger[thresholds.Length + 1];
            _positive = new BigInteger[thresholds.Length + 1];

            // Both classes are in ascending score order. Take each tie from the end of each class.
            var positives = thresholds[^1].Positives;
            var p = positives;
            var n = ordered.Length;
            for (var i = 0; i < thresholds.Length; i++)
            {
                var threshold = thresholds[i];
                var added = BigInteger.Zero;
                while (p > positives - threshold.Positives)
                {
                    added += ExactDouble.InSubnormalUnits(ordered[--p]);
                }

                _positive[i + 1] = _positive[i] + added;
                while (n > ordered.Length - (threshold.Rows - threshold.Positives))
                {
                    added += ExactDouble.InSubnormalUnits(ordered[--n]);
                }

                _total[i + 1] = _total[i] + added;
            }
        }

        internal double TotalWeight => ExactDouble.DivideInSubnormalUnits(_total[^1], 1);
        internal double PositiveWeight => ExactDouble.DivideInSubnormalUnits(_positive[^1], 1);

        private static double Ratio(BigInteger value, BigInteger total) => total.IsZero ? double.NaN
            : ExactProductSum.FromFixedPoint(value, 0).GetSum(ExactProductSum.FromFixedPoint(total, 0));

        internal (double Roc, double Precision) Areas()
        {
            if (_positive[^1].IsZero)
            {
                return (double.NaN, double.NaN);
            }

            var doubledPairs = BigInteger.Zero;
            var precisions = BigInteger.Zero;
            for (var i = 1; i < _total.Length; i++)
            {
                var positive = _positive[i] - _positive[i - 1];
                var negative = _total[i] - _total[i - 1] - positive;
                // A negative row pairs with every positive above it and half of those at its score.
                doubledPairs += negative * (_positive[i - 1] + _positive[i]);
                precisions += positive * ExactDouble.InSubnormalUnits(Ratio(_positive[i], _total[i]));
            }

            var pairs = _positive[^1] * (_total[^1] - _positive[^1]);
            return (Ratio(doubledPairs, 2 * pairs), ExactDouble.DivideInSubnormalUnits(precisions, _positive[^1]));
        }

        internal RocPoint[] GetRocCurve()
        {
            var points = new RocPoint[_total.Length];
            for (var i = 0; i < points.Length; i++)
            {
                var score = i == 0 ? double.PositiveInfinity : _thresholds[i - 1].Score;
                points[i] = new(score, Ratio(_total[i] - _positive[i], _total[^1] - _positive[^1]),
                    Ratio(_positive[i], _positive[^1]));
            }

            return points;
        }

        internal PrecisionRecallPoint[] GetPrecisionRecallCurve()
        {
            var points = new PrecisionRecallPoint[_thresholds.Length];
            for (var i = 1; i < _total.Length; i++)
            {
                points[i - 1] = new(_thresholds[i - 1].Score, Ratio(_positive[i], _total[i]),
                    Ratio(_positive[i], _positive[^1]));
            }

            return points;
        }

        internal RankedRows Top(int count)
        {
            var last = Array.FindIndex(_thresholds, threshold => threshold.Rows >= count);
            var above = last == 0 ? 0 : _thresholds[last - 1].Rows;
            var rows = _thresholds[last].Rows - above;
            var end = _total[last] * rows + (_total[last + 1] - _total[last]) * (count - above);
            return Describe(0, end, rows, count);
        }

        internal RankedRows TopWeight(double weight)
        {
            if (weight > 0 && double.IsFinite(weight))
            {
                // The total is rounded, but it still selects every row.
                var end = weight == TotalWeight ? _total[^1] : Snap(ExactDouble.InSubnormalUnits(weight), 1);
                if (end <= _total[^1])
                {
                    return Describe(0, end, 1);
                }
            }

            throw new ArgumentOutOfRangeException(nameof(weight), weight,
                $"The weight must be above 0 and at most the total weight, {TotalWeight}.");
        }

        internal RankedRows TopShare(double share)
        {
            var divisor = ExactDouble.InSubnormalUnits(1);
            return Describe(0, Snap(_total[^1] * ExactDouble.InSubnormalUnits(share), divisor), divisor);
        }

        internal RankedRows[] Divide(int groups)
        {
            var result = new RankedRows[groups];
            var start = BigInteger.Zero;
            for (var i = 0; i < groups; i++)
            {
                var end = Snap(_total[^1] * (i + 1), groups);
                result[i] = Describe(start, end, groups);
                start = end;
            }

            return result;
        }

        // Match the rounding allowance of ScoreRanking.Snap at a tie boundary. Use the requested
        // weight as the scale here so a large total cannot move a small positive cut to zero.
        private BigInteger Snap(BigInteger place, BigInteger divisor)
        {
            var i = Find(place / divisor);
            var edge = _total[i] * divisor;
            if (i + 1 < _total.Length && _total[i + 1] * divisor - place < place - edge)
            {
                edge = _total[i + 1] * divisor;
            }

            return (BigInteger.Abs(edge - place) << 40) <= place ? edge : place;
        }

        private int Find(BigInteger place)
        {
            var index = Array.BinarySearch(_total, place);
            return index >= 0 ? index : ~index - 1;
        }

        // The cut positions are start/divisor and end/divisor. Keep the fractions until the final
        // divisions, even when a share selects less weight than the smallest positive double.
        private RankedRows Describe(BigInteger start, BigInteger end, BigInteger divisor, int? count = null)
        {
            var first = Find(start / divisor);
            var last = Find((end - 1) / divisor);
            var scores = BigInteger.Zero;
            var positive = BigInteger.Zero;
            var denominator = BigInteger.One;
            var tied = 0;
            for (var i = first; i <= last; i++)
            {
                var from = _total[i] * divisor;
                var to = _total[i + 1] * divisor;
                var amount = BigInteger.Min(end, to) - BigInteger.Max(start, from);
                scores += amount * ExactDouble.InSubnormalUnits(_thresholds[i].Score);
                var added = _positive[i + 1] - _positive[i];
                if (amount == to - from)
                {
                    positive += added * divisor * denominator;
                }
                else
                {
                    // Only the first and last ties can contribute a fraction of their positives.
                    var weight = _total[i + 1] - _total[i];
                    positive = positive * weight + added * amount * denominator;
                    denominator *= weight;
                    tied += Rows(i, i);
                }
            }

            var total = end - start;
            return new(count ?? Rows(first, last), _thresholds[first].Score, _thresholds[last].Score,
                ExactDouble.DivideInSubnormalUnits(scores, total),
                ExactDouble.DivideInSubnormalUnits(positive, denominator * divisor),
                Ratio(positive, denominator * total), Ratio(positive, denominator * divisor * _positive[^1]), tied)
            {
                Weight = ExactDouble.DivideInSubnormalUnits(total, divisor),
            };

            int Rows(int low, int high) => _thresholds[high].Rows - (low == 0 ? 0 : _thresholds[low - 1].Rows);
        }
    }
}
