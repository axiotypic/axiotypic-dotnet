// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Explainability;

internal readonly record struct PermutationStep(int Pair, bool Reverse, int Step);

// One worker owns one prediction batch and one pair. No storage depends on the number of completed pairs.
// For an order A, B, C the forward walk scores A and AB. The reverse walk scores C and BC.
// For B, average the change from A to AB with the change from C to BC. Both walks can reuse
// the reference mean at the start and the complete query prediction at the end.
internal sealed class PermutationWorker(ShapPredictor predictor, int[] columns, int[] offsets, int batch)
{
    private readonly double[] _features = new double[batch * columns.Length];
    private readonly double[] _scores = new double[batch];
    private readonly int[] _order = new int[offsets.Length - 1];
    private readonly CompensatedTotal[] _sums = new CompensatedTotal[offsets.Length - 1];
    private readonly (double Center, double Remainder)[] _changes = new (double, double)[offsets.Length - 1];

    internal Span<double> Scores => _scores;

    internal void Evaluate(in ReadOnlyTensorSpan<double> reference, in ReadOnlyTensorSpan<double> rows,
        int query, (double Center, double Remainder) baseline, double prediction, ulong seed, int pair,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        for (var i = 0; i < _order.Length; i++)
        {
            _order[i] = i;
        }

        // Only the pair index selects a stream within this seed. All queries use the same orders,
        // even if different workers handle the pair.
        PhiloxStreams.Create(seed, RandomStreamOperation.LearningShapPermutation, job: pair).Shuffle(_order.AsSpan());
        var count = (int)reference.Lengths[0];
        Walk(reference, rows, query, pair, reverse: false, token);
        for (var i = 0; i < _order.Length - 1; i++)
        {
            _changes[i] = _sums[i].Mean(count);
        }

        _changes[^1] = (prediction, 0);
        Walk(reference, rows, query, pair, reverse: true, token);

        // The first input in the forward order enters last in the reverse order. Read the reverse
        // means backwards, so the previous 'before' becomes the next 'after'.
        var before = baseline;
        var reverseAfter = (prediction, 0.0);
        for (var i = 0; i < _order.Length; i++)
        {
            var after = _changes[i];
            var reverseBefore = i == _order.Length - 1 ? baseline : _sums[_order.Length - 2 - i].Mean(count);
            var sum = new CompensatedTotal();
            sum.Add(after);
            sum.Subtract(before);
            sum.Add(reverseAfter);
            sum.Subtract(reverseBefore);
            _changes[i] = sum.Mean(2);
            Shap.CheckFinite(_changes[i].Center, query, _order[i]);
            before = after;
            reverseAfter = reverseBefore;
        }
    }

    internal void Accumulate(PairMoments[] moments, int count)
    {
        // The walk stores changes by position. Map each position back to its input before averaging pairs.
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
            var mixed = _features.AsSpan(0, length * width);
            MixedRows.Copy(reference, first, length, width, mixed);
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
                    MixedRows.SetColumn(mixed, width, column, rows[query, column]);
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
