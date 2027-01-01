// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The product of fitted conditional distributions for an ordered sequence of response blocks.</summary>
public sealed class StageFit
{
    private readonly double[] _joint;

    private StageFit(ImmutableArray<TableFit> fits, double[] joint, TableFitResult? rejection, double deviance = double.NaN) =>
        (Stages, _joint, Rejection, Deviance) = (fits, joint, rejection, deviance);

    /// <summary>Gets the successful stages in order, including each working Poisson fit.</summary>
    public IReadOnlyList<TableFit> Stages { get; }

    /// <summary>Gets the first nonregular result, or null on success. A joint probability outside the positive
    /// finite range at an active cell gives <see cref="TableFitError.InvalidSolution"/>.</summary>
    public TableFitResult? Rejection { get; }

    /// <summary>Gets probabilities in the last table's order, empty on failure. Fixed initial profiles receive their
    /// observed proportions.</summary>
    public ReadOnlySpan<double> JointProbabilities => _joint;

    /// <summary>Gets the joint deviance after conditioning on each fixed total, or NaN on failure.</summary>
    public double Deviance { get; }

    /// <summary>Gets the sum of residual degrees of freedom, or null on failure.</summary>
    public int? DegreesOfFreedom => Rejection is null ? Stages.Sum(stage => stage.DegreesOfFreedom) : null;

    /// <summary>Fits each stage and multiplies its conditional probabilities into the preceding joint distribution.</summary>
    /// <remarks>The fit controls and workspace limit apply separately to each stage. Coding choices refer to the final
    /// table and apply from the first stage that contains each axis. No causal interpretation is assumed.</remarks>
    public static StageFit Combine(RecursiveSpec spec, LogLinearOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        options ??= new();
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        options.Coding.Bind(spec.Stages[^1].Table, nameof(options));
        var fits = ImmutableArray.CreateBuilder<TableFit>();
        double[] joint = [];
        double deviance = 0;
        foreach (var stage in spec.Stages)
        {
            var coding = options.Coding.ForMargin(stage.Table);
            var result = LogLinear.Fit(stage, options with { Coding = coding }, cancellationToken);
            if (result is not TableFitResult.Regular regular)
                return new StageFit(fits.ToImmutable(), [], result);
            var table = stage.Table;
            var next = regular.Fit.FittedCounts.ToArray();
            var sample = stage.Sample;
            if (sample.FixedTotals.IsEmpty)
            {
                // Only an initial Poisson stage can leave the grand total free.
                deviance += regular.Fit.Deviance;
                var total = next.Sum();
                foreach (var cell in sample.ActiveCells)
                    next[cell] /= total;
            }
            else
            {
                // The preceding table can order its axes differently from the fixed strata.
                var previous = fits.Count == 0 ? null : TableModels.MarginMap(table, fits[^1].Spec.Table.Axes);
                var totals = new double[sample.FixedTotals.Length];
                foreach (var cell in sample.ActiveCells)
                    totals[sample.StratumByCell[cell]] += next[cell];
                foreach (var cell in sample.ActiveCells)
                {
                    var group = sample.StratumByCell[cell];
                    var observed = sample.FixedTotals[group];
                    var weight = previous is null ? (double)observed / table.Total : joint[previous[cell]];
                    var mean = next[cell];
                    var total = totals[group];
                    next[cell] = WeightedProbability(weight, mean, total);

                    // The conditional likelihood uses the observed group size even if the solver stopped early.
                    var expected = WeightedProbability(observed, mean, total);
                    var count = table.Counts[cell];
                    // Twice (expected - count + count * log(count / expected)), stable near equality.
                    deviance += count == 0 ? 2 * expected : 4 * GammaFunctions.HalfScaledDeviance(expected, count);
                }
            }

            foreach (var cell in sample.ActiveCells)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!(next[cell] > 0) || !double.IsFinite(next[cell]))
                {
                    var fit = regular.Fit;
                    var failure = new TableFitResult.Failure(TableFitError.InvalidSolution, stage, fit.Options,
                        fit.EstimatedWorkspaceBytes, fit.Basis, fit.Record, cell: cell);
                    return new StageFit(fits.ToImmutable(), [], failure);
                }
            }

            fits.Add(regular.Fit);
            joint = next;
        }

        return new StageFit(fits.ToImmutable(), joint, null, deviance);
    }

    private static double WeightedProbability(double weight, double mean, double total)
    {
        var conditional = mean / total;
        var result = weight * conditional;
        if (double.IsNormal(conditional) && double.IsNormal(result))
            return result;

        // Near zero, rounding the conditional first can change whether the weighted result rounds to zero.
        var product = new ExactProductSum();
        product.AddProduct(weight, mean);
        return product.GetSum(total);
    }
}
