// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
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

        // The inverse information is B Bᵀ. Form x B first because a change of score units
        // can make the variance in B Bᵀ overflow or round to zero.
        var row = _fit.Basis.Design.CellToRow[cell];
        var root = _fit.Poisson.State.Factor;
        var direction = new double[_fit.Rank];
        new CoefficientFactor(_fit.Poisson.Coefficients, root).GetRow(_fit.Columns.RowSpan(row), direction);
        var factor = (_fit.FittedCounts[cell] - Spec.Table.Counts[cell]) / (1 - Series[cell].Leverage);
        PinnedPrimitives.Multiply(direction, factor, direction);
        var change = new double[_fit.Rank];
        for (var j = 0; j < change.Length; j++)
            change[j] = PinnedPrimitives.Dot(root.Span.Slice(j * _fit.Rank, _fit.Rank), direction);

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
            if (IndicatorStatistic(fit, changes, cell, token) is not double statistic)
                return Decline("The indicator fit failed the likelihood check.");
            test = new ChiSquaredTestResult
            {
                Statistic = statistic,
                DegreesOfFreedom = 1,
                PValue = new ChiSquaredDistribution(1).UpperProbability(statistic),
                SmallestExpectedCount = TensorPrimitives.Min(_fit.Poisson.FittedValues)
            };
        }

        return Changes(changes, false, indicator ? fit.Coefficients[_fit.Rank] : 0, cell, test);
    }

    private double? IndicatorStatistic(PoissonFit refit, double[] changes, int cell, CancellationToken token)
    {
        // Subtraction loses at most one bit here and avoids rounding the refitted counts again.
        var difference = _fit.Deviance - refit.Deviance;
        if (refit.Deviance <= _fit.Deviance / 2)
            return difference;

        // A poorly fitted profile can make both deviances large and nearly equal. Compare
        // the fitted means instead. Compensate for small terms that follow a large one.
        var gain = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var original = _fit.Poisson;
        var selected = _fit.Basis.Design.CellToRow[cell];
        for (var row = 0; row < refit.ObservationCount; row++)
        {
            token.ThrowIfCancellationRequested();
            var mean = original.FittedValues[row];
            gain.Add(CountRow.UnitDeviance(refit.FittedValues[row], 1, mean, Math.Log(mean)));

            // Replacing y by the refitted mean m leaves (y - m) times the change in log mean.
            // These terms sum to zero at the optimum, but the solver can stop short of it.
            var delta = LogMeanChange(row, changes, row == selected ? refit.Coefficients[_fit.Rank] : 0);
            gain.Add(refit.Rows[row].Score * delta);
        }

        // As in LikelihoodRatioTest, allow for rounding in both sets of log means.
        var statistic = 2 * gain.GetSum();
        var allowance = 1e-12 * Math.Max(1, _fit.Deviance) + CountRow.GetDevianceRounding(original.Rows)
            + CountRow.GetDevianceRounding(refit.Rows);
        if (difference < -allowance || statistic < -allowance)
            return null;
        return Math.Abs(difference - statistic) <= allowance ? Math.Max(0, statistic) : null;
    }

    private double LogMeanChange(int row, double[] change, double indicator)
    {
        var delta = indicator;
        for (var j = 0; j < change.Length; j++)
            delta += _fit.Columns[row, j] * change[j];
        return delta;
    }

    private CellChange Changes(double[] change, bool linear, double indicator, int cell, ChiSquaredTestResult? test)
    {
        var means = new double[Series.Count];
        foreach (var position in Spec.Sample.ActiveCells)
        {
            var row = _fit.Basis.Design.CellToRow[position];
            var delta = LogMeanChange(row, change, position == cell ? indicator : 0);
            means[position] = _fit.FittedCounts[position] * (linear ? delta : double.ExpM1(delta));
            if (!double.IsFinite(means[position]))
                return Decline("A change is outside the numerical range.");
        }

        return new CellChange(_fit, null, change, means, test);
    }
}
