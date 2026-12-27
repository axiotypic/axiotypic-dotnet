// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Rows with yes-or-no labels, ranked by score from the highest to the lowest.</summary>
/// <remarks>
/// <para>Make one with <c>Metrics.Rank</c>. It keeps what it needs, so later changes to the labels or scores do
/// not affect it. It does not change, so several threads can use it at once.</para>
/// <para>Rows with equal scores share one threshold, so their order in the input changes nothing. If a cut such as the
/// first 100 rows falls among equal scores, each place that they fill counts as the positive share of those rows. This
/// is the average over every order of those rows.</para>
/// <para>In a ranking with weights, a row with weight 3 has the same effect as three copies of that row. The rates, areas
/// and shares then divide one weight by another, and a cut can take a part of one row. Only <see cref="Top"/> selects a
/// number of rows, whatever their weights. The ranking leaves out the rows with weight 0.</para>
/// </remarks>
public sealed class ScoreRanking
{
    // One for each different score, from the highest. The counts include every row with this score or a higher one.
    private readonly Threshold[] _thresholds;

    // Explicit unit weights use the counts in the thresholds but still allow fractional shares.
    private readonly bool _hasWeights;

    // The weights at each threshold, times 2^-_exponent so that no sum of them can overflow. Null for unit weights.
    private readonly Load[]? _loads;
    private readonly int _exponent;
    private readonly double _total;
    private readonly double _positiveTotal;

    internal ScoreRanking(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores, bool hasWeights)
    {
        _hasWeights = hasWeights;

        // Sort the positive and the negative scores apart. That needs no labels while it sorts.
        var sorted = new double[scores.Length];
        var (positiveCount, negativeStart) = (0, sorted.Length);
        for (var i = 0; i < scores.Length; i++)
        {
            sorted[labels[i] == 1 ? positiveCount++ : --negativeStart] = scores[i];
        }

        PositiveCount = positiveCount;
        var positives = sorted.AsSpan(0, positiveCount);
        var negatives = sorted.AsSpan(positiveCount);
        positives.Sort();
        negatives.Sort();

        _thresholds = new Threshold[Merge(positives, negatives, [])];
        Merge(positives, negatives, _thresholds);
        (_total, _positiveTotal) = (scores.Length, positiveCount);
        (AreaUnderRocCurve, AveragePrecision) = Areas();
    }

    // Every weight is above 0.
    internal ScoreRanking(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores, ReadOnlySpan<double> weights)
    {
        _hasWeights = true;
        var sorted = new double[scores.Length];
        var ordered = new double[scores.Length];
        var scaled = RowWeights.Scale(weights, out _exponent);
        var (positiveCount, negativeStart) = (0, sorted.Length);
        for (var i = 0; i < scores.Length; i++)
        {
            var place = labels[i] == 1 ? positiveCount++ : --negativeStart;
            (sorted[place], ordered[place]) = (scores[i], scaled[i]);
        }

        PositiveCount = positiveCount;
        var positives = sorted.AsSpan(0, positiveCount);
        var negatives = sorted.AsSpan(positiveCount);
        positives.Sort(ordered.AsSpan(0, positiveCount));
        negatives.Sort(ordered.AsSpan(positiveCount));
        _thresholds = new Threshold[Merge(positives, negatives, [])];
        Merge(positives, negatives, _thresholds);

        _loads = new Load[_thresholds.Length];
        var total = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var positiveTotal = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var previous = default(Threshold);
        for (var i = 0; i < _thresholds.Length; i++)
        {
            // The scores are in ascending order, so the first threshold is at the end.
            var current = _thresholds[i];
            var positiveRows = current.Positives - previous.Positives;
            var negativeRows = current.Rows - previous.Rows - positiveRows;
            var positive = Sum(ordered.AsSpan(positiveCount - current.Positives, positiveRows));
            var negative = Sum(ordered.AsSpan(ordered.Length - (current.Rows - current.Positives), negativeRows));
            _loads[i] = new(total.GetSum(), positive, negative);
            total.Add(positive);
            total.Add(negative);
            positiveTotal.Add(positive);
            previous = current;
        }

        (_total, _positiveTotal) = (total.GetSum(), positiveTotal.GetSum());
        (AreaUnderRocCurve, AveragePrecision) = WeightedAreas(_loads);

        static double Sum(Span<double> values)
        {
            // Equal scores can be in any order. Sort their weights, so that the order of the rows cannot change the sum.
            values.Sort();
            var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            foreach (var value in values)
            {
                sum.Add(value);
            }

            return sum.GetSum();
        }
    }

