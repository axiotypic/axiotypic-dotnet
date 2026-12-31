// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The product of fitted conditional distributions for an ordered sequence of response blocks.</summary>
public sealed class StageFit
{
    private readonly double[] _joint;

    private StageFit(ImmutableArray<TableFit> fits, double[] joint, TableFitResult? rejection) =>
        (Stages, _joint, Rejection) = (fits, joint, rejection);

    /// <summary>Gets the successful stages in order, including each deviance contribution.</summary>
    public IReadOnlyList<TableFit> Stages { get; }

    /// <summary>Gets the first nonregular result, or null on success.</summary>
    public TableFitResult? Rejection { get; }

    /// <summary>Gets probabilities in the last table's order, empty on failure. Fixed initial profiles receive their
    /// observed proportions.</summary>
    public ReadOnlySpan<double> JointProbabilities => _joint;

    /// <summary>Gets the joint deviance, or NaN on failure.</summary>
    public double Deviance => Rejection is null ? Stages.Sum(stage => stage.Deviance) : double.NaN;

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
        foreach (var stage in spec.Stages)
        {
            var coding = options.Coding.ForMargin(stage.Table);
            var result = LogLinear.Fit(stage, options with { Coding = coding }, cancellationToken);
            if (result is not TableFitResult.Regular regular)
                return new StageFit(fits.ToImmutable(), [], result);
            var table = stage.Table;
            var next = regular.Fit.FittedCounts.ToArray();
            if (fits.Count == 0)
            {
                var total = next.Sum();
                foreach (var cell in stage.Sample.ActiveCells)
                    next[cell] /= total;
            }
            else
            {
                var map = TableModels.MarginMap(table, fits[^1].Spec.Table.Axes);
                var totals = new double[joint.Length];
                foreach (var cell in stage.Sample.ActiveCells)
                    totals[map[cell]] += next[cell];
                foreach (var cell in stage.Sample.ActiveCells)
                    next[cell] = joint[map[cell]] * (next[cell] / totals[map[cell]]);
            }

            fits.Add(regular.Fit);
            joint = next;
        }

        return new StageFit(fits.ToImmutable(), joint, null);
    }
}
