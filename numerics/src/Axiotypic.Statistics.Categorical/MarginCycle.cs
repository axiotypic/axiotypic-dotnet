// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Repeated proportional adjustment of fitted counts to each margin in turn.</summary>
/// <remarks>
/// The method is from <see href="https://doi.org/10.1214/aoms/1177731829">Deming and Stephan (1940)</see>.
/// <see href="https://doi.org/10.1214/aoms/1177696968">Fienberg (1970)</see> proves that it converges for two-way tables of
/// positive numbers, and extends the method to more axes. An adjustment multiplies every count that belongs to a total by one
/// factor. Working with logs avoids overflow when the exponential of an offset or the product of many factors is too large.
/// </remarks>
internal sealed class MarginCycle
{
    private readonly MarginProblem _problem;
    private readonly int[][] _slices;
    private readonly double[][] _logTargets;
    private readonly double[] _logMeans;
    private readonly double[] _means;
    private readonly DoubleDouble[] _sums;
    private readonly double[] _peaks;

    /// <summary>Starts from the offset, after removing model terms too large for small adjustments.</summary>
    /// <param name="problem">The margins, each with only positive totals for its possible cells.</param>
    /// <param name="cells">The possible cells of the full table.</param>
    /// <param name="slices">For each margin, the position of the total that each possible cell belongs to.</param>
    /// <param name="basis">The independent design columns when some cells are impossible.</param>
    /// <param name="cancellationToken">Cancels the reduction of a large offset.</param>
    internal MarginCycle(MarginProblem problem, int[] cells, int[][] slices, DesignMatrix? basis = null,
        CancellationToken cancellationToken = default)
    {
        _problem = problem;
        _slices = slices;
        _logTargets = [.. problem.Margins.Select(LogCounts)];
        _logMeans = new double[cells.Length];
        _means = new double[cells.Length];
        if (problem.Offset is { } offset)
        {
            for (var i = 0; i < cells.Length; i++)
                _logMeans[i] = offset.Values[cells[i]];
        }

        var largest = problem.Margins.Max(margin => margin.Counts.Length);
        _sums = new DoubleDouble[largest];
        _peaks = new double[largest];
        if (problem.Offset is not null && MatrixConstraints.NeedsReduction(_logMeans))
        {
            // With impossible cells, different slices can start at different levels of the other axes.
            // Use the rank calculation's basis to remove all the model terms together in that case.
            if (basis is null)
                ReduceOffset();
            else if (!MatrixConstraints.ReduceOffset(basis, _logMeans, cancellationToken))
                Array.Fill(_logMeans, double.NaN);
        }
    }

    // Any constant within a slice is already part of the model. Subtract the first offset in each slice before
    // fitting, so that adding a small adjustment to a large offset cannot erase an association. Use the idle counts
    // to keep the low parts until all the large terms have canceled.
    private void ReduceOffset()
    {
        for (var margin = 0; margin < _slices.Length; margin++)
        {
            var slices = _slices[margin];
            _sums.AsSpan(0, _logTargets[margin].Length).Fill(double.NaN);
            for (var i = 0; i < slices.Length; i++)
            {
                var log = new DoubleDouble(_logMeans[i], _means[i]);
                ref var first = ref _sums[slices[i]];
                if (double.IsNaN(first.High))
                    first = log;
                (_logMeans[i], _means[i]) = log - first;
            }
        }

        if (MatrixConstraints.NeedsReduction(_logMeans))
            Array.Fill(_logMeans, double.NaN);
    }

    /// <summary>Gets the fitted counts of the possible cells at the last <see cref="Check"/>.</summary>
    internal ReadOnlySpan<double> Means => _means;

    /// <summary>Adjusts the counts to every margin once, in the order of the request.</summary>
    internal void Sweep(CancellationToken cancellationToken)
    {
        for (var margin = 0; margin < _slices.Length; margin++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var slices = _slices[margin];
            ReadOnlySpan<double> targets = _logTargets[margin];
            var peaks = _peaks.AsSpan(0, targets.Length);
            peaks.Fill(double.NegativeInfinity);
            for (var i = 0; i < slices.Length; i++)
                peaks[slices[i]] = Math.Max(peaks[slices[i]], _logMeans[i]);

            // Divide each total's counts by the largest of them before leaving the log scale.
            for (var i = 0; i < slices.Length; i++)
                _logMeans[i] -= peaks[slices[i]];

            TensorPrimitives.Exp(_logMeans, _means);
            var sums = _sums.AsSpan(0, targets.Length);
            sums.Clear();
            for (var i = 0; i < slices.Length; i++)
                sums[slices[i]] += _means[i];

            // A total without a possible cell has a sum of zero here, and no cell reads its factor.
            var shifts = peaks;
            for (var i = 0; i < sums.Length; i++)
                shifts[i] = sums[i].High;
            TensorPrimitives.Log(shifts, shifts);
            TensorPrimitives.Subtract(targets, shifts, shifts);
            for (var i = 0; i < slices.Length; i++)
                _logMeans[i] += shifts[slices[i]];
        }
    }

    /// <summary>Compares every margin of the present counts with its target.</summary>
    internal MarginCheck Check(CancellationToken cancellationToken)
    {
        TensorPrimitives.Exp(_logMeans, _means);
        double absolute = 0, scaled = 0;
        int worstMargin = 0, worstCell = 0;
        for (var margin = 0; margin < _slices.Length; margin++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var slices = _slices[margin];
            var targets = _problem.Margins[margin].Counts;
            // A count that must reach zero can be too small to change a rounded total. Keep the difference
            // from the exact target so it still contributes to the correction.
            var differences = _sums.AsSpan(0, targets.Length);
            for (var i = 0; i < targets.Length; i++)
                differences[i] = -DoubleDouble.FromInt64(targets[i]);
            for (var i = 0; i < slices.Length; i++)
                differences[slices[i]] += _means[i];

            for (var i = 0; i < differences.Length; i++)
            {
                var error = Math.Abs(differences[i].High);
                var share = error / Math.Max(1L, targets[i]);
                if (share > scaled)
                    (worstMargin, worstCell) = (margin, i);
                // Math.Max returns NaN if either value is NaN.
                absolute = Math.Max(absolute, error);
                scaled = Math.Max(scaled, share);
            }
        }

        return new MarginCheck(absolute, scaled, worstMargin, worstCell, TensorPrimitives.Min<double>(_means));
    }

    private static double[] LogCounts(CountTable margin)
    {
        var logs = new double[margin.Counts.Length];
        TensorPrimitives.ConvertChecked(margin.Counts, logs);
        TensorPrimitives.Log(logs, logs);
        return logs;
    }
}
