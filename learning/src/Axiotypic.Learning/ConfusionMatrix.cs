// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Counts of the four possible outcomes of a binary decision.</summary>
/// <remarks>
/// Counts include every row. Weights default to one per row. Rates and costs use the weights, so a row of
/// weight zero affects only the counts. A zero denominator gives NaN. A weight or cost too large for a double
/// gives positive infinity, but rates and mean costs use the unrounded sums. The table keeps no input arrays.
/// </remarks>
public sealed class ConfusionMatrix
{
    private readonly ExactProductSum _falsePositive;
    private readonly ExactProductSum _falseNegative;
    private readonly ExactProductSum _total;

    internal ConfusionMatrix(Cell truePositive, Cell falsePositive, Cell trueNegative, Cell falseNegative)
    {
        TruePositives = truePositive.Count;
        FalsePositives = falsePositive.Count;
        TrueNegatives = trueNegative.Count;
        FalseNegatives = falseNegative.Count;

        var hits = truePositive.Weight;
        var correctNegatives = trueNegative.Weight;
        _falsePositive = falsePositive.Weight;
        _falseNegative = falseNegative.Weight;
        TruePositiveWeight = hits.GetSum();
        TrueNegativeWeight = correctNegatives.GetSum();
        FalsePositiveWeight = _falsePositive.GetSum();
        FalseNegativeWeight = _falseNegative.GetSum();

        var correct = Add(hits, correctNegatives);
        var errors = Add(_falsePositive, _falseNegative);
        _total = Add(correct, errors);
        TotalWeight = _total.GetSum();
        Accuracy = correct.GetSum(_total);
        var positives = Add(hits, _falseNegative);
        var negatives = Add(correctNegatives, _falsePositive);
        Sensitivity = Ratio(hits, positives);
        Specificity = Ratio(correctNegatives, negatives);
        Precision = Ratio(hits, Add(hits, _falsePositive));
        var twiceHits = Add(hits, hits);
        F1 = Ratio(twiceHits, Add(twiceHits, errors));

        BalancedAccuracy = MeanRate(hits, positives, correctNegatives, negatives);
    }

    /// <summary>Gets the number of rows, including those with zero weight.</summary>
    public int RowCount => TruePositives + FalsePositives + TrueNegatives + FalseNegatives;

    /// <summary>Gets the number of events predicted as events.</summary>
    public int TruePositives { get; }

    /// <summary>Gets the number of false alarms.</summary>
    public int FalsePositives { get; }

    /// <summary>Gets the number of correct negative decisions.</summary>
    public int TrueNegatives { get; }

    /// <summary>Gets the number of missed events.</summary>
    public int FalseNegatives { get; }

    /// <summary>Gets the sum of the weights of all rows.</summary>
    public double TotalWeight { get; }

    /// <summary>Gets the sum of the weights of true positives.</summary>
    public double TruePositiveWeight { get; }

    /// <summary>Gets the sum of the weights of false positives.</summary>
    public double FalsePositiveWeight { get; }

    /// <summary>Gets the sum of the weights of true negatives.</summary>
    public double TrueNegativeWeight { get; }

    /// <summary>Gets the sum of the weights of false negatives.</summary>
    public double FalseNegativeWeight { get; }

    /// <summary>Gets the share of all decisions that were correct.</summary>
    public double Accuracy { get; }

    /// <summary>Gets the share of actual positives predicted positive, or NaN if there were none to detect.</summary>
    public double Sensitivity { get; }

    /// <summary>Gets <see cref="Sensitivity"/>, also called recall.</summary>
    public double Recall => Sensitivity;

    /// <summary>Gets the share of actual negatives predicted negative, or NaN if there were no actual negatives.</summary>
    public double Specificity { get; }

    /// <summary>Gets the share of predicted positives that were positive, or NaN if none were predicted.</summary>
    public double Precision { get; }

    /// <summary>Gets the mean of the unrounded sensitivity and specificity, or NaN if either is undefined.</summary>
    public double BalancedAccuracy { get; }

