// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>The independent columns of a design, the columns that repeat them, and the contrasts that data can estimate.</summary>
/// <remarks>
/// <para>
/// The check takes the columns in schema order and rebuilds each one as closely as possible from the independent columns
/// before it. The column is a combination of them if the size of what is left is at most <see cref="Tolerance"/> times the
/// size of the column plus the sizes of the pieces that rebuild it. Size is the square root of the sum of squares. The
/// units of a predictor and the number of rows do not enter this limit.
/// </para>
/// <para>
/// The rule assumes that the data have about 15 correct digits. It misses a combination that was first rounded to 12
/// digits or to single precision, unless the tolerance is larger. It can also call two time stamps the same column if
/// they are very close together, such as a start and an end in Unix microseconds about 100 µs apart. Use the duration
/// instead of the end time, or a smaller tolerance.
/// </para>
/// <para>
/// If an independent column is only just above the limit, <see cref="IsEstimable(Contrast)"/> can accept a contrast with a
/// small part that the data cannot estimate, up to 1% of its largest entry. The same two changes prevent this.
/// </para>
/// </remarks>
public sealed class DesignRank
{
    /// <summary>The tolerance that applies unless the caller supplies one.</summary>
    public const double DefaultTolerance = 1e-13;

    // The largest mismatch in a contrast, relative to its largest entry. See the remarks on IsEstimable.
    private const double LargestMismatch = 0.01;

    // Each column is divided by a power of two, so that no size leaves the range of a double.
    private readonly int[] _exponents;
    private readonly double[] _sizes;
    private readonly int[] _independent;
    private readonly Combination[] _combinations;

    // Column k of R has k + 1 entries, where the independent columns are Q R.
    private readonly double[][] _triangle;

    private DesignRank(DesignSchema schema, double tolerance, int[] exponents, double[] sizes, int[] independent,
        Combination[] combinations, double[][] triangle)
    {
        Schema = schema;
        Tolerance = tolerance;
        _exponents = exponents;
        _sizes = sizes;
        _independent = independent;
        _combinations = combinations;
        _triangle = triangle;
        IndependentColumns = Array.AsReadOnly(Array.ConvertAll(independent, j => schema.Columns[j]));
        AliasedColumns = Array.AsReadOnly(Array.ConvertAll(combinations, item => schema.Columns[item.Column]));
    }

    /// <summary>Gets the schema of the design.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the tolerance used for the columns and for the contrasts.</summary>
    public double Tolerance { get; }
    /// <summary>Gets the number of independent columns.</summary>
    public int Rank => _independent.Length;
    /// <summary>Gets the columns that are not combinations of earlier ones, in schema order.</summary>
    public IReadOnlyList<DesignColumn> IndependentColumns { get; }
    /// <summary>Gets the columns that are combinations of earlier independent columns, in schema order.</summary>
    /// <remarks>
    /// A column of zeros is always one of them. An independent column can still have a coefficient that the data cannot
    /// estimate, so ask <see cref="IsEstimable(Contrast)"/>.
    /// </remarks>
    public IReadOnlyList<DesignColumn> AliasedColumns { get; }