    /// <summary>Gets the number of rows, without any that have weight 0.</summary>
    public int RowCount => _thresholds[^1].Rows;

    /// <summary>Gets the number of positive rows, without any that have weight 0.</summary>
    public int PositiveCount { get; }

    /// <summary>Gets the sum of the weights. Without weights, this is <see cref="RowCount"/>.</summary>
    public double TotalWeight => Math.ScaleB(_total, _exponent);

    /// <summary>Gets the sum of the weights of the positive rows. Without weights, this is
    /// <see cref="PositiveCount"/>.</summary>
    public double PositiveWeight => Math.ScaleB(_positiveTotal, _exponent);

    /// <summary>Gets the area under the ROC curve, or NaN if all the labels are the same.</summary>
    public double AreaUnderRocCurve { get; }

    /// <summary>Gets the average precision, or NaN if no row is positive.</summary>
    public double AveragePrecision { get; }

    /// <summary>Returns the false and true positive rates at every threshold, from the highest.</summary>
    /// <remarks>
    /// The first point has the threshold +∞, which selects no rows, so both rates are 0. After it comes one point for
    /// each different score. Straight lines between the points enclose <see cref="AreaUnderRocCurve"/>. If all the
    /// labels are the same, the rate of the class with no rows is NaN.
    /// </remarks>
    public RocPoint[] GetRocCurve()
    {
        var (positives, negatives) = Accumulate();
        var points = new RocPoint[_thresholds.Length + 1];
        points[0] = new(double.PositiveInfinity, 0 / negatives[^1], 0 / positives[^1]);
        for (var i = 0; i < _thresholds.Length; i++)
        {
            points[i + 1] = new(_thresholds[i].Score, negatives[i] / negatives[^1], positives[i] / positives[^1]);
        }

        return points;
    }

    /// <summary>Returns the precision and recall at every threshold, from the highest.</summary>
    /// <remarks>
    /// There is one point for each different score. The curve has no point for a threshold that selects no rows,
    /// because their precision is undefined. If no row is positive, every recall is NaN.
    /// </remarks>
    public PrecisionRecallPoint[] GetPrecisionRecallCurve()
    {
        var (positives, negatives) = Accumulate();
        var points = new PrecisionRecallPoint[_thresholds.Length];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(_thresholds[i].Score, positives[i] / (positives[i] + negatives[i]), positives[i] / positives[^1]);
        }

