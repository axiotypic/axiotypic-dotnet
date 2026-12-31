// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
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
    // Short rows cost less to adjust by index than by calling the tensor operations for each row.
    private const int MinimumRowLength = 16;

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
        if (problem.NeedsOffsetReduction)
        {
            // With impossible cells, different slices can start at different levels of the other axes.
            // Use the rank calculation's basis to remove all the model terms together in that case.
            if (basis is null)
                ReduceOffset(cancellationToken);
            else if (!MatrixConstraints.ReduceOffset(basis, _logMeans, cancellationToken))
                Array.Fill(_logMeans, double.NaN);
        }
    }

    // In a complete table the first cell of each slice sets the omitted axes to their first levels.
    // Subtracting its offset removes a model term. Several shifts of different sizes can cancel only
    // after the last subtraction, so keep whole multiples of double.Epsilon until then.
    private void ReduceOffset(CancellationToken cancellationToken)
    {
        var offsets = Array.ConvertAll(_logMeans, ExactDouble.InSubnormalUnits);
        var first = new int[_sums.Length];
        foreach (var slices in _slices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Visit the first cell last so its offset is available to the rest of the slice.
            for (var i = slices.Length - 1; i >= 0; i--)
                first[slices[i]] = i;
            for (var i = slices.Length - 1; i >= 0; i--)
                offsets[i] -= offsets[first[slices[i]]];
        }

        for (var i = 0; i < offsets.Length; i++)
            _logMeans[i] = ExactDouble.DivideInSubnormalUnits(offsets[i], BigInteger.One);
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
            var width = _problem.RowLength(margin);
            var peaks = _peaks.AsSpan(0, targets.Length);
            Center(slices, width, peaks);

            TensorPrimitives.Exp(_logMeans, _means);
            var sums = _sums.AsSpan(0, targets.Length);
            sums.Clear();
            Accumulate(slices, width, sums);

            // A total without a possible cell has a sum of zero here, and no cell reads its factor.
            var shifts = peaks;
            for (var i = 0; i < sums.Length; i++)
                shifts[i] = sums[i].High;
            TensorPrimitives.Log(shifts, shifts);
            TensorPrimitives.Subtract(targets, shifts, shifts);
            if (width >= MinimumRowLength)
            {
                for (var j = 0; j < shifts.Length; j++)
                {
                    var row = _logMeans.AsSpan(j * width, width);
                    TensorPrimitives.Add(row, shifts[j], row);
                }
            }
            else
            {
                for (var i = 0; i < slices.Length; i++)
                    _logMeans[i] += shifts[slices[i]];
            }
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
            var targets = _problem.Margins[margin].Counts;
            // A count that must reach zero can be too small to change a rounded total. Keep the difference
            // from the exact target so it still contributes to the correction.
            var differences = _sums.AsSpan(0, targets.Length);
            for (var i = 0; i < targets.Length; i++)
                differences[i] = -DoubleDouble.FromInt64(targets[i]);
            Accumulate(_slices[margin], _problem.RowLength(margin), differences);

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

    // Near a forced zero, even a loss in the low part could hide the whole discrepancy. Repeat the
    // check with an upper bound on the discarded pieces for each total. Reuse the idle peak buffer.
    internal double ErrorBound(CancellationToken cancellationToken)
    {
        double bound = 0;
        for (var margin = 0; margin < _slices.Length; margin++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targets = _problem.Margins[margin].Counts;
            var losses = _peaks.AsSpan(0, targets.Length);
            losses.Clear();
            for (var i = 0; i < targets.Length; i++)
                _sums[i] = -DoubleDouble.FromInt64(targets[i]);
            var slices = _slices[margin];
            for (var i = 0; i < slices.Length; i++)
            {
                var j = slices[i];
                _sums[j] = _sums[j].Add(_means[i], out var lost);
                if (lost != 0)
                    losses[j] = Math.BitIncrement(losses[j] + Math.Abs(lost));
            }

            for (var i = 0; i < targets.Length; i++)
            {
                var error = Math.Abs(_sums[i].High);
                if (_sums[i].Low != 0)
                    error = Math.BitIncrement(error);
                if (losses[i] != 0)
                    error = Math.BitIncrement(error + losses[i]);
                bound = Math.Max(bound, error);
            }
        }
        return bound;
    }

    // Divide each total's counts by their maximum before leaving the log scale.
    private void Center(int[] slices, int width, Span<double> peaks)
    {
        if (width >= MinimumRowLength)
        {
            for (var j = 0; j < peaks.Length; j++)
            {
                var row = _logMeans.AsSpan(j * width, width);
                TensorPrimitives.Subtract(row, TensorPrimitives.Max<double>(row), row);
            }
            return;
        }

        peaks.Fill(double.NegativeInfinity);
        for (var i = 0; i < slices.Length; i++)
            peaks[slices[i]] = Math.Max(peaks[slices[i]], _logMeans[i]);
        for (var i = 0; i < slices.Length; i++)
            _logMeans[i] -= peaks[slices[i]];
    }

    private void Accumulate(int[] slices, int width, Span<DoubleDouble> sums)
    {
        if (sums.Length == 1)
        {
            var total = sums[0];
            foreach (var count in _means)
                total = total.Add(count);
            sums[0] = total;
            return;
        }

        if (width > 1)
        {
            // Interleave independent rows so one addition need not wait for the preceding one.
            // Keep the same order within each total and limit the number of rows in use at once.
            const int batch = 16;
            for (var start = 0; start < sums.Length; start += batch)
            {
                var stop = Math.Min(sums.Length, start + batch);
                for (var i = 0; i < width; i++)
                    for (var j = start; j < stop; j++)
                        sums[j] = sums[j].Add(_means[j * width + i]);
            }
            return;
        }

        for (var i = 0; i < slices.Length; i++)
        {
            ref var sum = ref sums[slices[i]];
            sum = sum.Add(_means[i]);
        }
    }

    private static double[] LogCounts(CountTable margin)
    {
        var logs = new double[margin.Counts.Length];
        TensorPrimitives.ConvertChecked(margin.Counts, logs);
        TensorPrimitives.Log(logs, logs);
        return logs;
    }
}