    /// <summary>Finds the independent columns of a complete design.</summary>
    /// <param name="design">The design, with no missing values.</param>
    /// <param name="tolerance">
    /// The relative size below which the rest of a column counts as rounding, between 0 and 1. Rounding in this
    /// calculation can hide a combination if the tolerance is below about 1e-15.
    /// </param>
    /// <exception cref="ArgumentException">The design has missing values.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is not between 0 and 1.</exception>
    public static DesignRank Find(DesignMatrix design, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (tolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        if (design.Missing.Count != 0)
        {
            throw new ArgumentException("The design has missing values.", nameof(design));
        }

        var exponents = new int[design.ColumnCount];
        var independent = new List<int>();
        var basis = new List<double[]>();
        var sizes = new double[exponents.Length];
        var triangle = new List<double[]>();
        var combinations = new List<Combination>();
        for (var j = 0; j < exponents.Length; j++)
        {
            var column = ReadColumn(design, j, out exponents[j]);
            var size = sizes[j] = TensorPrimitives.Norm<double>(column);
            var projection = Project(basis, column);
            var left = TensorPrimitives.Norm<double>(column);

            // Solve R b = Qᵀx for the coefficients of the combination.
            var weights = projection.ToArray();
            for (var k = weights.Length - 1; k >= 0; k--)
            {
                weights[k] /= triangle[k][k];
                for (var i = 0; i < k; i++)
                {
                    weights[i] = Math.FusedMultiplyAdd(-triangle[k][i], weights[k], weights[i]);
                }
            }

            for (var k = 0; k < weights.Length; k++)
            {
                size += Math.Abs(weights[k]) * sizes[independent[k]];
            }

            if (basis.Count == design.RowCount || left <= tolerance * size)
            {
                combinations.Add(new Combination(j, weights, size));
                continue;
            }

            independent.Add(j);
            triangle.Add([.. projection, left]);
            TensorPrimitives.Divide<double>(column, left, column);
            basis.Add(column);
        }

        return new DesignRank(design.Schema, tolerance, exponents, sizes, [.. independent], [.. combinations],
            [.. triangle]);
    }

    /// <summary>Whether the data can estimate every row of a contrast.</summary>
    /// <exception cref="ArgumentException">The contrast belongs to another schema.</exception>
    public bool IsEstimable(Contrast contrast)
    {
        CheckSchema(contrast);
        for (var i = 0; i < contrast.RowCount; i++)
        {
            if (FindConflict(contrast.RowSpan(i)) >= 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether the data can estimate one row of a contrast.</summary>
    /// <remarks>
    /// <para>
    /// Each aliased column implies a value for its entry in the row: the sum of the entries of the independent columns
    /// times their coefficients in the combination. The row is estimable if every entry is close enough to that value.
    /// </para>
    /// <para>
    /// Two limits apply. The first is <see cref="Tolerance"/> times the sum of two sizes: the size of the entry and of the
    /// terms of the sum, and the size of the aliased column and its pieces times the standard error of the row for errors
    /// of unit variance. The second is 1% of the largest entry in the row. For this limit, each entry and the difference
    /// are divided by the size of their column. It matters if two independent columns are very close together, because the
    /// standard error can then be large enough for the first limit to accept anything.
    /// </para>
    /// <para>
    /// The first limit can refuse the difference between two rows that are almost equal, although the data can estimate it.
    /// The limit is then smaller than the rounding in the values of the aliased column. Pass exact weights to
    /// <see cref="Contrast.Linear"/> instead of using <see cref="Contrast.Difference"/>, or use a larger tolerance.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The contrast belongs to another schema.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The contrast has no such row.</exception>
    public bool IsEstimable(Contrast contrast, int row)
    {
        CheckSchema(contrast);
        return FindConflict(contrast.RowSpan(row)) < 0;
    }

    /// <summary>Writes the contrast on the columns of the reduced specification, or refuses the first row that is not estimable.</summary>
    /// <returns>The new contrast, and the power of two that multiplies each of its rows to give the original.</returns>
    internal (Contrast Contrast, int[] Exponents) Reduce(Contrast contrast, DesignSchema schema)
    {
        CheckSchema(contrast);
        var exponents = new int[contrast.RowCount];
        if (_combinations.Length == 0)
        {
            return (contrast, exponents);
        }

        var rows = new Contrast[contrast.RowCount];
        var weights = new double[Rank];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = contrast.RowSpan(i);
            var conflict = FindConflict(row);
            if (conflict >= 0)
            {
                throw new ArgumentException($"The contrast '{contrast.Labels[i]}' is not estimable, because the column " +
                    $"'{Schema.Columns[conflict].DisplayName}' is a combination of other columns.", nameof(contrast));
            }

            // The reduced columns are scaled, so scale their entries to match. Only a row that would then come close to the
            // limits of a double needs a power of two of its own.
            var largest = LargestExponent(row, _independent);
            exponents[i] = Math.Abs(largest) > 900 ? largest : 0;
            for (var k = 0; k < weights.Length; k++)
            {
                var j = _independent[k];
                weights[k] = Math.ScaleB(row[j], _exponents[j] - exponents[i]);
            }

            rows[i] = Contrast.Linear(schema, weights);
        }

        return (Contrast.Stack(rows), exponents);
    }

    /// <summary>Keeps the independent columns of a specification under names that only this library sees.</summary>
    /// <remarks>Each column has the scale used here, so that a coefficient which the caller never sees stays in range.</remarks>
    internal RegressionSpec Reduce(RegressionSpec spec)
    {
        if (_combinations.Length == 0)
        {
            return spec;
        }

        var design = spec.Design;
        var intercept = _independent[0] == 0 && Schema.Terms[0].Kind == TermKind.Intercept;
        var columns = _independent.AsSpan(intercept ? 1 : 0);
        // A specification refuses two inputs with one name. This prefix is longer than each name already in use.
        var prefix = $"{spec.Response.Name}|{spec.Offset?.Name}|{(spec.Response as BinomialResponse)?.TrialsName}|";
        var inputs = new DesignInput[columns.Length];
        var values = new double[columns.Length][];
        var terms = new List<(int Left, int Right)>(columns.Length);
        for (var k = 0; k < columns.Length; k++)
        {
            var column = new double[design.RowCount];
            for (var i = 0; i < column.Length; i++)
            {
                column[i] = Math.ScaleB(design[i, columns[k]], _exponents[columns[k]]);
            }

            values[k] = column;
            inputs[k] = new ContinuousInput<double>($"{prefix}{k}", column, default, default);
            terms.Add((k, -1));
        }

        var reduced = new DesignSchema(inputs, intercept, terms).Create(design.RowCount, values);
        return new RegressionSpec(reduced, spec.Response, spec.Link, spec.Offset);
    }

    private void CheckSchema(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the schema of the design.", nameof(contrast));
        }
    }

    // Returns an aliased column whose entry differs from the value that the independent columns imply, or -1.
    private int FindConflict(ReadOnlySpan<double> row)
    {
        if (_combinations.Length == 0 || row.IndexOfAnyExcept(0d) < 0)
        {
            return -1;
        }

        // A scaled column needs the same scale for its entry. The rule does not depend on the length of the row, so take
        // out the power of two of the largest entry to stay in range.
        var shift = Math.Max(LargestExponent(row, _independent),
            LargestExponent(row, Array.ConvertAll(_combinations, item => item.Column)));
        var entries = new double[row.Length];
        var largest = 0.0;
        for (var j = 0; j < entries.Length; j++)
        {
            entries[j] = Math.ScaleB(row[j], _exponents[j] - shift);
            if (_sizes[j] != 0)
            {
                largest = Math.Max(largest, Math.Abs(entries[j]) / _sizes[j]);
            }
        }

        // With Rᵀz = c, the standard error for errors of unit variance is the size of z.
        var solution = new double[Rank];
        for (var k = 0; k < solution.Length; k++)
        {
            var sum = entries[_independent[k]];
            for (var i = 0; i < k; i++)
            {
                sum = Math.FusedMultiplyAdd(-_triangle[k][i], solution[i], sum);
            }

            solution[k] = sum / _triangle[k][k];
        }

        var error = solution.Length == 0 ? 0 : TensorPrimitives.Norm<double>(solution);
        foreach (var (column, weights, size) in _combinations)
        {
            var difference = entries[column];
            var terms = Math.Abs(difference);
            for (var k = 0; k < weights.Length; k++)
            {
                var term = weights[k] * entries[_independent[k]];
                difference -= term;
                terms += Math.Abs(term);
            }

            // A column of zeros allows only an entry of zero. Scaling can round a small entry to zero, so test the original.
            // The other tests are written so that a difference that is not a number is a conflict.
            difference = Math.Abs(difference);
            if ((size == 0 && row[column] != 0) || !(difference <= Tolerance * (terms + size * error)) ||
                !(difference <= LargestMismatch * _sizes[column] * largest))
            {
                return column;
            }
        }

        return -1;
    }

    // Returns the power of two of the largest scaled entry in these columns, or a very small one if every entry is zero.
    private int LargestExponent(ReadOnlySpan<double> row, int[] columns)
    {
        var largest = -10_000;
        foreach (var j in columns)
        {
            if (row[j] != 0)
            {
                largest = Math.Max(largest, Math.ILogB(row[j]) + _exponents[j]);
            }
        }

        return largest;
    }

    // Returns the column times 2 to the power of the exponent, with its largest entry between 1 and 2.
    private static double[] ReadColumn(DesignMatrix design, int index, out int exponent)
    {
        var column = new double[design.RowCount];
        for (var i = 0; i < column.Length; i++)
        {
            column[i] = design[i, index];
        }

        var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(column));
        exponent = largest == 0 ? 0 : -Math.ILogB(largest);
        for (var i = 0; exponent != 0 && i < column.Length; i++)
        {
            column[i] = Math.ScaleB(column[i], exponent);
        }

        return column;
    }

    // Removes the projection on each basis vector and returns the coefficients. Rounding in the first pass leaves a part
    // of the basis behind. That part grows with the number of rows, and in a large design it can come close to the tolerance
    // or exceed it. The second pass removes it.
    // See Giraud, Langou and Rozloznik (2005), https://doi.org/10.1016/j.camwa.2005.08.009.
    private static double[] Project(List<double[]> basis, double[] column)
    {
        var projection = new double[basis.Count];
        for (var pass = 0; pass < 2; pass++)
        {
            for (var k = 0; k < projection.Length; k++)
            {
                var coefficient = TensorPrimitives.Dot<double>(basis[k], column);
                TensorPrimitives.FusedMultiplyAdd(basis[k], -coefficient, column, column);
                projection[k] += coefficient;
            }
        }

        return projection;
    }

    /// <summary>A column that repeats the independent ones.</summary>
    /// <param name="Column">The position in the schema.</param>
    /// <param name="Weights">The coefficients of the independent columns before it, in scaled units.</param>
    /// <param name="Size">The size of the column plus the sizes of its pieces, in scaled units.</param>
    private readonly record struct Combination(int Column, double[] Weights, double Size);
}
