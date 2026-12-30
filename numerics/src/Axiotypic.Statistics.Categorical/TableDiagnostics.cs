// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Cell diagnostics and influence for a log-linear model (Christensen, §§6.7 and 10.7).</summary>
/// <remarks>https://doi.org/10.1007/978-3-031-69038-9. Poisson diagnostics describe the working fit even
/// when a total is fixed. Only the fitted count standard error removes variation of those totals.</remarks>
public sealed class TableDiagnostics
{
    private readonly TableFit _fit;

    private TableDiagnostics(TableFit fit, ExtendedTableFit? extended, CancellationToken token)
    {
        _fit = fit;
        Spec = extended?.Spec ?? fit.Spec;
        var inference = extended is null ? SamplingInference.From(fit, token) : null;
        var series = ImmutableArray.CreateBuilder<CellDiagnostic>(Spec.Table.Counts.Length);
        for (var cell = 0; cell < Spec.Table.Counts.Length; cell++)
        {
            token.ThrowIfCancellationRequested();
            var row = fit.Basis.Design.CellToRow[cell];
            if (row < 0)
            {
                var reason = !Spec.Table.Support[cell] ? "Structural zero."
                    : extended?.Support.Cells[cell] == CellSupport.ForcedZero ? "Forced zero." : "Empty fixed profile.";
                series.Add(new(cell, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, reason));
                continue;
            }

            var h = fit.Poisson.Leverage[row];
            var unavailable = extended is not null ? "Boundary fit."
                : fit.DegreesOfFreedom == 0 ? "Saturated fit."
                : !(1 - h > 1e-12) ? "Unit leverage." : null;
            var adjusted = unavailable is null ? fit.PearsonResiduals[cell] / Math.Sqrt(1 - h) : double.NaN;
            var cook = adjusted * adjusted * h / (fit.Rank * (1 - h));
            var se = inference?.CountStandardError(row) ?? double.NaN;
            series.Add(new(cell, fit.PearsonResiduals[cell], fit.DevianceResiduals[cell], h, adjusted, se, cook, unavailable));
        }

        Series = series.MoveToImmutable();
    }

    /// <summary>Gets the original specification, including the full cell map and sampling plan.</summary>
    public LogLinearSpec Spec { get; }

    /// <summary>Gets diagnostics in full table order, including excluded rows.</summary>
    public IReadOnlyList<CellDiagnostic> Series { get; }

    /// <summary>Computes residuals, leverage, conditional uncertainty and one-step Poisson Cook distances.</summary>
    public static TableDiagnostics From(TableFit fit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return new TableDiagnostics(fit, null, cancellationToken);
    }

    /// <summary>Reports face residuals and marks forced zeros without providing ordinary influence or inference.</summary>
    public static TableDiagnostics FromExtended(ExtendedTableFit fit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return new TableDiagnostics(fit.Face, fit, cancellationToken);
    }

    /// <summary>Linearizes deletion of one row from the working Poisson score, also for conditional fits.</summary>
    /// <remarks>This does not change the observed counts or the declared support. Restricted fits cannot be refitted here.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the table.</exception>
    public CellChange OneStep(int cell)
    {
        if (Check(cell) is { } reason)
            return Decline(reason);

        var row = _fit.Basis.Design.CellToRow[cell];
        var change = new double[_fit.Rank];
        var factor = (_fit.FittedCounts[cell] - Spec.Table.Counts[cell]) / (1 - Series[cell].Leverage);
        var covariance = _fit.Poisson.Covariance;
        for (var j = 0; j < change.Length; j++)
        {
            for (var k = 0; k < change.Length; k++)
                change[j] += covariance[j, k] * _fit.Columns[row, k] * factor;
        }

        return Changes(change, true, 0, cell, null);
    }

    /// <summary>Omits one Poisson observation and predicts at the omitted position. Declines fixed totals because
    /// removing an observation would change the conditioning experiment.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the table.</exception>
    public CellChange DeleteCell(int cell, CancellationToken cancellationToken = default) =>
        Refit(cell, false, cancellationToken);