        return points;
    }

    /// <summary>Describes the rows with the highest scores, such as the first 100 that a person would review.</summary>
    /// <remarks>This always counts rows. With weights, the rates still use the weights of the selected rows. If the last
    /// place falls among equal scores, the selected weight and its positive part are averages over every order of those
    /// rows, and the precision divides one by the other. To select a total weight, use <see cref="TopWeight"/>.</remarks>
    /// <param name="count">The number of rows, from 1 to <see cref="RowCount"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The count is out of range.</exception>
    public RankedRows Top(int count)
    {
        if (count < 1 || count > RowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count,
                $"The number must be between 1 and the number of rows, {RowCount}.");
        }

        if (_loads is null)
        {
            return Describe(0, count, byWeight: false);
        }

        // Select by the counts and not by a weight, because light rows beside heavy ones can round away in a sum.
        var last = Array.FindIndex(_thresholds, threshold => threshold.Rows >= count);
        var rows = RowsAt(last);
        var places = count - (_thresholds[last].Rows - rows);
        double? part = places == rows ? null : (_loads[last].Positives + _loads[last].Negatives) * places / rows;
        return Describe(0, last, null, part, count);
    }

    /// <summary>Describes the rows with the highest scores that together have a given weight.</summary>
    /// <remarks>The cut can take only a part of the last row. Without weights, every row has weight 1.</remarks>
    /// <param name="weight">The total weight of the rows, above 0 and at most <see cref="TotalWeight"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The weight is out of range.</exception>
    public RankedRows TopWeight(double weight)
    {
        // The comparison is false for NaN. Snap accepts a total that the caller added up with some rounding.
        var end = weight > 0 ? Snap(Math.ScaleB(weight, -_exponent)) : double.NaN;
        return end <= _total ? Describe(0, end, _hasWeights) : throw new ArgumentOutOfRangeException(nameof(weight), weight,
            $"The weight must be above 0 and at most the total weight, {TotalWeight}.");
    }

    /// <summary>Describes a share of the rows, those with the highest scores.</summary>
    /// <param name="share">The share of the rows, above 0 and at most 1. The number of rows is rounded to the nearest
    /// one, and is at least 1. With weights, even if all are 1, this is a share of <see cref="TotalWeight"/> and
    /// is not rounded.</param>
    /// <exception cref="ArgumentOutOfRangeException">The share is out of range.</exception>
    public RankedRows TopShare(double share)
    {
        // The comparison is false for NaN.
        if (!(share is > 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(share), share, "The share must be above 0 and at most 1.");
        }

        var end = _hasWeights ? Snap(share * _total) : Math.Max(1, FoldAssignment.RoundShare(share, RowCount));
        return Describe(0, end, _hasWeights);
    }

    /// <summary>Divides the ranked rows into groups of equal size, from the highest scores to the lowest.</summary>
    /// <remarks>
    /// This gives a calibration table if the scores are probabilities. In each group, compare the predicted rate,
    /// <see cref="RankedRows.MeanScore"/>, with the observed rate, <see cref="RankedRows.Precision"/>. If the rows do
    /// not divide evenly, the first groups have one row more. With weights, even if all are 1, every group has the
    /// same weight, and a row can be divided between two groups or more.
    /// </remarks>
    /// <param name="groups">The number of groups, from 1 to <see cref="RowCount"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number of groups is out of range.</exception>
    public RankedRows[] Divide(int groups)
    {
        if (groups < 1 || groups > RowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(groups), groups,
                $"The number must be between 1 and the number of rows, {RowCount}.");
        }

        var (size, larger) = Math.DivRem(RowCount, groups);
        var result = new RankedRows[groups];
        var start = 0.0;
        for (var i = 0; i < groups; i++)
        {
            var end = _hasWeights ? Snap(_total * (i + 1) / groups) : start + size + (i < larger ? 1 : 0);
            result[i] = Describe(start, end, _hasWeights);
            start = end;
        }

        return result;
    }

    // Writes one threshold for each different score unless the destination is empty, and returns their number.
    private static int Merge(ReadOnlySpan<double> positives, ReadOnlySpan<double> negatives, Span<Threshold> destination)
    {
        var count = 0;
        var (positive, negative) = (positives.Length - 1, negatives.Length - 1);
        while (positive >= 0 || negative >= 0)
        {
            var score = positive < 0 ? negatives[negative]
                : negative < 0 ? positives[positive]
                : Math.Max(positives[positive], negatives[negative]);
            while (positive >= 0 && positives[positive] == score)
            {
                positive--;
            }

            while (negative >= 0 && negatives[negative] == score)
            {
                negative--;
            }

            if (!destination.IsEmpty)
            {
                var selected = positives.Length - 1 - positive;
                // −0 and 0 are equal, and which comes first depends on the order of the rows. Adding 0 turns −0 into 0.
                destination[count] = new(score + 0.0, selected + negatives.Length - 1 - negative, selected);
            }

            count++;
        }

        return count;
    }

    private (double Roc, double Precision) Areas()
    {
        // Twice the number of pairs in which the positive row is higher. Equal scores count once, so this stays an
        // integer. It is at most 2 × 2³⁰ × 2³⁰.
        var doubledPairs = 0L;
        var precisions = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var previous = default(Threshold);
        foreach (var threshold in _thresholds)
        {
            var positives = threshold.Positives - previous.Positives;
            var negatives = threshold.Rows - previous.Rows - positives;
            doubledPairs += negatives * (2L * previous.Positives + positives);
            precisions.Add(positives * (threshold.Positives / (double)threshold.Rows));
            previous = threshold;
        }

        // With no pairs or no positive row, these divide 0 by 0.
        var pairs = (long)PositiveCount * (RowCount - PositiveCount);
        return (doubledPairs / (2.0 * pairs), precisions.GetSum() / PositiveCount);
    }

    private (double Roc, double Precision) WeightedAreas(Load[] loads)
    {
        var doubledPairs = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var precisions = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var (positives, negatives) = Accumulate();
        for (var i = 0; i < loads.Length; i++)
        {
            var above = i == 0 ? 0 : positives[i - 1];
            doubledPairs.Add(loads[i].Negatives * (2 * above + loads[i].Positives));
            precisions.Add(loads[i].Positives * (positives[i] / (positives[i] + negatives[i])));
        }

        // Rounding can move a perfect score just above 1.
        return (Math.Min(1, doubledPairs.GetSum() / (2 * positives[^1] * negatives[^1])),
            Math.Min(1, precisions.GetSum() / positives[^1]));
    }

    // Returns the weight of the positive and of the negative rows with each score or a higher one.
    private (double[] Positives, double[] Negatives) Accumulate()
    {
        var (positives, negatives) = (new double[_thresholds.Length], new double[_thresholds.Length]);
        if (_loads is null)
        {
            for (var i = 0; i < _thresholds.Length; i++)
            {
                positives[i] = _thresholds[i].Positives;
                negatives[i] = _thresholds[i].Rows - _thresholds[i].Positives;
            }
        }
        else
        {
            var positive = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            var negative = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            for (var i = 0; i < _loads.Length; i++)
            {
                positive.Add(_loads[i].Positives);
                negative.Add(_loads[i].Negatives);
                (positives[i], negatives[i]) = (positive.GetSum(), negative.GetSum());
            }
        }

        return (positives, negatives);
    }

    private Load LoadAt(int index)
    {
        if (_loads is not null)
        {
            return _loads[index];
        }

        var before = index == 0 ? default : _thresholds[index - 1];
        var positives = _thresholds[index].Positives - before.Positives;
        return new(before.Rows, positives, _thresholds[index].Rows - before.Rows - positives);
    }

    // The weight of the rows with the score at a threshold or a higher one.
    private double EndOf(int index) => index == _thresholds.Length - 1 ? _total : LoadAt(index + 1).Start;

    // Rounding can put a place just before or after the edge between two scores. Move it to the edge, so that a cut does
    // not take a tiny part of a row.
    private double Snap(double place)
    {
        // A tiny share or weight can round to 0, but a run needs some weight. The total is at least 1/2, so this is far too
        // small to matter, and it still leaves room to multiply by a rate.
        place = Math.Max(place, Math.ScaleB(1, -900));
        var tolerance = Math.ScaleB(_total, -40);
        var edge = EndOf(FindIndex(place - tolerance));
        return Math.Abs(edge - place) <= tolerance ? edge : place;
    }

    // Describes the rows from one place in the ranking up to another. A place is the weight of the rows above it.
    private RankedRows Describe(double start, double end, bool byWeight)
    {
        var first = FindIndex(start);
        var last = FindIndex(end);
        if (EndOf(last) > end && LoadAt(last).Start >= end)
        {
            // The run ends just before this threshold.
            last--;
        }

        // A weighted cut counts every row that contributes, including every row in a split tie.
        var count = byWeight ? _thresholds[last].Rows - _thresholds[first].Rows + RowsAt(first)
            : (int)Math.Ceiling(end - start);
        return Describe(first, last, Part(first), Part(last), count);

        double? Part(int index)
        {
            var (from, to) = (LoadAt(index).Start, EndOf(index));
            return start <= from && to <= end ? null : Math.Min(end, to) - Math.Max(start, from);
        }
    }

    // Describes the rows from one threshold to another. A cut can take only a part of the weight at the first or the last.
    private RankedRows Describe(int first, int last, double? firstPart, double? lastPart, int count)
    {
        var (highest, lowest) = (_thresholds[first].Score, _thresholds[last].Score);

        // Scale the scores down if their sum could overflow. There are fewer than 2³¹ rows.
        var largest = Math.Max(Math.Abs(highest), Math.Abs(lowest));
        var scale = largest > Math.ScaleB(double.MaxValue, -32) ? Math.ScaleB(1, -32) : 1;
        var scores = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var weights = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var positives = 0.0;
        var tied = 0;
        for (var i = first; i <= last; i++)
        {
            var load = LoadAt(i);
            var weight = load.Positives + load.Negatives;
            if ((i == last ? lastPart : i == first ? firstPart : null) is { } part)
            {
                positives += part * load.Positives / weight;
                weight = part;
                tied += RowsAt(i);
            }
            else
            {
                positives += load.Positives;
            }

            weights.Add(weight);
            scores.Add(weight * (_thresholds[i].Score * scale));
        }

        // Rounding can move the mean of nearly equal scores just outside their range, and a share just above 1.
        var total = weights.GetSum();
        var mean = Math.Clamp(scores.GetSum() / total / scale, lowest, highest);
        return new(count, highest, lowest, mean, Math.ScaleB(positives, _exponent), Math.Min(1, positives / total),
            Math.Min(1, positives / _positiveTotal), tied)
        {
            Weight = Math.ScaleB(total, _exponent),
        };
    }

    private int RowsAt(int index) => _thresholds[index].Rows - (index == 0 ? 0 : _thresholds[index - 1].Rows);

    // Finds the first threshold that ends after a place in the ranking, or the last one.
    private int FindIndex(double place)
    {
        var (low, high) = (0, _thresholds.Length - 1);
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (EndOf(middle) > place)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    private readonly record struct Threshold(double Score, int Rows, int Positives);

    // The weight of the rows with a higher score, and of the positive and negative rows with this one.
    private readonly record struct Load(double Start, double Positives, double Negatives);
}

