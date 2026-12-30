// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A linear hypothesis as independent equations on the coefficients of the independent columns.</summary>
internal sealed class TableRestriction
{
    // The largest part of a row that counts as rounding, as a share of the row. A row that depends on others leaves about
    // 1e-16 for each coefficient.
    private const double Rounding = 1e-10;

    private readonly NumericMatrix<double> _directions;
    private readonly int[] _exponents;
    private readonly double[] _freeLengths;

    private TableRestriction(LinearHypothesis? hypothesis, NumericMatrix<double> directions, double[] targets, int[] exponents)
    {
        (Hypothesis, _directions, Targets, _exponents) = (hypothesis, directions, targets, exponents);
        _freeLengths = new double[directions.RowCount];
        for (var j = 0; j < directions.RowCount; j++)
            _freeLengths[j] = TensorPrimitives.Norm<double>(directions.RowSpan(j)[Count..]);
    }

    internal LinearHypothesis? Hypothesis { get; }

    /// <summary>Gets the number of independent equations.</summary>
    internal int Count => Targets.Length;

    /// <summary>Gets the value that the hypothesis gives to each restricted direction.</summary>
    internal double[] Targets { get; }

    /// <summary>Finds the directions in the space of the coefficients that a hypothesis fixes, and those that it leaves free.</summary>
    /// <exception cref="ArgumentException">The table cannot determine a row, the rows contradict each other, or they restrict
    /// nothing.</exception>
    internal static TableRestriction Create(TableBasis basis, LinearHypothesis hypothesis)
    {
        var rank = basis.ColumnRank.Rank;
        var rows = basis.Project(hypothesis.Contrast, nameof(hypothesis));
        // Work with X D and L D, where D divides each score column by a power of two.
        // Otherwise the rounding test for a large fixed slope can erase a free intercept.
        return Create(rank, rows, hypothesis.Target.ToArray(), nameof(hypothesis), hypothesis, ScoreExponents(basis));
    }

    // A fixed combination of functions in a singular covariance imposes the same kind of equation as a hypothesis.
    internal static TableRestriction Create(int rank, double[] rows, double[] targets, string parameter) =>
        Create(rank, rows, targets, parameter, null, []);

    private static TableRestriction Create(int rank, double[] rows, double[] targets, string parameter,
        LinearHypothesis? hypothesis, int[] exponents)
    {
        var count = targets.Length;
        var columns = new double[rows.Length];
        for (var i = 0; i < count; i++)
        {
            // Only the ratio of a row to its target matters.
            var row = rows.AsSpan(i * rank, rank);
            if (exponents.Length > 0)
                ScaleEquation(row, ref targets[i], exponents);
            var length = TensorPrimitives.Norm<double>(row);
            if (length == 0)
                continue;

            targets[i] /= length;
            for (var j = 0; j < rank; j++)
                columns[(j * count) + i] = row[j] / length;
        }

        // Lᵀ P = Q R. The first columns of Q span the rows of L, and the others are the null space of L.
        var factorization = QrFactorization.Create(new ReadOnlyTensorSpan<double>(columns, [rank, count]), pivotColumns: true);
        var r = factorization.GetR();
        var independent = 0;
        while (independent < r.RowCount && Math.Abs(r[independent, independent]) > Rounding)
            independent++;
        if (independent == 0)
            throw new ArgumentException("The hypothesis does not restrict any coefficient.", parameter);

        // The coefficients satisfy L β = t if and only if Rᵀ Qᵀ β = Pᵀ t. Each row that depends on others must agree with them.
        var values = new double[independent];
        for (var i = 0; i < count; i++)
        {
            var target = targets[factorization.ColumnPermutation[i]];
            var (left, size) = (target, Math.Abs(target));
            for (var j = 0; j < Math.Min(i, independent); j++)
            {
                left -= r[j, i] * values[j];
                size = Math.Max(size, Math.Abs(r[j, i] * values[j]));
            }

            if (i < independent)
                values[i] = left / r[i, i];
            else if (!(Math.Abs(left) <= Rounding * size))
                throw new ArgumentException(hypothesis is null ? "The fixed combinations of functions contradict each other."
                    : "The rows of the hypothesis contradict each other.", parameter);
        }

        return new TableRestriction(hypothesis, factorization.GetQ(full: true), values, exponents);
    }

    private static int[] ScoreExponents(TableBasis basis)
    {
        if (basis.Scores.Count == 0)
            return [];

        var design = basis.FittingMatrix;
        var exponents = new int[design.ColumnCount];
        for (var j = 0; j < exponents.Length; j++)
        {
            if (basis.BasisToCandidate[j] < basis.Design.Columns.Count)
                continue;

            var largest = 0.0;
            for (var i = 0; i < design.RowCount; i++)
                largest = Math.Max(largest, Math.Abs(design[i, j]));
            // Only independent columns reach this point, so each has a nonzero entry.
            exponents[j] = Math.ILogB(largest);
        }

        return exponents;
    }

    // Combine the change of units with a common power of two for the whole equation.
    // This keeps its norm in range even when the sole coefficient has extreme units.
    private static void ScaleEquation(Span<double> row, ref double target, int[] exponents)
    {
        var largest = int.MinValue;
        for (var j = 0; j < row.Length; j++)
        {
            if (row[j] != 0)
                largest = Math.Max(largest, Math.ILogB(row[j]) - exponents[j]);
        }

        if (largest == int.MinValue)
            return;

        for (var j = 0; j < row.Length; j++)
            row[j] = Math.ScaleB(row[j], -exponents[j] - largest);
        target = Math.ScaleB(target, -largest);
    }

    /// <summary>Gets one row for each restricted direction, with one weight for each independent column.</summary>
    internal double[] GetRestrictedRows()
    {
        var rank = _directions.RowCount;
        var rows = new double[Count * rank];
        // The Wald test uses the original coefficients, so its equations need Qᵀ D⁻¹.
        for (var i = 0; i < Count; i++)
        {
            for (var j = 0; j < rank; j++)
                rows[(i * rank) + j] = _exponents.Length == 0 ? _directions[j, i] : Math.ScaleB(_directions[j, i], _exponents[j]);
        }

        return rows;
    }

    /// <summary>Writes a row of weights on the free coefficients, and returns the part of its value that the hypothesis fixes.
    /// </summary>
    /// <param name="weights">One weight for each independent column.</param>
    /// <param name="free">Receives one weight for each direction that the hypothesis leaves free.</param>
    internal double Reduce(ReadOnlySpan<double> weights, Span<double> free)
    {
        if (_exponents.Length > 0)
        {
            var scaled = new double[weights.Length];
            for (var j = 0; j < scaled.Length; j++)
                scaled[j] = Math.ScaleB(weights[j], -_exponents[j]);
            weights = scaled;
        }

        var products = new double[_directions.ColumnCount];
        var size = 0.0;
        for (var j = 0; j < weights.Length; j++)
        {
            TensorPrimitives.MultiplyAdd(_directions.RowSpan(j), weights[j], products, products);
            size = double.Hypot(size, weights[j] * _freeLengths[j]);
        }

        // Compare the resulting vector with the lengths of the vectors that formed it.
        // A fixed score contributes nothing, however large its products are.
        products.AsSpan(Count).CopyTo(free);
        if (TensorPrimitives.Norm<double>(free) <= Rounding * size)
            free.Clear();

        return TensorPrimitives.Dot(products.AsSpan(0, Count), Targets);
    }
}
