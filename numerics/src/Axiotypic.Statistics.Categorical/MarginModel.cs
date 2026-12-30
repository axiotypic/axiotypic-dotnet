// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The size of the log-linear model that a set of margins determines.</summary>
internal sealed class MarginModel
{
    private readonly MarginProblem _problem;
    private readonly TableAxis[] _axes;
    private readonly double _signedTerms;
    private readonly int _largestMargin;

    /// <summary>Counts the terms of the model: every subset of the axes of a margin.</summary>
    internal MarginModel(MarginProblem problem)
    {
        _problem = problem;
        // An axis with one level adds nothing. The others have at least two, so an array of cells has fewer than 31 of them.
        _axes = [.. problem.Axes.Where(axis => axis.LevelCount > 1)];
        var terms = new HashSet<uint>();
        foreach (var margin in problem.Margins)
        {
            _largestMargin = Math.Max(_largestMargin, margin.Counts.Length);
            uint axes = 0;
            for (var i = 0; i < _axes.Length; i++)
            {
                if (margin.Axes.Any(axis => axis.Name == _axes[i].Name))
                    axes |= 1u << i;
            }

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
                    width *= _axes[i].LevelCount - 1;
            }

            ColumnCount += width;
            _signedTerms += Math.ScaleB(1, BitOperations.PopCount(term));
        }
    }

    /// <summary>Gets the number of design columns, which is the rank if every cell is possible.</summary>
    internal int ColumnCount { get; }

    private bool IsComplete => _problem.PossibleCells == _problem.Support.Length;

    /// <summary>Estimates the bytes of the buffers for a fit, or null if a required array cannot be indexed.</summary>
    internal long? EstimateBytes()
    {
        long cells = _problem.Support.Length, rows = _problem.PossibleCells, totals = 0;
        foreach (var margin in _problem.Margins)
            totals += margin.Counts.Length;

        // The logs, the counts, the restored table and three values for each total. Then the indices of the possible cells and
        // of their totals, and flags for the checks.
        var bytes = (sizeof(double) * ((2 * rows) + cells + (3 * totals))) + (sizeof(int) * rows * (1L + _problem.Margins.Count))
            + rows + (2 * totals);
        if (IsComplete || rows == 0)
            return bytes;

        return bytes + TableWorkspace.Estimate(_problem.Support.Length, _problem.PossibleCells, ColumnCount, _axes.Length);
    }

    /// <summary>Finds the number of independent parameters.</summary>
    internal int FindRank(CancellationToken cancellationToken) =>
        IsComplete ? ColumnCount : FindBasis(cancellationToken).ColumnRank.Rank;

    /// <summary>Finds the rank and how strongly an error in a margin can change a cell.</summary>
    /// <returns>
    /// The rank, and a factor. If no total has an absolute error above e, then changing each cell by at most the factor times e
    /// can remove every error.
    /// </returns>
    internal (int Rank, double Correction) Solve(CancellationToken cancellationToken)
    {
        if (IsComplete)
        {
            // Let z be a table with the errors as its margins. Its projection on the model has the same margins. In a complete
            // table of N cells the projection is a sum over the terms T and the subsets U of T, with alternating signs, of the
            // average of z over the cells that share the levels of U. That average is a sum of at most M errors divided by N,
            // where M is the size of the largest margin.
            return (ColumnCount, _signedTerms * _largestMargin / _problem.Support.Length);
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
        return (rank, Math.Sqrt(rank) * _largestMargin / TensorPrimitives.Min<double>(singular));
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
