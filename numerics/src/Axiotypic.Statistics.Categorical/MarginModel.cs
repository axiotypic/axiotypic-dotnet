// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The size of the log-linear model that a set of margins determines.</summary>
internal sealed class MarginModel
{
    private readonly MarginProblem _problem;
    private readonly TableAxis[] _axes;
    private readonly uint[] _sets;
    private readonly bool _isComplete;
    private readonly double _signedTerms;
    private readonly int _largestMargin;

    /// <summary>Counts the terms of the model: every subset of the axes of a margin.</summary>
    /// <remarks>
    /// The possible cells can be every combination of some levels, such as a table without one column. The model is then that
    /// of a complete table with only those levels, so the other levels count for nothing here.
    /// </remarks>
    internal MarginModel(MarginProblem problem)
    {
        _problem = problem;
        // An axis with one level adds nothing. The others have at least two, so an array of cells has fewer than 31 of them.
        _axes = [.. problem.Axes.Where(axis => axis.LevelCount > 1)];
        _sets = MarginEquations.AxisSets(problem);
        var levels = problem.PossibleCells == problem.Support.Length ? null : CountPossibleLevels();
        _isComplete = levels is null || (problem.PossibleCells > 0
            && levels.Aggregate(1L, (cells, count) => cells * count) == problem.PossibleCells);
        if (!_isComplete)
            levels = null;
        var terms = new HashSet<uint>();
        for (var i = 0; i < _sets.Length; i++)
        {
            var axes = _sets[i];
            var size = problem.Margins[i].Counts.Length;
            if (levels is not null)
            {
                size = 1;
                for (var j = 0; j < levels.Length; j++)
                {
                    if ((axes & (1u << j)) == 0)
                        continue;

                    size *= levels[j];
                    if (levels[j] == 1)
                        axes &= ~(1u << j);
                }
            }

            _largestMargin = Math.Max(_largestMargin, size);

            // A margin has at least as many totals as subsets, so this takes no longer than reading it.
            for (var term = axes; ; term = (term - 1) & axes)
            {
                terms.Add(term);
                if (term == 0)
                    break;
            }
        }

        foreach (var term in terms)
        {
            var width = 1;
            for (var i = 0; i < _axes.Length; i++)
            {
                if ((term & (1u << i)) != 0)
                    width *= (levels?[i] ?? _axes[i].LevelCount) - 1;
            }

            ColumnCount += width;
            _signedTerms += Math.ScaleB(1, BitOperations.PopCount(term));
        }
    }

    /// <summary>Gets the number of design columns. It is the rank if the possible cells are every combination of some levels.
    /// </summary>
    internal int ColumnCount { get; }

    /// <summary>Estimates the bytes of the buffers for a fit, or null if a required array cannot be indexed.</summary>
    internal long? EstimateBytes()
    {
        Int128 cells = _problem.Support.Length, rows = _problem.PossibleCells, totals = 0;
        // Storage includes the totals of omitted levels, even when the rank calculation can ignore them.
        var largest = 0;
        foreach (var margin in _problem.Margins)
        {
            totals += margin.Counts.Length;
            largest = Math.Max(largest, margin.Counts.Length);
        }

        // Each margin has its log targets. The largest sets the space for peaks and two-double sums.
        var bytes = (sizeof(double) * ((2 * rows) + cells + totals + (3L * largest)))
            + (sizeof(int) * (rows * (1L + _sets.Length) + _sets.Length)) + rows + (2 * totals);
        if (_isComplete && _problem.NeedsOffsetReduction)
        {
            // A finite double has at most 2,098 bits in units of double.Epsilon. Each subtraction can
            // add one bit per margin. Count the integer, its digits in 64-bit words and the first indices.
            var words = (2098L + _sets.Length + 63) / 64;
            bytes += rows * (16 + sizeof(long) * words) + (long)sizeof(int) * largest;
        }
        if (_isComplete || rows == 0)
            return bytes <= long.MaxValue ? (long)bytes : null;

        // The rank calculation and the exact check of dependent totals never hold their buffers at the same time.
        var design = TableWorkspace.Estimate(_problem.Support.Length, _problem.PossibleCells, ColumnCount, _axes.Length);
        if (design is null)
            return null;
        bytes += Math.Max(design.Value, SupportWorkspace.Estimate(_problem, _sets, ColumnCount));
        return bytes <= long.MaxValue ? (long)bytes : null;
    }

