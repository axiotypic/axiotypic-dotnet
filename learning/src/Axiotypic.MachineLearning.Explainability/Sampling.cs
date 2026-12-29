// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Schedules pairs of input orders and combines their contributions one query at a time.</summary>
/// <remarks>The seed and pair index determine the order. Reusing them for each query lets a caller
/// compare rows using the same sampled orders. The two directions of one pair count as a single
/// observation when estimating the standard error.</remarks>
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

    internal Int128 Bytes(long buffers, int inputs, long values)
    {
        var errorBytes = Pairs > 1 ? values * sizeof(double) : 0;
        if (inputs == 1)
        {
            return buffers + errorBytes;
        }

        if (_workers > Array.MaxLength)
        {
            throw new NotSupportedException("The number of workers exceeds the maximum array length.");
        }

        // Per worker: its slot, prediction buffers, order, prefix sums and pair averages. The running
        // moments are shared by all workers and reused for the next query.
        var perWorker = IntPtr.Size + buffers +
            (long)inputs * (sizeof(int) + Unsafe.SizeOf<CompensatedTotal>() + 2 * sizeof(double));
        return (Int128)_workers * perWorker + (long)inputs * Unsafe.SizeOf<PairMoments>() + errorBytes;
    }

    internal double Calculate(ShapPredictor predictor, Tensor<double> reference, Tensor<double> rows,
        int[] columns, int[] offsets, int batch, double[] predictions, double[] values, double[]? errors,
        CancellationToken token)
    {
        var inputs = offsets.Length - 1;
        var workers = new PermutationWorker[_workers];
        for (var i = 0; i < workers.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            workers[i] = new PermutationWorker(predictor, columns, offsets, batch);
        }

        var baseline = predictor.Baseline(reference.AsReadOnlyTensorSpan(), workers[0].Scores, token);
        var moments = new PairMoments[inputs];
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers.Length, CancellationToken = token };
        var seed = Seed;
        for (var query = 0; query < predictions.Length; query++)
        {
            token.ThrowIfCancellationRequested();
            var row = query;
            var prediction = predictor.Query(rows.AsReadOnlyTensorSpan(), row, predictions, token);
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
                values[index] = Shap.CheckFinite(moments[input].Mean(Pairs), row, input);
                if (errors is not null)
                {
                    errors[index] = Shap.CheckFinite(moments[input].StandardError(Pairs), row, input);
                }
            }

            void Run(int slot)
            {
                workers[slot].Evaluate(reference.AsReadOnlyTensorSpan(), rows.AsReadOnlyTensorSpan(),
                    row, baseline, prediction, seed, first + slot, token);
                predictor.Progress?.CompletePairs(1);
            }
        }

        return baseline.Center;
    }
}
