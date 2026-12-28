// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Learning.Explainability;
using Axiotypic.Learning.Modeling;
using Axiotypic.Modeling;

namespace Axiotypic.Learning.Bayesian;

/// <summary>Reuses one transformed row batch across a bounded block of complete coefficient vectors.</summary>
internal sealed class PosteriorBatch
{
    private readonly FormulaRows _data;
    private readonly PredictionScale _scale;
    private readonly int _rows;
    private readonly int _subsets;
    private readonly double[] _means;
    private readonly CompensatedTotal[] _totals;

    private PosteriorBatch(FormulaRows data, PredictionScale scale, int rows, int draws, int subsets)
    {
        _data = data;
        _scale = scale;
        _rows = rows;
        _subsets = subsets;
        _means = new double[draws * subsets];
        _totals = new CompensatedTotal[draws];
    }

    internal int DrawCount => _totals.Length;
    internal long Evaluations { get; private set; }
    internal ReadOnlySpan<double> Means(int draw) => _means.AsSpan(draw * _subsets, _subsets);

    internal static PosteriorBatch Create(CoefficientDraws source, FormulaRows data, PredictionScale scale,
        DesignSchema schema, ShapLimits limits)
    {
        if (limits.MaxBatchRows < 1 || limits.MaxEvaluations < 1 || limits.MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "All limits must be positive.");
        }

        var inputs = schema.Inputs.Count;
        var subsets = 1 << inputs;
        var n = data.QueryCount;
        var b = data.ReferenceCount;
        var count = (long)source.Chains * source.Draws;
        var rows = inputs == 0 ? 1 : Math.Min(b, limits.MaxBatchRows);
        var cells = (Int128)n * count;
        if (cells > Array.MaxLength || cells * inputs > Array.MaxLength || (long)rows * schema.ColumnCount > Array.MaxLength)
        {
            throw new NotSupportedException("A prediction batch or result exceeds the maximum array length.");
        }

        // The complete subset needs one row. Only the empty subset can be common to several queries.
        Int128 scores = n;
        if (inputs > 0)
        {
            scores += (Int128)b * ((long)n * (subsets - 2) + (scale.SharedBase ? 1 : n));
        }

        if (scores * count > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need up to {scores * count} scores. The limit is {limits.MaxEvaluations}.");
        }

        // Reserve the result and the larger of the scoring workspace and one summary's two sorted arrays.
        var result = sizeof(double) * (cells * (inputs + 2) + count) + IntPtr.Size * inputs;
        var rowBytes = data.BytesPerRow + sizeof(double) * (inputs + (long)schema.ColumnCount + 3);
        var fixedBytes = (Int128)rows * rowBytes + sizeof(double) * (inputs + (long)schema.ColumnCount) + 3L * IntPtr.Size * inputs;
        var drawBytes = sizeof(double) * (subsets + (long)schema.ColumnCount) + Unsafe.SizeOf<CompensatedTotal>() + IntPtr.Size;
        var required = result + Int128.Max(fixedBytes + drawBytes, 2L * sizeof(double) * count);
        if (required > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need at least {required} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        var capacity = (long)((limits.MaxBytes - result - fixedBytes) / drawBytes);
        var draws = Math.Min(Math.Min(count, capacity), Math.Min(limits.MaxBatchRows, Array.MaxLength / subsets));
        return new PosteriorBatch(data, scale, rows, (int)draws, subsets);
    }

    internal void Calculate(int query, ReadOnlySpan<CoefficientVector?> vectors, CancellationToken token)
    {
        var firstMask = _scale.SharedBase && query > 0 && _subsets > 1 ? 1 : 0;
        for (var mask = firstMask; mask < _subsets; mask++)
        {
            var count = mask == _subsets - 1 ? 1 : _data.ReferenceCount;
            Array.Clear(_totals);
            var first = 0;
            while (first < count)
            {
                token.ThrowIfCancellationRequested();
                var length = Math.Min(_rows, count - first);
                var design = _data.Transform(query, mask, first, length);
                var offset = _scale.BatchOffset(query, length);
                for (var i = 0; i < vectors.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (vectors[i] is { } coefficients)
                    {
                        var scores = _scale.Predict(design, coefficients, offset, query);
                        foreach (var score in scores)
                        {
                            if (!double.IsFinite(score))
                            {
                                throw new OverflowException($"Nonfinite prediction for query {query}, subset {mask}.");
                            }

                            _totals[i].Add(score);
                        }

                        Evaluations += length;
                    }
                }

                first += length;
            }

            for (var i = 0; i < vectors.Length; i++)
            {
                _means[i * _subsets + mask] = _totals[i].DivideBy(count);
            }
        }
    }
}