    // Pairwise agreement covers all dependencies on a complete table. If removing cells lowered the rank, it can
    // force further equalities. Check those exactly, even when a discrepancy of one fits the sweep tolerance.
    internal bool HasConsistentTotals(int[] cells, int rank, CancellationToken cancellationToken)
    {
        if (rank == ColumnCount)
            return true;
        var equations = MarginEquations.FromMargins(_problem, cells, _sets, cancellationToken);
        return IntegerSimplex.HasConsistentTotals(equations.Problem, rank, cancellationToken);
    }

    /// <summary>Finds the number of independent parameters.</summary>
    internal int FindRank(CancellationToken cancellationToken) =>
        _isComplete ? ColumnCount : FindBasis(cancellationToken).ColumnRank.Rank;

    /// <summary>Finds the rank and how strongly an error in a margin can change a cell.</summary>
    /// <returns>
    /// The rank and a factor for consistent totals. If no total has an absolute error above e, then a change of at most
    /// the factor times e in each cell can remove every error. If the fit needs a design matrix, it also supplies its
    /// independent columns for reducing large offsets.
    /// </returns>
    internal (int Rank, double Correction, DesignMatrix? Basis) Solve(CancellationToken cancellationToken)
    {
        if (_isComplete)
        {
            // Let z be a table with the errors as its margins. Its projection on the model has the same margins. In a complete
            // table of N cells the projection is a sum over the terms T and the subsets U of T, with alternating signs, of the
            // average of z over the cells that share the levels of U. That average is a sum of at most M errors divided by N,
            // where M is the size of the largest margin. Count only the levels that have a possible cell in N and M.
            return (ColumnCount, _signedTerms * _largestMargin / _problem.PossibleCells, null);
        }

        var basis = FindBasis(cancellationToken);

        // For independent columns X and errors r in the products of X with the counts, the smallest change is X (XᵀX)⁻¹ r. No
        // cell of it exceeds its length, which is at most the length of r divided by the smallest singular value of X. With
        // treatment coding each product is one total of the model, and so a sum of at most M given ones.
        var (rows, rank) = (basis.Matrix.RowCount, basis.Matrix.ColumnCount);
        var values = new double[rows * rank];
        for (var row = 0; row < rows; row++)
            basis.Matrix.RowSpan(row).CopyTo(values.AsSpan(row * rank));
        var singular = SvdFactorization.ComputeSingularValues(new ReadOnlyTensorSpan<double>(values, [rows, rank]));
        cancellationToken.ThrowIfCancellationRequested();
        return (rank, Math.Sqrt(rank) * _largestMargin / TensorPrimitives.Min<double>(singular), basis.Matrix);
    }

    // Counts the levels of each axis that have a possible cell.
    private int[] CountPossibleLevels()
    {
        var seen = _axes.Select(axis => new bool[axis.LevelCount]).ToArray();
        for (var cell = 0; cell < _problem.Support.Length; cell++)
        {
            if (!_problem.Support[cell])
                continue;

            var rest = cell;
            for (var i = seen.Length - 1; i >= 0; i--)
            {
                (rest, var level) = Math.DivRem(rest, seen[i].Length);
                seen[i][level] = true;
            }
        }

        return [.. seen.Select(levels => levels.Count(isPossible => isPossible))];
    }

    private TableBasis FindBasis(CancellationToken cancellationToken)
    {
        // Every term of the model is a term of this specification. It needs a table, but no counts.
        var support = new bool[_problem.Support.Length];
        for (var cell = 0; cell < support.Length; cell++)
            support[cell] = _problem.Support[cell];
        var table = CountTable.Create(_axes, new long[support.Length], CellMask.Create(support, support.Length), support.Length);
        var generators = _problem.Margins.Select(margin => margin.Axes.Where(axis => axis.LevelCount > 1).ToArray())
            .Where(axes => axes.Length > 0).Select(axes => Generator.Of(axes)).ToArray();
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(generators), SamplingPlan.Poisson,
            maxTerms: Array.MaxLength, maxColumns: Array.MaxLength);
        var basis = new TableBasis(spec.Compile(), DesignRank.DefaultTolerance, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return basis;
    }
}
