// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Explainability;

/// <summary>Builds and scores mixed rows without retaining a matrix for each subset.</summary>
internal sealed class DenseSubsets(DenseSubsets.Predict predict, int[] bits, int batch, int fullMask)
{
    internal delegate void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    private readonly double[] _features = new double[batch * bits.Length];
    private readonly double[] _scores = new double[batch];

    internal long EvaluationCount { get; private set; }

    internal long BatchCount { get; private set; }

    internal double Mean(in ReadOnlyTensorSpan<double> reference, in ReadOnlyTensorSpan<double> rows,
        int query, int mask, CancellationToken token)
    {
        var count = mask == fullMask ? 1 : (int)reference.Lengths[0];
        var total = new CompensatedTotal();
        var first = 0;
        while (first < count)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(count - first, _scores.Length);
            for (var row = 0; row < length; row++)
            {
                for (var column = 0; column < bits.Length; column++)
                {
                    // All omitted columns come from the same reference row, including any actual missing values.
                    _features[row * bits.Length + column] = (mask & bits[column]) == 0
                        ? reference[first + row, column]
                        : rows[query, column];
                }
            }

            var destination = _scores.AsSpan(0, length);
            try
            {
                predict(_features.AsReadOnlyTensorSpan([length, bits.Length]), destination);
            }
            catch (OverflowException error)
            {
                // RegressionModel checks its own output buffer. Locate a failed row without scoring it again.
                for (var row = 0; row < length; row++)
                {
                    if (!double.IsFinite(destination[row]))
                    {
                        throw new OverflowException(Failure(query, first + row, mask), error);
                    }
                }

                throw;
            }

            token.ThrowIfCancellationRequested();
            BatchCount++;
            EvaluationCount += length;
            for (var row = 0; row < length; row++)
            {
                if (!double.IsFinite(destination[row]))
                {
                    throw new ArithmeticException(Failure(query, first + row, mask));
                }

                total.Add(destination[row]);
            }

            first += length;
        }

        return total.DivideBy(count);
    }

    private string Failure(int query, int reference, int mask)
    {
        var source = mask == 0 ? $"reference row {reference}"
            : mask == fullMask ? $"query row {query}"
            : $"query row {query}, reference row {reference}, subset {mask}";
        return $"Nonfinite prediction for {source}.";
    }
}
