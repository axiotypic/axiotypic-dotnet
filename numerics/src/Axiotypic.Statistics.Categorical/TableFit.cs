// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A finite maximum on the original table, with the chosen sampling experiment and Poisson diagnostics.</summary>
public sealed class TableFit
{
    private readonly double[] _means;
    private readonly double[] _pearson;
    private readonly double[] _deviance;

    internal TableFit(TableBasis basis, LogLinearOptions options, long bytes, PoissonFit poisson, FitRecord record,
        int fixedRank)
    {
        Basis = basis;
        Options = options;
        EstimatedWorkspaceBytes = bytes;
        Poisson = poisson;
        Record = record;
        ParameterCount = Rank - fixedRank;
        _means = new double[Spec.Table.Counts.Length];
        _pearson = new double[_means.Length];
        _deviance = new double[_means.Length];
        Array.Fill(_pearson, double.NaN);
        Array.Fill(_deviance, double.NaN);
    }

    /// <summary>Gets the full experiment, including original axes, support, offsets and fixed totals.</summary>
    public LogLinearSpec Spec => Basis.Design.Spec;

    /// <summary>Gets the recipes, independent design, aliases and rank tolerance.</summary>
    public TableBasis Basis { get; }

    /// <summary>Gets the requested controls.</summary>
    public LogLinearOptions Options { get; }

    /// <summary>Gets the estimated simultaneous buffer size used for admission, in bytes.</summary>
    public long EstimatedWorkspaceBytes { get; }

    /// <summary>Gets the recorded solver status, stopping rule, effective tolerance and iterations.</summary>
    public FitRecord Record { get; }

    /// <summary>Gets the independent Poisson fit in active row order. Its covariance is unconditional.</summary>
    public PoissonFit Poisson { get; }

    /// <summary>Gets the independent design width, including nuisance parameters for fixed totals.</summary>
    public int Rank => Poisson.Rank;

    /// <summary>Gets the rank less the number of positive fixed totals.</summary>
    public int ParameterCount { get; }

    /// <summary>Gets the number of active cells less the design rank.</summary>
    public int DegreesOfFreedom => Poisson.DegreesOfFreedom;

    /// <summary>Gets the residual deviance on the active cells.</summary>
    public double Deviance => Poisson.Deviance;

    /// <summary>Gets the sum of squared Pearson residuals on the active cells.</summary>
    public double Pearson { get; private set; }

    /// <summary>Gets the log likelihood with the normalizing constants of the declared sampling experiment.</summary>
    public double LogLikelihood { get; private set; }

    /// <summary>Gets the fitted counts in full table order, zero outside active cells.</summary>
    public ReadOnlySpan<double> FittedCounts => _means;

    /// <summary>Gets Pearson residuals in full order, undefined (NaN) outside active cells.</summary>
    public ReadOnlySpan<double> PearsonResiduals => _pearson;

    /// <summary>Gets signed deviance residuals in full order, undefined (NaN) outside active cells.</summary>
    public ReadOnlySpan<double> DevianceResiduals => _deviance;

    /// <summary>Gets the largest absolute fitted minus observed margin difference, including the grand total.</summary>
    public double MaximumMarginError { get; private set; }

    /// <summary>Gets the largest absolute margin difference divided by the larger of one and its observed total.</summary>
    public double MaximumScaledMarginError { get; private set; }

    internal TableFitResult.Failure? CheckSolution(CancellationToken token)
    {
        var cells = Basis.Design.RowToCell;
        for (var row = 0; row < cells.Length; row++)
        {
            token.ThrowIfCancellationRequested();
            var cell = cells[row];
            _means[cell] = Poisson.FittedValues[row];
            _pearson[cell] = Poisson.PearsonResiduals[row];
            _deviance[cell] = Poisson.DevianceResiduals[row];
            Pearson += _pearson[cell] * _pearson[cell];
            if (!(_means[cell] > 0) || !double.IsFinite(_means[cell]) || !double.IsFinite(Pearson)
                || !double.IsFinite(_deviance[cell]))
                return Invalid(cell);
        }

        (MaximumMarginError, MaximumScaledMarginError) = TableMargins.Errors(Spec, _means, token);
        LogLikelihood = TableMargins.LogLikelihood(Spec.Sample, _means, Poisson.LogLikelihood, token);
        if (!double.IsFinite(Deviance) || !double.IsFinite(LogLikelihood) || !double.IsFinite(MaximumScaledMarginError)
            || MaximumScaledMarginError > Math.Max(1e-9, double.ExpM1(Options.Counts.Tolerance)))
            return Invalid(null);

        return null;

        TableFitResult.Failure Invalid(int? cell) => new(TableFitError.InvalidSolution, Spec, Options,
            EstimatedWorkspaceBytes, Basis, Record, cell: cell, marginError: cell is null ? MaximumScaledMarginError : null);
    }

    /// <summary>Normalizes across the specified table axis in full cell order. A zero-total profile gives NaN.</summary>
    /// <remarks>Use the axis object from the fitted table. This operation does not change the sampling plan.</remarks>
    public double[] ConditionalProbabilities(TableAxis axis) => Probabilities(axis, null);

    /// <summary>Gets the probability of one event key in the order of the complementary axes.</summary>
    public double[] ConditionalProbabilities<T>(TableAxis axis, T eventKey) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(eventKey);
        var level = axis.Levels<T>().IndexOf(eventKey);
        if (level < 0)
            throw new ArgumentException("The event is not a level of the selected axis.", nameof(eventKey));

        return Probabilities(axis, level);
    }

    private double[] Probabilities(TableAxis axis, int? level)
    {
        ArgumentNullException.ThrowIfNull(axis);
        var axes = Spec.Table.Axes;
        var stride = 1;
        var index = axes.Count - 1;
        while (index >= 0 && axes[index] != axis)
            stride *= axes[index--].LevelCount;
        if (index < 0)
            throw new ArgumentException("Use an axis of the fitted table.", nameof(axis));

        var size = axis.LevelCount;
        var output = new double[level is null ? _means.Length : _means.Length / size];
        for (var profile = 0; profile < _means.Length / size; profile++)
        {
            var first = (profile / stride * size * stride) + profile % stride;
            var sum = 0.0;
            for (var k = 0; k < size; k++)
                sum += _means[first + k * stride];

            if (level is int selected)
                output[profile] = _means[first + selected * stride] / sum;
            else
            {
                for (var k = 0; k < size; k++)
                    output[first + k * stride] = _means[first + k * stride] / sum;
            }
        }

        return output;
    }
}
