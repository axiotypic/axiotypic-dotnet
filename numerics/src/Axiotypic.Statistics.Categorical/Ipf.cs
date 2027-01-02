// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits a log-linear model from its margins by iterative proportional fitting.</summary>
/// <remarks>
/// <para>
/// Each step multiplies the fitted counts that belong to a total by one factor, so that they add up to it. A later step
/// can disturb earlier totals. A sweep takes every margin once. The fitted counts match those from <see cref="LogLinear"/>
/// for any table with these margins, support and offset, up to the accuracy of the fits.
/// </para>
/// <para>
/// A finite fit exists only if a table of positive numbers has the given margins. See
/// <see href="https://doi.org/10.1214/12-AOS986">Fienberg and Rinaldo (2012)</see>. If there is no such table, the steps can
/// still bring the margins close to the given ones, while a count goes slowly to zero. <see cref="Fit(MarginProblem)"/> does not
/// accept that as a fit. With <see cref="BoundaryHandling.Extend"/> the fit first proves which cells must be zero, leaves them
/// out, and fits the others.
/// </para>
/// </remarks>
public static class Ipf
{
    /// <summary>Fits the model with the default controls.</summary>
    /// <param name="problem">The margins, with the support and offset of the full table.</param>
    /// <returns>The fitted counts, or the reason why there are none.</returns>
    public static MarginFitResult Fit(MarginProblem problem) => Fit(problem, new IpfOptions());

    /// <summary>Fits the model, and checks every margin after each complete sweep.</summary>
    /// <param name="problem">The margins, with the support and offset of the full table.</param>
    /// <param name="options">The limits on the sweeps, the error and the memory, and what to do with a forced zero.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <returns>The fitted counts, or the reason why there are none. A fit that reaches its last sweep keeps the errors of all
    /// sweeps, but no counts.</returns>
    /// <remarks>
    /// The fit checks whether margins agree on shared totals and whether every positive total has a possible cell.
    /// If impossible cells make more totals depend on one another, the fit checks those equalities in whole numbers
    /// before accepting a result. A conflict at that stage gives <see cref="MarginFitError.NotConverged"/>.
    /// With <see cref="BoundaryHandling.Extend"/>, the search for forced zeros can prove that the margins contradict
    /// one another before fitting starts. The result then gives <see cref="MarginFitError.ContradictoryMargins"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the request. No partial result is returned.</exception>
    public static MarginFitResult Fit(MarginProblem problem, IpfOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();

        var model = new MarginModel(problem);
        var bytes = model.EstimateBytes();
        if (bytes is null || bytes > options.MaxWorkspaceBytes)
            return new MarginFitResult.Failure(MarginFitError.WorkspaceLimit, problem, options, bytes);
        if (FindConflict(problem, cancellationToken) is { } conflict)
            return new MarginFitResult.Failure(MarginFitError.IncompatibleMargins, problem, options, bytes, conflict);

        var cells = new int[problem.PossibleCells];
        for (int cell = 0, row = 0; row < cells.Length; cell++)
        {
            if (problem.Support[cell])
                cells[row++] = cell;
        }

        var slices = new int[problem.Margins.Count][];
        var extend = options.BoundaryHandling == BoundaryHandling.Extend;
        if (FindUnusableTotal(problem, cells, slices, cancellationToken) is { } total
            && !(extend && total.Error == MarginFitError.EmptySlice))
        {
            return new MarginFitResult.Failure(total.Error, problem, options, bytes, margin: total.Margin, cell: total.Cell);
        }

        if (cells.Length == 0)
            return new MarginFitResult.Failure(MarginFitError.EmptySupport, problem, options, bytes);

        SupportResult.Found? found = null;
        if (extend)
        {
            var support = SupportAnalysis.Find(problem, options.Support.Within(options.MaxWorkspaceBytes), cancellationToken);
            found = support as SupportResult.Found;
            if (found is null)
            {
                var error = support is SupportResult.Infeasible ? MarginFitError.ContradictoryMargins
                    : MarginFitError.SupportIndeterminate;
                return new MarginFitResult.Failure(error, problem, options, bytes, support: support);
            }

            if (!found.ForcedZeros.IsEmpty)
                return FitFace(problem, model, options, found, bytes.Value, cancellationToken);
        }

        var (means, rank, diagnostics) = Iterate(problem, model, cells, slices, options, cancellationToken);
        if (means is null)
        {
            return new MarginFitResult.Failure(MarginFitError.NotConverged, problem, options, bytes, diagnostics: diagnostics,
                support: found);
        }

        return new MarginFitResult.Regular(new MarginFit(problem, options, bytes.Value, rank, means, diagnostics));
    }

    // Leaves out the forced zeros. A table of positive numbers in the other cells has the given margins, so their fit is
    // finite.
    private static MarginFitResult FitFace(MarginProblem problem, MarginModel model, IpfOptions options,
        SupportResult.Found support, long bytes, CancellationToken cancellationToken)
    {
        int[] cells = [.. Enumerable.Range(0, support.Cells.Length).Where(cell => support.Cells[cell] == CellSupport.Supported)];
        if (cells.Length == 0)
            return new MarginFitResult.Failure(MarginFitError.EmptySupport, problem, options, bytes, support: support);

        var face = MarginProblem.Create([.. problem.Axes], [.. problem.Margins],
            TableModels.Exclude(problem.Support, support.ForcedZeros), problem.Offset, problem.Support.Length);
        var faceModel = new MarginModel(face);
        var total = bytes + faceModel.EstimateBytes();
        if (total is null || total > options.MaxWorkspaceBytes)
            return new MarginFitResult.Failure(MarginFitError.WorkspaceLimit, problem, options, total, support: support);

        var slices = new int[face.Margins.Count][];
        if (FindUnusableTotal(face, cells, slices, cancellationToken) is not null)
            throw new InvalidOperationException("The supported cells do not have the given margins.");

        var nominalRank = model.FindRank(cancellationToken);
        var (means, rank, diagnostics) = Iterate(face, faceModel, cells, slices, options, cancellationToken);
        if (means is null)
        {
            return new MarginFitResult.Failure(MarginFitError.NotConverged, problem, options, total, diagnostics: diagnostics,
                support: support);
        }

        return new MarginFitResult.Extended(new ExtendedMarginFit(problem, options, support, total.Value, nominalRank, rank,
            means, diagnostics));
    }