    /// <summary>Fits an additional column for just this cell, keeping all rows, offsets and sampling margins.
    /// The one-degree-of-freedom test is for a prespecified cell. A zero count needs a boundary estimate.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the table.</exception>
    public CellChange CellOutlier(int cell, CancellationToken cancellationToken = default) =>
        Refit(cell, true, cancellationToken);

    private string? Check(int cell)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cell);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(cell, Series.Count);
        return Series[cell].Ineligibility ?? (_fit.Restriction is null ? null : "Refitting a restricted model is unsupported.");
    }

    private CellChange Decline(string reason) => new(_fit, reason, [], []);

    private CellChange Refit(int cell, bool indicator, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Check(cell) is { } reason)
            return Decline(reason);
        if (!indicator && Spec.Sample.Kind != SamplingKind.Poisson)
            return Decline("Deletion would change a fixed total.");
        if (indicator && Spec.Table.Counts[cell] == 0)
            return Decline("The indicator would have a divergent coefficient.");

        var rows = _fit.Columns.RowCount - (indicator ? 0 : 1);
        var width = _fit.Rank + (indicator ? 1 : 0);
        var bytes = TableWorkspace.Estimate(Series.Count, rows, width, Spec.Table.Axes.Count);
        if (bytes is null || bytes > _fit.Options.MaxWorkspaceBytes)
            return Decline($"The refit exceeds the workspace limit of {_fit.Options.MaxWorkspaceBytes} bytes.");

        var counts = new long[rows];
        var offsets = new double[rows];
        var builder = new DesignMatrixBuilder(rows);
        var column = new double[rows];
        for (var j = 0; j < width; j++)
        {
            token.ThrowIfCancellationRequested();
            var index = 0;
            foreach (var position in Spec.Sample.ActiveCells)
            {
                if (!indicator && position == cell)
                    continue;
                var row = _fit.Basis.Design.CellToRow[position];
                if (j == 0)
                {
                    counts[index] = Spec.Table.Counts[position];
                    offsets[index] = Spec.Offset?.Values[position] ?? 0;
                }

                column[index++] = j < _fit.Rank ? _fit.Columns[row, j] : position == cell ? 1 : 0;
            }

            builder.Continuous<double>($"column{j}", column);
        }

        var design = builder.Build();
        var model = new RegressionSpec(design, Response.Poisson<long>(counts), Link.Log, Offset.Fixed(offsets));
        var recorded = GeneralizedLinearModel.FitPoisson(model, _fit.Options.Counts, token);
        if (recorded.Result.Value is not PoissonFit fit || fit.Rank != width)
            return Decline("The refit is nonregular, unidentified or did not converge.");

        var changes = new double[_fit.Rank];
        for (var j = 0; j < changes.Length; j++)
            changes[j] = fit.Coefficients[j] - _fit.Poisson.Coefficients[j];
        ChiSquaredTestResult? test = null;
        if (indicator)
        {
            var statistic = _fit.Deviance - fit.Deviance;
            if (statistic < -1e-10 * Math.Max(1, _fit.Deviance))
                return Decline("The indicator fit failed the likelihood check.");
            statistic = Math.Max(0, statistic);
            test = new ChiSquaredTestResult
            {
                Statistic = statistic,
                DegreesOfFreedom = 1,
                PValue = new ChiSquaredDistribution(1).UpperProbability(statistic),
                SmallestExpectedCount = _fit.Poisson.FittedValues.ToArray().Min()
            };
        }

        return Changes(changes, false, indicator ? fit.Coefficients[_fit.Rank] : 0, cell, test);
    }

    private CellChange Changes(double[] change, bool linear, double indicator, int cell, ChiSquaredTestResult? test)
    {
        var means = new double[Series.Count];
        foreach (var position in Spec.Sample.ActiveCells)
        {
            var delta = position == cell ? indicator : 0;
            var row = _fit.Basis.Design.CellToRow[position];
            for (var j = 0; j < change.Length; j++)
                delta += _fit.Columns[row, j] * change[j];
            means[position] = _fit.FittedCounts[position] * (linear ? delta : double.ExpM1(delta));
            if (!double.IsFinite(means[position]))
                return Decline("A change is outside the numerical range.");
        }

        return new CellChange(_fit, null, change, means, test);
    }
}
