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
            var column = basis.GetColumn(j);
            double difference = 0, size = 0;
            for (var row = 0; row < column.Length; row++)
            {
                var cell = basis.Design.RowToCell[row];
                var count = basis.Design.Counts[row];
                difference += column[row] * (means[cell] - count);
                size += Math.Abs(column[row]) * count;
            }

            absolute = Math.Max(absolute, Math.Abs(difference));
            scaled = Math.Max(scaled, Math.Abs(difference) / Math.Max(1, size));
        }

        return (absolute, scaled);
    }

    // A restricted fit keeps the sum of the counts times each of its columns, and the totals that the sampling plan fixes.
    internal static (double Absolute, double Scaled) Errors(TableSample sample, DesignMatrix columns, double[] means,
        CancellationToken token)
    {
        var differences = new double[columns.ColumnCount];
        var sizes = new double[columns.ColumnCount];
        var totals = new double[sample.FixedTotals.Length];
        for (var row = 0; row < columns.RowCount; row++)
        {
            token.ThrowIfCancellationRequested();
            var cell = sample.ActiveCells[row];
            var count = sample.Table.Counts[cell];
            var values = columns.RowSpan(row);
            for (var j = 0; j < values.Length; j++)
            {
                differences[j] += values[j] * (means[cell] - count);
                sizes[j] += Math.Abs(values[j]) * count;
            }

            if (totals.Length > 0)
                totals[sample.StratumByCell[cell]] += means[cell] - count;
        }

        double absolute = 0, scaled = 0;
        for (var j = 0; j < sizes.Length; j++)
            Include(differences[j], sizes[j]);
        for (var i = 0; i < totals.Length; i++)
            Include(totals[i], sample.FixedTotals[i]);

        return (absolute, scaled);

        void Include(double difference, double size)
        {
            absolute = Math.Max(absolute, Math.Abs(difference));
            scaled = Math.Max(scaled, Math.Abs(difference) / Math.Max(1, size));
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
            var change = (sums[i] - count) / count;
            var loss = Math.Abs(change) < 1e-5
                ? change * change * (0.5 - change / 3 + change * change / 4)
                : change - double.LogP1(change);
            joint += 0.5 * Math.Log(2 * Math.PI * count) + 1.0 / (12.0 * count) + count * loss;
        }

        return joint;
    }
}
