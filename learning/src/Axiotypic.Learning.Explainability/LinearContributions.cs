// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Explainability;

/// <summary>Scores each original row once and applies slopes to centered inputs.</summary>
internal sealed class LinearContributions(ShapPredictor predictor, FittedStandardizer? standardizer,
    int width, int batch)
{
    private readonly double[]? _transformed = standardizer is null ? null : new double[batch * width];

    internal double Calculate(in ReadOnlyTensorSpan<double> reference, in ReadOnlyTensorSpan<double> rows,
        ReadOnlySpan<double> slopes, ReadOnlySpan<int> columns, ReadOnlySpan<int> offsets,
        Span<double> predictions, Span<double> values, CancellationToken token)
    {
        var referenceCount = (int)reference.Lengths[0];
        var scores = new double[Math.Min(batch, referenceCount)];
        var total = new CompensatedTotal();
        var sums = new CompensatedTotal[width];
        var first = 0;
        while (first < referenceCount)
        {
            var count = Math.Min(batch, referenceCount - first);
            var features = Score(reference, first, scores.AsSpan(0, count), isReference: true, token);
            for (var row = 0; row < count; row++)
            {
                total.Add(scores[row]);
                for (var column = 0; column < width; column++)
                {
                    sums[column].Add(features[row, column]);
                }
            }

            first += count;
        }

        var means = new (double Center, double Remainder)[width];
        for (var column = 0; column < width; column++)
        {
            means[column] = sums[column].Mean(referenceCount);
        }

        // The fitted model may use centered arithmetic or more precision than its reported intercept and slopes.
        var baseline = total.DivideBy(referenceCount);
        var inputs = offsets.Length - 1;
        first = 0;
        while (first < predictions.Length)
        {
            var count = Math.Min(batch, predictions.Length - first);
            var features = Score(rows, first, predictions.Slice(first, count), isReference: false, token);
            for (var row = 0; row < count; row++)
            {
                token.ThrowIfCancellationRequested();
                for (var input = 0; input < inputs; input++)
                {
                    var group = columns[offsets[input]..offsets[input + 1]];
                    double value;
                    if (group.Length == 1)
                    {
                        var column = group[0];
                        value = ColumnEffect(column, features[row, column], slopes[column], means[column]);
                    }
                    else
                    {
                        value = GroupEffect(features, row, group, slopes, means);
                    }

                    if (!double.IsFinite(value))
                    {
                        throw new OverflowException(
                            $"Nonfinite contribution for query row {first + row}, input {input}.");
                    }

                    values[(first + row) * inputs + input] = value;
                }
            }

            first += count;
        }

        return baseline;
    }

    private double ColumnEffect(int column, double x, double slope, (double Center, double Remainder) mean)
    {
        var (center, remainder) = mean;
        if (!double.IsNormal(slope) && predictor.Regression is { } model)
        {
            return RegressionContrast.SmallSlopeEffect(model, column, x, center, remainder).Center;
        }

        // Opposite finite extremes can overflow before multiplication by a small slope.
        var delta = (x - center) - remainder;
        return double.IsFinite(delta) ? slope * delta : 2 * (slope * ((0.5 * x - 0.5 * center) - 0.5 * remainder));
    }

    private double GroupEffect(in ReadOnlyTensorSpan<double> features, int row, ReadOnlySpan<int> columns,
        ReadOnlySpan<double> slopes, ReadOnlySpan<(double Center, double Remainder)> means)
    {
        // Individual products can overflow even when the group's effect is small. Leave room for the
        // product of two significands below 2 and undo the common power of two only after cancellation.
        var shift = 0;
        foreach (var column in columns)
        {
            var largest = Math.Max(Math.Abs(features[row, column]), Math.Abs(means[column].Center));
            if (largest != 0 && slopes[column] != 0)
            {
                shift = Math.Max(shift, Math.ILogB(largest) + Math.ILogB(slopes[column]) - 1021);
            }
        }

        var sum = new CompensatedTotal();
        // The product errors can themselves be large enough to hide the offset until they cancel.
        var errors = new CompensatedTotal();
        // Keep tiny effects out of the common scaling so they survive cancellation of large terms.
        var small = new CompensatedTotal();
        foreach (var column in columns)
        {
            var (center, remainder) = means[column];
            if (!double.IsNormal(slopes[column]) && predictor.Regression is { } model)
            {
                small.Add(RegressionContrast.SmallSlopeEffect(model, column, features[row, column], center, remainder));
                continue;
            }

            var slope = shift == 0 ? slopes[column] : Math.ScaleB(slopes[column], -shift);
            // Subtracting first could lose the entire reference offset when another column cancels x.
            AddProduct(ref sum, ref errors, slope, features[row, column]);
            AddProduct(ref sum, ref errors, slope, -center);
            AddProduct(ref sum, ref errors, slope, -remainder);
        }

        sum.Add(errors.DivideBy(1));
        return Math.ScaleB(sum.DivideBy(1), shift) + small.DivideBy(1);
    }

    private static void AddProduct(ref CompensatedTotal sum, ref CompensatedTotal errors, double slope, double value)
    {
        var product = slope * value;
        sum.Add(product);
        errors.Add(Math.FusedMultiplyAdd(slope, value, -product));
    }

    // Use the fitted transform once per batch, for both prediction and attribution. The public means and
    // scales alone do not retain the standardizer's rounding corrections.
    private ReadOnlyTensorSpan<double> Score(in ReadOnlyTensorSpan<double> source, int first,
        Span<double> destination, bool isReference, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var features = source.Slice([first..(first + destination.Length), 0..]);
        if (standardizer is not null)
        {
            standardizer.TransformInto(features, _transformed.AsSpan(0, destination.Length * width));
            features = _transformed.AsReadOnlyTensorSpan([destination.Length, width]);
        }

        predictor.Score(features, destination, isReference ? first : null, isReference ? null : first, null, token);
        return features;
    }
}
