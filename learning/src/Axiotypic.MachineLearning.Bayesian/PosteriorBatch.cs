// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Computes the mean prediction for each subset of inputs, separately for each draw.</summary>
/// <remarks>
/// A set bit selects the query's value for that input. Each other input comes from the same reference
/// row. For example, with age first and group second, mask 1 uses the query age and the reference
/// groups. The draws in a batch share the work of building the design rows. Each draw scores
/// those rows with its own coefficients.
/// </remarks>
internal sealed class PosteriorBatch
{
    private readonly FormulaRows _data;
    private readonly RegressionSpec _spec;
    private readonly QueryScale _scale;
    private readonly int _rows;
    private readonly int _subsets;
    private readonly double[] _means;
    private readonly double[] _remainders;
    private readonly CompensatedTotal[] _totals;
    private readonly ShapProgress? _progress;

    private PosteriorBatch(FormulaRows data, QueryScale scale, RegressionSpec spec,
        int rows, int draws, int subsets, bool keepRemainders, long batchCount, ShapProgress? progress)
    {
        _data = data;
        _spec = spec;
        _scale = scale;
        _rows = rows;
        _subsets = subsets;
        _means = new double[draws * subsets];
        _remainders = keepRemainders ? new double[_means.Length] : [];
        _totals = new CompensatedTotal[draws];
        BatchCount = batchCount;
        _progress = progress;
    }

    internal int DrawCount => _totals.Length;
    internal long Evaluations { get; private set; }

    // One batch scores a block of design rows with every draw in the group, including a group whose
    // draws are all excluded. The count is then known before any coefficient is read.
    internal long BatchCount { get; }

    // Here draw is the position within the current batch. Each slice runs from mask zero (the
    // reference mean) to the full mask (the query prediction). A remainder stores the low-order
    // part of the corresponding mean so subtracting nearly equal means can recover a small change.
    internal ReadOnlySpan<double> Means(int draw) => _means.AsSpan(draw * _subsets, _subsets);
    internal ReadOnlySpan<double> Remainders(int draw) =>
        _remainders.Length == 0 ? default : _remainders.AsSpan(draw * _subsets, _subsets);

    internal static PosteriorBatch Create(CoefficientDraws source, FormulaRows data, QueryScale scale,
        RegressionSpec spec, ShapLimits limits)
    {
        limits.CheckPositive(nameof(limits));

        var schema = spec.Design.Schema;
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

        // Budget before reading weights. A zero-weight draw can still have finite coefficients
        // and must then produce a prediction, so allow for scoring every draw.
        var scores = data.Evaluations(scale.SharedBase);
        if (scores * count > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need up to {scores * count} scores. The limit is {limits.MaxEvaluations}.");
        }

        // Reserve the result and the larger of the scoring workspace and one summary's two sorted arrays.
        var result = sizeof(double) * (cells * (inputs + 2) + count) + IntPtr.Size * inputs;
        var rowBytes = data.BytesPerRow + sizeof(double) * (inputs + (long)schema.ColumnCount + 3);
        var fixedBytes = (Int128)rows * rowBytes + sizeof(double) * (long)schema.ColumnCount +
            ExactContributions.Bytes(inputs) + 3L * IntPtr.Size * inputs;
        // Two large subset averages can round to the same double while their difference is
        // meaningful. A single score needs no averaging, and a model without inputs has no differences.
        var keepRemainders = b > 1 && subsets > 1;
        var meanCells = keepRemainders ? 2L * subsets : subsets;
        var drawBytes = sizeof(double) * (meanCells + schema.ColumnCount) + Unsafe.SizeOf<CompensatedTotal>() + IntPtr.Size;
        var required = result + Int128.Max(fixedBytes + drawBytes, 2L * sizeof(double) * count);
        if (required > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need at least {required} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        var capacity = (long)((limits.MaxBytes - result - fixedBytes) / drawBytes);
        var draws = Math.Min(Math.Min(count, capacity), Math.Min(limits.MaxBatchRows, Array.MaxLength / subsets));

        // Each query takes one batch for its prediction. The reference mean and every partial subset take
        // one batch for each block of reference rows. A shared reference mean is computed once per group.
        // Each batch plans at least one score, so the count cannot exceed the evaluation limit.
        var blocks = ((long)b + rows - 1) / rows;
        var perGroup = inputs == 0 ? n : n + blocks * ((long)n * (subsets - 2) + (scale.SharedBase ? 1 : n));
        var batches = (count + draws - 1) / draws * perGroup;
        return new PosteriorBatch(data, scale, spec, rows, (int)draws, subsets, keepRemainders, batches, limits.Progress);
    }

    internal void Calculate(int query, ReadOnlySpan<CoefficientVector?> vectors, CancellationToken token)
    {
        // Mask zero averages the reference predictions. When that average is common to all
        // queries, leave it in place after the first query. With no inputs it is also the full mask.
        var firstMask = _scale.SharedBase && query > 0 && _subsets > 1 ? 1 : 0;
        for (var mask = firstMask; mask < _subsets; mask++)
        {
            // The full mask takes every input from the query, so all reference rows give the same score.
            var count = mask == _subsets - 1 ? 1 : _data.ReferenceCount;
            _totals.AsSpan(0, vectors.Length).Clear();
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
                        var scores = _scale.Name == PredictionScale.LinearPredictor
                            ? _spec.LinearPredictor(design, coefficients, offset)
                            : _scale.ApplyTrials(_spec.PredictMean(design, coefficients, offset), query,
                                design, coefficients, offset);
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

                // A request during the last draw must not count this batch, as in the other SHAP methods.
                token.ThrowIfCancellationRequested();
                _progress?.CompleteBatch();
                first += length;
            }

            for (var i = 0; i < vectors.Length; i++)
            {
                var index = i * _subsets + mask;
                var (center, remainder) = _totals[i].Mean(count);
                _means[index] = center;
                if (_remainders.Length != 0)
                {
                    _remainders[index] = remainder;
                }
            }
        }
    }
}
