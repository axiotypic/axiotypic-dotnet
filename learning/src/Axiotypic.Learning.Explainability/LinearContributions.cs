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
                    var group = new CompensatedTotal();
                    for (var i = offsets[input]; i < offsets[input + 1]; i++)
                    {
                        var column = columns[i];
                        var (center, remainder) = means[column];
                        var x = features[row, column];
                        var delta = (x - center) - remainder;
                        // Opposite finite extremes can overflow before multiplication by a small slope.
                        var slope = slopes[column];
                        var term = double.IsFinite(delta) ? slope * delta
                            : 2 * (slope * ((0.5 * x - 0.5 * center) - 0.5 * remainder));
                        group.Add(term);
                    }

                    var value = group.DivideBy(1);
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
