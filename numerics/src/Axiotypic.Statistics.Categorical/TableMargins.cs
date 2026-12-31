// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

internal static class TableMargins
{
    // Include reference levels and lower margins for the categorical part of the design.
    internal static (double Absolute, double Scaled) Errors(TableBasis basis, double[] means, CancellationToken token)
    {
        var spec = basis.Design.Spec;
        var axes = spec.Table.Axes;
        var strides = new int[axes.Count];
        var stride = 1;
        for (var i = axes.Count - 1; i >= 0; i--)
        {
            strides[i] = stride;
            stride *= axes[i].LevelCount;
        }

        // Each term's full indicator space is contained in its hierarchical closure.
        var observed = new long[Math.Min(means.Length, spec.CandidateColumnCount)];
        var differences = new double[observed.Length];
        double absolute = 0, scaled = 0;
        foreach (var term in spec.Terms)
        {
            token.ThrowIfCancellationRequested();
            if (term.ColumnCount == 0)
                continue; // A singleton gives the same margin as its parent.

            var size = 1;
            foreach (var axis in term.Axes)
                size *= axis.LevelCount;
            Array.Clear(observed, 0, size);
            Array.Clear(differences, 0, size);
            foreach (var cell in spec.Sample.ActiveCells)
            {
                var key = 0;
                for (var i = 0; i < term.AxisIndices.Count; i++)
                {
                    var axis = term.AxisIndices[i];
                    var levels = axes[axis].LevelCount;
                    key = key * levels + cell / strides[axis] % levels;
                }

                var count = spec.Table.Counts[cell];
                observed[key] += count;
                differences[key] += means[cell] - count;
            }

            for (var i = 0; i < size; i++)
            {
                var error = Math.Abs(differences[i]);
                absolute = Math.Max(absolute, error);
                scaled = Math.Max(scaled, error / Math.Max(1L, observed[i]));
            }
        }

        // Check every supplied score equation, even if the numerical rank decision dropped its column.
        for (var j = spec.CandidateColumnCount; j < basis.CandidateToBasis.Length; j++)
        {
            token.ThrowIfCancellationRequested();
            var column = basis.GetColumn(j, centered: true);
            var error = new WeightedError();
            for (var row = 0; row < column.Length; row++)
            {
                var cell = basis.Design.RowToCell[row];
                error.Add(column[row], means[cell], basis.Design.Counts[row]);
            }

            absolute = Math.Max(absolute, error.Absolute);
            scaled = Math.Max(scaled, error.Scaled);
        }

        return (absolute, scaled);
    }

    // A restricted fit keeps the sum of the counts times each of its columns, and the totals that the sampling plan fixes.
    internal static (double Absolute, double Scaled) Errors(TableSample sample, DesignMatrix columns, double[] means,
        CancellationToken token)
    {
        var errors = new WeightedError[columns.ColumnCount];
        var totals = new double[sample.FixedTotals.Length];
        for (var row = 0; row < columns.RowCount; row++)
        {
            token.ThrowIfCancellationRequested();
            var cell = sample.ActiveCells[row];
            var count = sample.Table.Counts[cell];
            var values = columns.RowSpan(row);
            for (var j = 0; j < values.Length; j++)
                errors[j].Add(values[j], means[cell], count);

            if (totals.Length > 0)
                totals[sample.StratumByCell[cell]] += means[cell] - count;
        }

        double absolute = 0, scaled = 0;
        foreach (var error in errors)
        {
            absolute = Math.Max(absolute, error.Absolute);
            scaled = Math.Max(scaled, error.Scaled);
        }

        for (var i = 0; i < totals.Length; i++)
        {
            var error = Math.Abs(totals[i]);
            absolute = Math.Max(absolute, error);
            scaled = Math.Max(scaled, error / Math.Max(1L, sample.FixedTotals[i]));
        }

        return (absolute, scaled);
    }

    // Keep both sums in units of the same power of two. The absolute weighted count can
    // overflow even when the discrepancy and its ratio to the count are both finite.
    private struct WeightedError
    {
        private int _exponent;
        private double _difference;
        private double _size;

        internal readonly double Absolute => Math.ScaleB(Math.Abs(_difference), _exponent);

        internal readonly double Scaled => Math.Abs(_difference) / Math.Max(Math.ScaleB(1, -_exponent), _size);

        internal void Add(double weight, double mean, long count)
        {
            var exponent = Math.ILogB(weight);
            if (exponent > _exponent)
            {
                _difference = Math.ScaleB(_difference, _exponent - exponent);
                _size = Math.ScaleB(_size, _exponent - exponent);
                _exponent = exponent;
            }

            var scaled = Math.ScaleB(weight, -_exponent);
            _difference += scaled * (mean - count);
            _size += Math.Abs(scaled) * count;
        }
    }

    // The joint Poisson mass factors into a conditional multinomial mass times the Poisson
    // mass of each stratum total. Use the actual fitted sums even when convergence is approximate.
    internal static double LogLikelihood(TableSample sample, double[] means, double joint, CancellationToken token)
    {
        if (sample.Kind == SamplingKind.Poisson)
            return joint;

        var sums = new double[sample.FixedTotals.Length];
        foreach (var cell in sample.ActiveCells)
            sums[sample.StratumByCell[cell]] += means[cell];

        for (var i = 0; i < sums.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var count = sample.FixedTotals[i];
            if (count == 0)
                continue;

            if (count <= int.MaxValue && sums[i] <= int.MaxValue)
            {
                joint -= new PoissonDistribution(sums[i]).LogProbability((int)count);
                continue;
            }

            // Individual counts fit Int32, but their sum can be larger. Above this range
            // the next Stirling term 1/(360 n^3) is below 1e-29. Avoid log(n!) cancellation.
            joint += 0.5 * Math.Log(2 * Math.PI * count) + 1.0 / (12.0 * count) + count * Loss((sums[i] - count) / count);
        }

        return joint;
    }

    // A count n with mean n(1 + c) loses n(c - log(1 + c)) of log likelihood against a mean of n.
    internal static double Loss(double change)
    {
        if (Math.Abs(change) > 0.1)
            return change - double.LogP1(change);

        // The two numbers nearly cancel, and a large count magnifies their rounding. Add the series of the difference instead.
        // Its terms after the twentieth are too small to change the sum.
        var term = change * change;
        var loss = term / 2;
        for (var k = 3; k <= 20; k++)
        {
            term *= -change;
            loss += term / k;
        }

        return loss;
    }
}
