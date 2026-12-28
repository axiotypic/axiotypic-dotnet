// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Axiotypic.MachineLearning.Explainability;

internal readonly struct Sampling
{
    private readonly int _workers;

    internal Sampling(int pairs, ulong seed, int maxDegreeOfParallelism)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pairs);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDegreeOfParallelism);
        Pairs = pairs;
        Seed = seed;
        _workers = Math.Min(pairs, maxDegreeOfParallelism);
    }

    internal int Pairs { get; }
    internal ulong Seed { get; }

    private int Workers(int inputs) => inputs == 1 ? 1 : _workers;

    internal Int128 Bytes(long buffers, int inputs, long values)
    {
        var workers = Workers(inputs);
        if (workers > Array.MaxLength)
        {
            throw new NotSupportedException("The number of workers exceeds the maximum array length.");
        }

        // Per worker: its slot, prediction buffers, order, prefix sums and pair averages. The running
        // moments are shared by all workers and reused for the next query.
        var perWorker = IntPtr.Size + buffers +
            (long)inputs * (sizeof(int) + Unsafe.SizeOf<CompensatedTotal>() + sizeof(double));
        return (Int128)workers * perWorker + (long)inputs * Unsafe.SizeOf<PairMoments>() +
            (Pairs > 1 ? values * sizeof(double) : 0);
    }

    internal double Calculate(ShapPredictor predictor, Tensor<double> reference, Tensor<double> rows,
        int[] columns, int[] offsets, int batch, double[] predictions, double[] values, double[]? errors,
        CancellationToken token)
    {
        var inputs = offsets.Length - 1;
        var workers = new PermutationWorker[Workers(inputs)];
        for (var i = 0; i < workers.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            workers[i] = new PermutationWorker(predictor, columns, offsets, batch);
        }

        var baseline = workers[0].Baseline(reference.AsReadOnlyTensorSpan(), token);
        var moments = new PairMoments[inputs];
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers.Length, CancellationToken = token };
        var seed = Seed;
        for (var query = 0; query < predictions.Length; query++)
        {
            token.ThrowIfCancellationRequested();
            var row = query;
            var features = rows.AsReadOnlyTensorSpan().Slice([row..(row + 1), 0..]);
            predictor.Score(features, predictions.AsSpan(row, 1), null, row, null, token);
            var prediction = predictions[row];
            if (inputs == 1)
            {
                // The only order and its reverse both go straight from the baseline to the prediction.
                values[row] = CheckFinite(prediction - baseline, row, 0);
                predictor.Progress?.CompletePairs(Pairs);
                continue;
            }

            Array.Clear(moments);
            var first = 0;
            while (first < Pairs)
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(workers.Length, Pairs - first);
                if (count == 1)
                {
                    Run(0);
                }
                else
                {
                    try
                    {
                        Parallel.For(0, count, options, Run);
                    }
                    catch (AggregateException ex)
                    {
                        // Preserve the model's exception type and stack as on the single-worker path.
                        ExceptionDispatchInfo.Throw(ex.InnerExceptions[0]);
                    }
                }

                // Consume completed pairs by index. Neither scheduling nor the worker limit changes this order.
                for (var slot = 0; slot < count; slot++)
                {
                    workers[slot].Accumulate(moments, first + slot + 1);
                }

                first += count;
            }

            for (var input = 0; input < inputs; input++)
            {
                var index = row * inputs + input;
                values[index] = CheckFinite(moments[input].Mean(Pairs), row, input);
                if (errors is not null)
                {
                    errors[index] = CheckFinite(moments[input].StandardError(Pairs), row, input);
                }
            }

            void Run(int slot)
            {
                workers[slot].Evaluate(reference.AsReadOnlyTensorSpan(), rows.AsReadOnlyTensorSpan(),
                    row, baseline, prediction, seed, first + slot, token);
                predictor.Progress?.CompletePairs(1);
            }
        }

        return baseline;
    }

    internal static double CheckFinite(double value, int row, int input) => double.IsFinite(value)
        ? value : throw new OverflowException($"Nonfinite SHAP result for query row {row}, input {input}.");
}