/// <summary>One point of a ROC curve.</summary>
/// <param name="Threshold">The point selects the rows with this score or a higher one.</param>
/// <param name="FalsePositiveRate">The share of all negative rows that the point selects.</param>
/// <param name="TruePositiveRate">The share of all positive rows that the point selects. This is also called
/// recall.</param>
public readonly record struct RocPoint(double Threshold, double FalsePositiveRate, double TruePositiveRate);

/// <summary>One point of a precision-recall curve.</summary>
/// <param name="Threshold">The point selects the rows with this score or a higher one.</param>
/// <param name="Precision">The share of the selected rows that are positive.</param>
/// <param name="Recall">The share of all positive rows that the point selects.</param>
public readonly record struct PrecisionRecallPoint(double Threshold, double Precision, double Recall);

/// <summary>A run of neighboring rows in a ranking, such as the first 100.</summary>
/// <param name="Count">The number of rows. If the run has a given weight or share, this includes every row that a cut
/// divides.</param>
/// <param name="HighestScore">The highest score among the rows.</param>
/// <param name="LowestScore">The lowest score among the rows.</param>
/// <param name="MeanScore">The mean score of the rows. This is the predicted rate if the scores are
/// probabilities.</param>
/// <param name="Positives">The number of positive rows. It is an average, and can be a fraction, if
/// <paramref name="TiedRows"/> is not 0. In a ranking with weights, this is the weight of the positive rows.</param>
/// <param name="Precision">The share of these rows that are positive, which is also the observed rate.</param>
/// <param name="Recall">The share of all positive rows that are among these rows, or NaN if no row is positive.</param>
/// <param name="TiedRows">The number of rows, inside and outside this run, whose equal scores the start or end of the
/// run divides. It is 0 if neither falls among equal scores. A cut at a given weight or share can also divide one row,
/// and then this is 1.</param>
public readonly record struct RankedRows(int Count, double HighestScore, double LowestScore, double MeanScore,
    double Positives, double Precision, double Recall, int TiedRows)
{
    /// <summary>Gets the total weight of the rows. Without weights, this is <see cref="Count"/>, unless
    /// <see cref="ScoreRanking.TopWeight"/> took only a part of a row.</summary>
    public double Weight { get; init; } = Count;
}
