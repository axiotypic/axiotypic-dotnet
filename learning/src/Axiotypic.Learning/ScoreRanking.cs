// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Rows with yes-or-no labels, ranked by score from the highest to the lowest.</summary>
/// <remarks>
/// <para>Make one with <see cref="Metrics.Rank"/>. It keeps what it needs, so later changes to the labels or scores do
/// not affect it. It does not change, so several threads can use it at once.</para>
/// <para>Rows with equal scores share one threshold, so their order in the input changes nothing. If a cut such as the
/// first 100 rows falls among equal scores, each place that they fill counts as the positive share of those rows. This
/// is the average over every order of those rows.</para>
/// </remarks>
public sealed class ScoreRanking
{
    // One for each different score, from the highest. The counts include every row with this score or a higher one.
    private readonly Threshold[] _thresholds;

    internal ScoreRanking(ReadOnlySpan<double> labels, ReadOnlySpan<double> scores)
    {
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
        (AreaUnderRocCurve, AveragePrecision) = Areas();
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _thresholds[^1].Rows;

    /// <summary>Gets the number of positive rows.</summary>
    public int PositiveCount { get; }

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
        double negativeCount = RowCount - PositiveCount;
        var points = new RocPoint[_thresholds.Length + 1];
        points[0] = Point(new Threshold(double.PositiveInfinity, 0, 0));
        for (var i = 0; i < _thresholds.Length; i++)
        {
            points[i + 1] = Point(_thresholds[i]);
        }

        return points;

        RocPoint Point(Threshold threshold) => new(threshold.Score,
            (threshold.Rows - threshold.Positives) / negativeCount, threshold.Positives / (double)PositiveCount);
    }

    /// <summary>Returns the precision and recall at every threshold, from the highest.</summary>
    /// <remarks>
    /// There is one point for each different score. The curve has no point for a threshold that selects no rows,
    /// because their precision is undefined. If no row is positive, every recall is NaN.
    /// </remarks>
    public PrecisionRecallPoint[] GetPrecisionRecallCurve() => Array.ConvertAll(_thresholds, threshold =>
        new PrecisionRecallPoint(threshold.Score, threshold.Positives / (double)threshold.Rows,
            threshold.Positives / (double)PositiveCount));

    /// <summary>Describes the rows with the highest scores, such as the first 100 that a person would review.</summary>
    /// <param name="count">The number of rows, from 1 to <see cref="RowCount"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The count is out of range.</exception>
    public RankedRows Top(int count)
    {
        CheckCount(count, nameof(count));
        return Describe(0, count);
    }

    /// <summary>Describes a share of the rows, those with the highest scores.</summary>
    /// <param name="share">The share of the rows, above 0 and at most 1. The number of rows is rounded to the nearest
    /// one, and is at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The share is out of range.</exception>
    public RankedRows TopShare(double share)
    {
        // The comparison is false for NaN.
        if (!(share is > 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(share), share, "The share must be above 0 and at most 1.");
        }

        return Describe(0, Math.Max(1, FoldAssignment.RoundShare(share, RowCount)));
    }

    /// <summary>Divides the ranked rows into groups of equal size, from the highest scores to the lowest.</summary>
    /// <remarks>
    /// This gives a calibration table if the scores are probabilities. In each group, compare the predicted rate,
    /// <see cref="RankedRows.MeanScore"/>, with the observed rate, <see cref="RankedRows.Precision"/>. If the rows do
    /// not divide evenly, the first groups have one row more.
    /// </remarks>
    /// <param name="groups">The number of groups, from 1 to <see cref="RowCount"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number of groups is out of range.</exception>
    public RankedRows[] Divide(int groups)
    {
        CheckCount(groups, nameof(groups));
        var (size, larger) = Math.DivRem(RowCount, groups);
        var result = new RankedRows[groups];
        var start = 0;
        for (var i = 0; i < groups; i++)
        {
            var end = start + size + (i < larger ? 1 : 0);
            result[i] = Describe(start, end);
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

    private void CheckCount(int count, string name)
    {
        if (count < 1 || count > RowCount)
        {
            throw new ArgumentOutOfRangeException(name, count,
                $"The number must be between 1 and the number of rows, {RowCount}.");
        }
    }

    // Describes the rows from one place in the ranking up to, but not including, another.
    private RankedRows Describe(int start, int end)
    {
        var first = IndexAt(start);
        var last = IndexAt(end - 1);
        var (highest, lowest) = (_thresholds[first].Score, _thresholds[last].Score);

        // Scale the scores down if their sum could overflow. There are fewer than 2³¹ rows.
        var largest = Math.Max(Math.Abs(highest), Math.Abs(lowest));
        var scale = largest > Math.ScaleB(double.MaxValue, -32) ? Math.ScaleB(1, -32) : 1;
        var scores = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var positives = 0.0;
        var tied = 0;
        for (var i = first; i <= last; i++)
        {
            var before = i == 0 ? default : _thresholds[i - 1];
            var rows = _thresholds[i].Rows - before.Rows;
            var positiveRows = _thresholds[i].Positives - before.Positives;
            var selected = Math.Min(end, _thresholds[i].Rows) - Math.Max(start, before.Rows);
            scores.Add(selected * (_thresholds[i].Score * scale));
            if (selected == rows)
            {
                positives += positiveRows;
            }
            else
            {
                positives += (double)selected * positiveRows / rows;
                tied += rows;
            }
        }

        // Rounding can move the mean of nearly equal scores just outside their range.
        var mean = Math.Clamp(scores.GetSum() / (end - start) / scale, lowest, highest);
        return new(end - start, highest, lowest, mean, positives, positives / (end - start), positives / PositiveCount,
            tied);
    }

    // Finds the threshold of the row at a place in the ranking.
    private int IndexAt(int place)
    {
        var (low, high) = (0, _thresholds.Length - 1);
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (_thresholds[middle].Rows > place)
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
/// <param name="Count">The number of rows.</param>
/// <param name="HighestScore">The highest score among the rows.</param>
/// <param name="LowestScore">The lowest score among the rows.</param>
/// <param name="MeanScore">The mean score of the rows. This is the predicted rate if the scores are
/// probabilities.</param>
/// <param name="Positives">The number of positive rows. It is an average, and can be a fraction, if
/// <paramref name="TiedRows"/> is not 0.</param>
/// <param name="Precision">The share of these rows that are positive, which is also the observed rate.</param>
/// <param name="Recall">The share of all positive rows that are among these rows, or NaN if no row is positive.</param>
/// <param name="TiedRows">The number of rows, inside and outside this run, whose equal scores the start or end of the
/// run divides. It is 0 if neither falls among equal scores.</param>
public readonly record struct RankedRows(int Count, double HighestScore, double LowestScore, double MeanScore,
    double Positives, double Precision, double Recall, int TiedRows);
