// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>One or more weighted sums of coefficients from a single design schema.</summary>
/// <remarks>
/// Each row of the contrast matrix L gives the weights for one
/// quantity, in design column order. For example, weights [0, 1, −1] give the second coefficient
/// minus the third. The result is on the linear predictor scale, so a difference of log odds
/// becomes an odds ratio after exponentiation.
/// </remarks>
public sealed class Contrast
{
    private readonly double[] _weights;

    // A change of basis can make a small interaction disappear in the rounded weights.
    // Keep the directly computed row in the fitting coordinates when it is available.
    private readonly double[]?[]? _fittedRows;

    // For each row, the two encoded rows that it is the difference of, or null for another kind of row. The array is null if
    // no row can be a difference.
    private readonly (double[] First, double[] Second)?[]? _sources;

    private Contrast(DesignSchema schema, double[] weights, string[] labels, (double[] First, double[] Second)?[]? sources = null,
        double[]?[]? fittedRows = null)
    {
        _fittedRows = fittedRows;
        _sources = sources;
        Schema = schema;
        _weights = weights;
        Labels = ImmutableCollectionsMarshal.AsImmutableArray(labels);
    }

    /// <summary>Gets the originating schema.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the labels in restriction order.</summary>
    public IReadOnlyList<string> Labels { get; }
    /// <summary>Gets the number of linear functions.</summary>
    public int RowCount => Labels.Count;
    /// <summary>Gets the number of coefficients.</summary>
    public int ColumnCount => Schema.ColumnCount;

    /// <summary>Borrows one row of weights in coefficient order.</summary>
    public ReadOnlySpan<double> RowSpan(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return _weights.AsSpan(row * ColumnCount, ColumnCount);
    }

    /// <summary>Gets the two encoded rows that <see cref="Difference"/> subtracted to make a row of this contrast.</summary>
    /// <remarks>The weights alone do not show how large the rounding in those rows is.</remarks>
    internal bool TryGetSourceRows(int row, out ReadOnlySpan<double> first, out ReadOnlySpan<double> second)
    {
        var source = _sources?[row];
        first = source?.First;
        second = source?.Second;
        return source is not null;
    }

    /// <summary>Borrows the restriction by coefficient matrix.</summary>
    public ReadOnlyTensorSpan<double> AsTensorSpan() => new(_weights, [RowCount, ColumnCount]);

    /// <summary>Selects one coefficient by its schema column.</summary>
    public static Contrast ForColumn(DesignColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var schema = column.Owner;
        var weights = new double[schema.ColumnCount];
        weights[column.Index] = 1;
        return new Contrast(schema, weights, [column.DisplayName]);
    }

    /// <summary>Selects every coefficient belonging to a term, one row per coefficient.</summary>
    public static Contrast ForTerm(Term term)
    {
        ArgumentNullException.ThrowIfNull(term);
        var schema = term.Owner;
        var labels = new string[term.ColumnIndices.Count];
        var weights = new double[checked(labels.Length * schema.ColumnCount)];
        for (var i = 0; i < labels.Length; i++)
        {
            var j = term.ColumnIndices[i];
            weights[(i * schema.ColumnCount) + j] = 1;
            labels[i] = schema.Columns[j].DisplayName;
        }

        return new Contrast(schema, weights, labels);
    }

