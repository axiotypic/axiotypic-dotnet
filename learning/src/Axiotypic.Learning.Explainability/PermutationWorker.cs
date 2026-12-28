// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Learning.Explainability;

internal readonly record struct PermutationStep(int Pair, bool Reverse, int Step);

// One worker owns one prediction batch and one pair. No storage depends on the number of completed pairs.
internal sealed class PermutationWorker(ShapPredictor predictor, int[] columns, int[] offsets, int batch)
{
    private readonly double[] _features = new double[batch * columns.Length];
    private readonly double[] _scores = new double[batch];
    private readonly int[] _order = new int[offsets.Length - 1];
    private readonly CompensatedTotal[] _sums = new CompensatedTotal[offsets.Length - 1];
    private readonly double[] _changes = new double[offsets.Length - 1];

    internal double Baseline(in ReadOnlyTensorSpan<double> reference, CancellationToken token)
    {
        var total = new CompensatedTotal();
        var count = (int)reference.Lengths[0];
        var first = 0;
        while (first < count)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(count - first, _scores.Length);
            var scores = _scores.AsSpan(0, length);
            predictor.Score(reference.Slice([first..(first + length), 0..]), scores, first, null, null, token);
            foreach (var score in scores)
            {
                total.Add(score);
            }

            first += length;
        }

        return total.DivideBy(count);
    }

    internal void Evaluate(in ReadOnlyTensorSpan<double> reference, in ReadOnlyTensorSpan<double> rows,
        int query, double baseline, double prediction, ulong seed, int pair, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        for (var i = 0; i < _order.Length; i++)
        {
            _order[i] = i;
        }

        PhiloxStreams.Create(seed, RandomStreamOperation.LearningShapPermutation, job: pair).Shuffle(_order.AsSpan());
        var count = (int)reference.Lengths[0];
        Walk(reference, rows, query, pair, reverse: false, token);
        for (var i = 0; i < _order.Length - 1; i++)
        {
            _changes[i] = _sums[i].DivideBy(count);
        }

        _changes[^1] = prediction;
        Walk(reference, rows, query, pair, reverse: true, token);

        // The first input in the forward order enters last in the reverse order. Read the reverse
        // means backwards, so the previous 'before' becomes the next 'after'.
        var before = baseline;
        var reverseAfter = prediction;
        for (var i = 0; i < _order.Length; i++)
        {
            var after = _changes[i];
            var reverseBefore = i == _order.Length - 1 ? baseline : _sums[_order.Length - 2 - i].DivideBy(count);
            var sum = new CompensatedTotal();
            sum.Add(after);
            sum.Add(-before);
            sum.Add(reverseAfter);
            sum.Add(-reverseBefore);
            _changes[i] = Sampling.CheckFinite(sum.DivideBy(2), query, _order[i]);
            before = after;
            reverseAfter = reverseBefore;
        }
    }

    internal void Accumulate(PairMoments[] moments, int count)
    {
        for (var i = 0; i < _order.Length; i++)
        {
            moments[_order[i]].Add(_changes[i], count);
        }
    }

    private void Walk(in ReadOnlyTensorSpan<double> reference, in ReadOnlyTensorSpan<double> rows,
        int query, int pair, bool reverse, CancellationToken token)
    {
        Array.Clear(_sums);
        var width = columns.Length;
        var first = 0;
        while (first < reference.Lengths[0])
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min((int)reference.Lengths[0] - first, _scores.Length);
            for (var row = 0; row < length; row++)
            {
                for (var column = 0; column < width; column++)
                {
                    _features[row * width + column] = reference[first + row, column];
                }
            }

            var features = _features.AsReadOnlyTensorSpan([length, width]);
            var scores = _scores.AsSpan(0, length);
            for (var step = 0; step < _order.Length - 1; step++)
            {
                token.ThrowIfCancellationRequested();
                // Only the entering group changes. The last group would give the known query prediction.
                var input = reverse ? _order[^(step + 1)] : _order[step];
                for (var i = offsets[input]; i < offsets[input + 1]; i++)
                {
                    var column = columns[i];
                    var value = rows[query, column];
                    for (var row = 0; row < length; row++)
                    {
                        _features[row * width + column] = value;
                    }
                }

                predictor.Score(features, scores, first, query, null, token, new PermutationStep(pair, reverse, step));
                foreach (var score in scores)
                {
                    _sums[step].Add(score);
                }
            }

            first += length;
        }
    }
}