    /// <summary>Gets twice the true positives divided by twice the true positives plus both kinds of error.</summary>
    /// <remarks>Returns NaN only when there are no actual or predicted positives of positive weight.</remarks>
    public double F1 { get; }

    /// <summary>Charges each false alarm and each miss its cost times its weight. Correct decisions cost zero.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A cost is negative or not finite.</exception>
    public double TotalCost(double falsePositiveCost, double falseNegativeCost) =>
        Cost(falsePositiveCost, falseNegativeCost).GetSum();

    /// <summary>Divides the total cost by the weight of all rows, including correct decisions.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A cost is negative or not finite.</exception>
    public double MeanCost(double falsePositiveCost, double falseNegativeCost) =>
        Cost(falsePositiveCost, falseNegativeCost).GetSum(_total);

    internal static void CheckCosts(double falsePositiveCost, double falseNegativeCost)
    {
        if (!(falsePositiveCost >= 0 && double.IsFinite(falsePositiveCost)))
        {
            throw new ArgumentOutOfRangeException(nameof(falsePositiveCost), "Supply a finite cost of zero or more.");
        }

        if (!(falseNegativeCost >= 0 && double.IsFinite(falseNegativeCost)))
        {
            throw new ArgumentOutOfRangeException(nameof(falseNegativeCost), "Supply a finite cost of zero or more.");
        }
    }

    private ExactProductSum Cost(double falsePositiveCost, double falseNegativeCost)
    {
        CheckCosts(falsePositiveCost, falseNegativeCost);
        var alarms = _falsePositive;
        var misses = _falseNegative;
        alarms.Multiply(falsePositiveCost);
        misses.Multiply(falseNegativeCost);
        return Add(alarms, misses);
    }

    private static ExactProductSum Add(ExactProductSum first, ExactProductSum second)
    {
        first.Add(second);
        return first;
    }

    private static double Ratio(ExactProductSum part, ExactProductSum total) =>
        total.Sign == 0 ? double.NaN : part.GetSum(total);

    private static double MeanRate(ExactProductSum hits, ExactProductSum positives,
        ExactProductSum correctNegatives, ExactProductSum negatives)
    {
        if (positives.Sign == 0 || negatives.Sign == 0)
        {
            return double.NaN;
        }

        // Use a common denominator for (TP / P + TN / N) / 2. Rounding the two
        // rates first can make equally good plans compare differently.
        hits.Multiply(negatives);
        correctNegatives.Multiply(positives);
        var pairs = positives;
        pairs.Multiply(negatives);
        return Add(hits, correctNegatives).GetSum(Add(pairs, pairs));
    }

    // A single scale for all four cells can erase an entire class. Keep each sum separately.
    // Whole counts add exactly in a double. Save only terms that would overflow or lose digits.
    internal struct Cell
    {
        private double _sum;
        private double _correction;
        private ExactProductSum _extra;

        internal int Count { get; private set; }

        internal readonly ExactProductSum Weight
        {
            get
            {
                var weight = _extra;
                weight.AddProduct(_sum, 1);
                weight.AddProduct(_correction, 1);
                return weight;
            }
        }

        internal void Add(double weight)
        {
            Count++;
            Accumulate(weight);
        }

        internal void Remove(double weight)
        {
            Count--;
            Accumulate(-weight);
        }

        private void Accumulate(double weight)
        {
            var next = _sum + weight;
            if (!double.IsFinite(next))
            {
                _extra.AddProduct(weight, 1);
                return;
            }

            var error = FloatingPointSummation<double>.RoundingError(_sum, weight, next);
            _sum = next;
            if (error != 0)
            {
                // Repeated fractional weights often round on every row. Only the part
                // that the correction cannot hold needs arbitrary precision.
                var corrected = _correction + error;
                _extra.AddProduct(FloatingPointSummation<double>.RoundingError(_correction, error, corrected), 1);
                _correction = corrected;
            }
        }
    }
}