    // Sweeps until every margin is close and no cell is close to zero. The means are null if that did not happen in time.
    private static (double[]? Means, int Rank, SweepDiagnostics Diagnostics) Iterate(MarginProblem problem, MarginModel model,
        int[] cells, int[][] slices, IpfOptions options, CancellationToken cancellationToken)
    {
        var (rank, correction, basis) = model.Solve(cancellationToken);
        var cycle = new MarginCycle(problem, cells, slices, basis, cancellationToken);
        // At convergence each partial residual is at most twice the grand total in magnitude. The low
        // part and the rounding error of the high part are each within a few units of 2^-53 of that
        // total. Allow 64 times 2^-106 per addition to decide when to check for lost low parts.
        var allowance = Math.ScaleB(cells.Length * (double)problem.Margins[0].Total, -100);
        var history = new List<double>();
        while (true)
        {
            cycle.Sweep(cancellationToken);
            var check = cycle.Check(cancellationToken);
            history.Add(check.Scaled);
            var change = correction * check.Absolute;
            var converged = check.Scaled <= options.Tolerance && check.Smallest > change;
            if (converged && check.Smallest <= correction * (check.Absolute + allowance))
            {
                change = correction * cycle.ErrorBound(cancellationToken);
                converged = check.Smallest > change;
            }
            if (!converged && history.Count < options.MaxSweeps && double.IsFinite(check.Scaled))
                continue;

            if (converged && !model.HasConsistentTotals(cells, rank, cancellationToken))
            {
                converged = false;
                change = double.PositiveInfinity;
            }

            var diagnostics = new SweepDiagnostics([.. history], check, change);
            cancellationToken.ThrowIfCancellationRequested();
            if (!converged)
                return (null, rank, diagnostics);

            var means = new double[problem.Support.Length];
            for (var i = 0; i < cells.Length; i++)
                means[cells[i]] = cycle.Means[i];
            return (means, rank, diagnostics);
        }
    }

    // Two margins determine the same totals for the axes that they share, or the same grand total if they share none.
    private static MarginConflict? FindConflict(MarginProblem problem, CancellationToken cancellationToken)
    {
        for (var second = 1; second < problem.Margins.Count; second++)
        {
            for (var first = 0; first < second; first++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (left, right) = (problem.Margins[first], problem.Margins[second]);
                var shared = problem.Axes.Where(axis => Has(left, axis) && Has(right, axis)).ToImmutableArray();
                var (expected, actual) = (left.Margin([.. shared]), right.Margin([.. shared]));
                var length = expected.AsSpan().CommonPrefixLength(actual);
                if (length == expected.Length)
                    continue;

                var levels = new int[shared.Length];
                var rest = length;
                for (var i = levels.Length - 1; i >= 0; i--)
                    (rest, levels[i]) = Math.DivRem(rest, shared[i].LevelCount);
                return new MarginConflict(first, second, shared, ImmutableArray.Create(levels), expected[length], actual[length]);
            }
        }

        return null;

        static bool Has(CountTable margin, TableAxis axis) => margin.Axes.Any(other => other.Name == axis.Name);
    }

    // Finds a positive total that no cell can supply, or else a total of zero with possible cells. Fills in the total that each
    // possible cell belongs to.
    private static (MarginFitError Error, int Margin, int Cell)? FindUnusableTotal(MarginProblem problem, int[] cells,
        int[][] slices, CancellationToken cancellationToken)
    {
        // On a complete table every total has cells. If all totals are positive, none can exclude a cell.
        var complete = cells.Length == problem.Support.Length;
        var isZero = complete && !problem.Margins.Any(margin => margin.Counts.Contains(0L)) ? null : new bool[cells.Length];
        for (var margin = 0; margin < slices.Length; margin++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var totals = problem.Margins[margin].Counts;
            var positions = slices[margin] = new int[cells.Length];
            var width = problem.RowLength(margin);
            if (width > 1)
            {
                for (var j = 0; j < totals.Length; j++)
                    positions.AsSpan(j * width, width).Fill(j);
            }
            else
            {
                for (var i = 0; i < cells.Length; i++)
                    positions[i] = problem.Locate(margin, cells[i]);
            }

            if (isZero is not null)
            {
                for (var i = 0; i < cells.Length; i++)
                    isZero[i] |= totals[positions[i]] == 0;
            }
        }

        if (isZero is null)
            return null;

        (MarginFitError, int, int)? empty = null;
        for (var margin = 0; margin < slices.Length; margin++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var totals = problem.Margins[margin].Counts;
            var hasCell = new bool[totals.Length];
            var hasPositive = new bool[totals.Length];
            for (var i = 0; i < cells.Length; i++)
            {
                hasCell[slices[margin][i]] = true;
                hasPositive[slices[margin][i]] |= !isZero[i];
            }

            for (var i = 0; i < totals.Length; i++)
            {
                if (totals[i] > 0 && !hasPositive[i])
                    return (MarginFitError.ImpossibleTotal, margin, i);
                if (totals[i] == 0 && hasCell[i])
                    empty ??= (MarginFitError.EmptySlice, margin, i);
            }
        }

        return empty;
    }
}
