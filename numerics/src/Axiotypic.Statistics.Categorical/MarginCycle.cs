// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Repeated proportional adjustment of fitted counts to each margin in turn.</summary>
/// <remarks>
/// The method is from <see href="https://doi.org/10.1214/aoms/1177731829">Deming and Stephan (1940)</see>.
/// <see href="https://doi.org/10.1214/aoms/1177696968">Fienberg (1970)</see> proves that it converges for two-way tables of
/// positive numbers, and extends the method to more axes. An adjustment multiplies every count that belongs to a total by one
/// factor. This keeps the logs of the counts, so that neither a large offset nor a product of many factors can overflow or
/// become zero on the way to an ordinary result.
/// </remarks>
internal sealed class MarginCycle
{
    private readonly MarginProblem _problem;
    private readonly int[][] _slices;
    private readonly double[][] _logTargets;
    private readonly double[] _logMeans;
    private readonly double[] _means;
    private readonly double[] _sums;
    private readonly double[] _peaks;

    /// <summary>Starts from the exponential of the offset.</summary>
    /// <param name="problem">The margins, each with only positive totals for its possible cells.</param>
    /// <param name="cells">The possible cells of the full table.</param>
    /// <param name="slices">For each margin, the position of the total that each possible cell belongs to.</param>
    internal MarginCycle(MarginProblem problem, int[] cells, int[][] slices)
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
        _sums = new double[largest];
        _peaks = new double[largest];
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

            // A total without a possible cell has a sum of zero here, and no cell reads its factor. Take the logs together,
            // because Clear can slow each later call to Math.Log on .NET 11.0.1.
            TensorPrimitives.Log(sums, sums);
            TensorPrimitives.Subtract(targets, sums, sums);
            for (var i = 0; i < slices.Length; i++)
                _logMeans[i] += sums[slices[i]];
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
            var sums = _sums.AsSpan(0, targets.Length);
            sums.Clear();
            for (var i = 0; i < slices.Length; i++)
                sums[slices[i]] += _means[i];

            for (var i = 0; i < sums.Length; i++)
            {
                var error = Math.Abs(sums[i] - targets[i]);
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
