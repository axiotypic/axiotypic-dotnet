// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

internal static class TableMargins
{
    // Compare actual margin levels, not coded scores. Include reference levels and lower margins.
    internal static (double Absolute, double Scaled) Errors(LogLinearSpec spec, double[] means, CancellationToken token)
    {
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

        return (absolute, scaled);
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