    /// <summary>Subtracts the second encoded row from the first, excluding any fixed offset.</summary>
    /// <remarks>
    /// For unequal offsets, add the first offset minus the second to the evaluated contrast
    /// to obtain the full difference in linear predictors.
    /// For a difference in probabilities, subtract the two predicted probabilities directly.
    /// </remarks>
    /// <exception cref="ArgumentException">The label is blank or a weight is nonfinite, for example
    /// because an input is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A row index is outside the design.</exception>
    /// <example>
    /// Going from age 10 to 12 changes the predictor by twice the slope. Subtracting the rows
    /// cancels the intercept.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var design = new DesignMatrixBuilder().Intercept().Continuous&lt;double&gt;("age", [10, 12]).Build();
    /// var beta = design.Schema.BindCoefficients([5, 1.5]);
    /// var gap = Contrast.Difference(design, 1, 0);
    /// double change = gap.Evaluate(beta)[0]; // 3
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let age = [| 10.; 12. |]
    /// let design = DesignMatrixBuilder().Intercept().Continuous("age", ReadOnlySpan age).Build()
    /// let beta = design.Schema.BindCoefficients(ReadOnlySpan [| 5.; 1.5 |])
    /// let gap = Contrast.Difference(design, 1, 0)
    /// let change = gap.Evaluate(beta)[0] // 3
    /// </code>
    /// </example>
    public static Contrast Difference(DesignMatrix rows, int first, int second, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        CheckRow(first, nameof(first));
        CheckRow(second, nameof(second));
        var a = rows.RowSpan(first);
        var b = rows.RowSpan(second);
        var weights = new double[a.Length];
        for (var i = 0; i < a.Length; i++)
        {
            weights[i] = a[i] - b[i];
            if (!double.IsFinite(weights[i]))
            {
                throw new ArgumentException("The row difference must be finite.", nameof(rows));
            }
        }

        label ??= $"Row {first} minus row {second}";
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return new Contrast(rows.Schema, weights, [label], [(a.ToArray(), b.ToArray())]);

        void CheckRow(int row, string parameter)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row, parameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, rows.RowCount, parameter);
        }
    }

    /// <summary>Copies one finite weight per coefficient, including any intercept.</summary>
    public static Contrast Linear(DesignSchema schema, ReadOnlySpan<double> weights, string label = "Linear contrast")
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        var values = NumericInput.FiniteVector(weights, schema.ColumnCount, nameof(weights));
        return new Contrast(schema, values, [label]);
    }

    internal static Contrast WithFittedRow(DesignSchema schema, ReadOnlySpan<double> weights, string label, double[] fittedRow) =>
        new(schema, NumericInput.FiniteVector(weights, schema.ColumnCount, nameof(weights)), [label], fittedRows: [fittedRow]);

    internal ReadOnlySpan<double> FittedRow(int row) => _fittedRows?[row];

    /// <summary>Stacks one-row contrasts in order. A joint Wald test rejects linearly dependent rows.</summary>
    public static Contrast Stack(params Contrast[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Length == 0 || rows[0] is null)
        {
            throw new ArgumentException("Supply at least one contrast.", nameof(rows));
        }

        var schema = rows[0].Schema;
        var labels = new string[rows.Length];
        var weights = new double[checked(rows.Length * schema.ColumnCount)];
        var sources = new (double[] First, double[] Second)?[rows.Length];
        double[]?[]? fittedRows = null;
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row is null || row.Schema != schema || row.RowCount != 1)
            {
                throw new ArgumentException("Each contrast must have one row and share the same schema.", nameof(rows));
            }

            labels[i] = row.Labels[0];
            sources[i] = row._sources?[0];
            if (row._fittedRows?[0] is { } fitted)
            {
                fittedRows ??= new double[rows.Length][];
                fittedRows[i] = fitted;
            }
            row.RowSpan(0).CopyTo(weights.AsSpan(i * schema.ColumnCount));
        }

        return new Contrast(schema, weights, labels, sources, fittedRows);
    }

    /// <summary>Returns the weighted sums in row order, excluding offsets and hypothesis targets.</summary>
    /// <exception cref="ArgumentException">The coefficients belong to another schema.</exception>
    /// <exception cref="OverflowException">An evaluated sum is not finite.</exception>
    public double[] Evaluate(CoefficientVector coefficients)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Schema != Schema)
        {
            throw new ArgumentException("The coefficients belong to a different schema.", nameof(coefficients));
        }

        var result = new double[RowCount];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = NumericInput.Dot(RowSpan(i), coefficients.AsReadOnlySpan());
            if (!double.IsFinite(result[i]))
            {
                throw new OverflowException($"Contrast row {i} overflowed.");
            }
        }

        return result;
    }

    /// <summary>Writes L V Lᵀ from a finite coefficient covariance matrix V in schema order.</summary>
    /// <remarks>
    /// <para>
    /// If V describes the uncertainty in the coefficient estimates, the diagonal entries of the
    /// result are the variances of the weighted sums. For example, the variance of a difference is
    /// the sum of the two variances minus twice their covariance. The destination has one row and
    /// one column per contrast row.
    /// </para>
    /// Both views can be strided. The caller supplies a valid covariance matrix.
    /// </remarks>
    /// <exception cref="ArgumentException">The shapes do not fit, or an entry is not finite. Nothing is written.</exception>
    /// <exception cref="OverflowException">A result is too large. The destination can then hold part of the results.</exception>
    public void TransformCovariance(ReadOnlyTensorSpan<double> covariance, TensorSpan<double> destination)
    {
        if (covariance.Rank != 2 || covariance.Lengths[0] != ColumnCount || covariance.Lengths[1] != ColumnCount)
        {
            throw new ArgumentException("Expected a coefficient by coefficient matrix.", nameof(covariance));
        }

        if (destination.Rank != 2 || destination.Lengths[0] != RowCount || destination.Lengths[1] != RowCount ||
            (RowCount > 1 && (destination.Strides[0] == 0 || destination.Strides[1] == 0)))
        {
            throw new ArgumentException("Supply distinct storage for each restriction pair.", nameof(destination));
        }

        // Complete L V before writing so that a destination may reuse the input buffer. Most weights are usually zero, so
        // add a multiple of each row of V only where there is a weight.
        var width = ColumnCount;
        var product = new double[_weights.Length];
        var copy = new double[width];
        for (var k = 0; k < width; k++)
        {
            if (!covariance.TryGetSpan([k, 0], width, out var values))
            {
                for (var j = 0; j < copy.Length; j++)
                {
                    copy[j] = covariance[k, j];
                }

                values = copy;
            }

            if (!TensorPrimitives.IsFiniteAll(values))
            {
                throw new ArgumentException("Covariance entries must be finite.", nameof(covariance));
            }

            for (var i = 0; i < RowCount; i++)
            {
                var weight = _weights[(i * width) + k];
                if (weight != 0)
                {
                    var sums = product.AsSpan(i * width, width);
                    PinnedPrimitives.MultiplyAdd(values, weight, sums, sums);
                }
            }
        }

        for (var i = 0; i < RowCount; i++)
        {
            var row = product.AsSpan(i * ColumnCount, ColumnCount);
            for (var j = 0; j < RowCount; j++)
            {
                var value = NumericInput.Dot(row, RowSpan(j));
                if (!double.IsFinite(value))
                {
                    throw new OverflowException("Contrast covariance overflowed.");
                }

                destination[i, j] = value;
            }
        }
    }

    /// <summary>Pairs the contrast with a zero target in every row.</summary>
    public LinearHypothesis EqualTo() => new(this, new double[RowCount]);

    /// <summary>Pairs the contrast with one finite target per row.</summary>
    public LinearHypothesis EqualTo(ReadOnlySpan<double> target) =>
        new(this, NumericInput.FiniteVector(target, RowCount, nameof(target)));
}
