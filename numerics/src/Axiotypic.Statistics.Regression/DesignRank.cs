// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The independent columns of a design, the columns that repeat them, and the contrasts that data can estimate.</summary>
/// <remarks>
/// <para>
/// The rank is the number of columns that add independent information. A column that can be built from
/// earlier ones is called aliased. For example, distance in meters and the same distance in centimeters
/// give only one independent column. You can estimate their combined effect but cannot identify two
/// separate slopes from those data.
/// </para>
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
/// If two independent columns nearly repeat each other, <see cref="IsEstimable(Contrast)"/> can accept a contrast with a
/// small part that the data cannot estimate, up to 1% of its terms. It can also name the wrong one of the two if a
/// combination uses them so little that rounding hides which one it is. Use their difference instead of one of them.
/// </para>
/// <para>
/// See <see href="https://support.sas.com/documentation/onlinedoc/stat/141/introglmest.pdf">SAS Institute (2015)</see>, "Estimability", for the definition of an
/// estimable contrast and the rule without rounding.
/// </para>
/// </remarks>
public sealed class DesignRank
{
    /// <summary>The tolerance that applies unless the caller supplies one.</summary>
    public const double DefaultTolerance = 1e-13;

    // The largest mismatch in a contrast, relative to the terms of the combination, unless the mismatch is only rounding.
    // See the remarks on IsEstimable.
    private const double LargestMismatch = 0.01;

    // A combination does not need a column if what is left without it is at most this share of the limit for a combination,
    // or at most this many times what was left with it. Both only allow for rounding.
    private const double RoundingShare = 3e-3;
    private const double RoundingGrowth = 10;

    // Each column is divided by a power of two, so that no size leaves the range of a double.
    private readonly int[] _exponents;
    private readonly double[] _sizes;
    private readonly int[] _independent;
    private readonly Combination[] _combinations;
    private readonly Func<ReadOnlySpan<double>, double[]>? _toFitted;

    // R by columns, where the independent columns are Q R. See TriangleColumn.
    private readonly double[] _triangle;

    private DesignRank(DesignSchema schema, double tolerance, int[] exponents, double[] sizes, int[] independent,
        Combination[] combinations, double[] triangle, Func<ReadOnlySpan<double>, double[]>? toFitted = null)
    {
        Schema = schema;
        Tolerance = tolerance;
        _exponents = exponents;
        _sizes = sizes;
        _independent = independent;
        _combinations = combinations;
        _toFitted = toFitted;
        _triangle = triangle;
        IndependentColumns = ImmutableCollectionsMarshal.AsImmutableArray(Array.ConvertAll(independent, j => schema.Columns[j]));
        AliasedColumns = ImmutableCollectionsMarshal.AsImmutableArray(Array.ConvertAll(combinations, item => schema.Columns[item.Column]));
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
    public static DesignRank Find(DesignMatrix design, double tolerance = DefaultTolerance) =>
        FindWithRoots(design, tolerance, []);

    // Subtracting earlier columns preserves the independent indices. Test aliases in the
    // well-conditioned coordinates, including for contrasts expressed on the original schema.
    internal DesignRank OnOriginalSchema(DesignSchema schema, Func<ReadOnlySpan<double>, double[]> toFitted) =>
        new(schema, Tolerance, _exponents, _sizes, _independent, _combinations, _triangle, toFitted);

    internal ReadOnlySpan<double> FittedRow(Contrast contrast, int row)
    {
        if (_toFitted is null)
            return contrast.RowSpan(row);
        var fitted = contrast.FittedRow(row);
        return fitted.IsEmpty ? Transform(contrast.RowSpan(row)) : fitted;
    }

    private ReadOnlySpan<double> Transform(ReadOnlySpan<double> row) => _toFitted is null ? row : _toFitted(row);

    // Multiplies each row by its root. With the root of its frequency, a row has the same part in every length and angle as its
    // copies would have.
    internal static DesignRank FindWithRoots(DesignMatrix design, double tolerance, ReadOnlySpan<double> roots)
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
        var sizes = new double[exponents.Length];
        var combinations = new List<Combination>();

        // A design with more columns than rows needs one more place, for the columns after the last independent one.
        var places = Math.Min(design.RowCount + 1, exponents.Length);
        var kept = new double[places];
        var weights = new double[places];
        var entries = new double[checked(places * (places + 1) / 2)];
        var basis = new ColumnBasis(design.RowCount, new double[checked(places * design.RowCount)], entries, kept, tolerance);
        for (var j = 0; j < exponents.Length; j++)
        {
            ReadColumn(design, j, basis.Next, out exponents[j]);
            if (!roots.IsEmpty)
            {
                PinnedPrimitives.Multiply(basis.Next, roots, basis.Next);
            }

            var count = basis.Count;
            if (basis.TryKeep(weights, out sizes[j], out var size, out var left))
            {
                independent.Add(j);
            }
            else
            {
                combinations.Add(new Combination(j, weights[..count], size, TriangleColumn(entries, count)[..count].ToArray(), left));
            }
        }

        var triangle = entries[..(independent.Count * (independent.Count + 1) / 2)];
        if (combinations.Count != 0)
        {
            var inverse = InvertUpper(triangle, independent.Count);
            for (var i = 0; i < combinations.Count; i++)
            {
                combinations[i] = FindNeeded(combinations[i], triangle, inverse, kept, sizes[combinations[i].Column], tolerance);
            }
        }

        return new DesignRank(design.Schema, tolerance, exponents, sizes, [.. independent], [.. combinations], triangle);
    }

    /// <summary>Finds the first column that is a combination of the columns before it, for the default tolerance.</summary>
    /// <remarks>
    /// This applies the rule of <see cref="Find"/> to the factors that the solver already has. For a design A P = Q R, the
    /// columns of R have the lengths and the angles of the columns of A, but only as many rows as there are columns.
    /// </remarks>
    /// <returns>The position of the column, or -1 if every column is independent.</returns>
    internal static int FindFirst(LeastSquares solver)
    {
        // Most designs are far from the limit. The factors show that at almost no cost.
        if (solver.AreClearlyIndependent(DefaultTolerance))
        {
            return -1;
        }

        var p = solver.ColumnCount;
        using var vectors = new PooledBuffer<double>(checked(p * p));
        using var entries = new PooledBuffer<double>(checked(p * (p + 1) / 2));
        using var pairs = new PooledBuffer<double>(2 * p);
        solver.CopyColumns(vectors.Values);

        // Until the rule finds a combination, it keeps every column, so each one already has its place among the vectors.
        var basis = new ColumnBasis(p, vectors.Values, entries.Values, pairs.Values[..p], DefaultTolerance);
        while (basis.Count < p)
        {
            if (!basis.TryKeep(pairs.Values[p..], out _, out _, out _))
            {
                return basis.Count;
            }
        }

        return -1;
    }

    /// <summary>Whether the data can estimate every row of a contrast.</summary>
    /// <exception cref="ArgumentException">The contrast belongs to another schema.</exception>
    public bool IsEstimable(Contrast contrast)
    {
        CheckSchema(contrast);
        for (var i = 0; i < contrast.RowCount; i++)
        {
            if (FindConflict(contrast, i) >= 0)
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
    /// of unit variance. The second is 1% of the size of the entry and of the terms alone. For this limit, the combination
    /// has only the columns that it needs to rebuild the aliased column. It matters if two independent columns nearly
    /// repeat each other, because the standard error can then be large enough for the first limit to accept anything. The
    /// second limit is never less than <see cref="Tolerance"/> times the largest entry in the row, where each entry and the
    /// difference are divided by the size of their column. A smaller difference is only rounding.
    /// </para>
    /// <para>
    /// If two rows are almost equal, their difference can be smaller than the rounding in an aliased column. Only the rows
    /// show how large that is. A row from <see cref="Contrast.Difference"/> can therefore miss the first limit if both of
    /// the rows that it subtracts are estimable. If you subtract or average rows yourself for <see cref="Contrast.Linear"/>,
    /// the check can refuse a result that is small next to those rows.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The contrast belongs to another schema.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The contrast has no such row.</exception>
    public bool IsEstimable(Contrast contrast, int row)
    {
        CheckSchema(contrast);
        return FindConflict(contrast, row) < 0;
    }

    /// <summary>Writes the contrast on the columns of the reduced specification, or refuses the first row that is not estimable.</summary>
    /// <param name="contrast">The contrast.</param>
    /// <param name="schema">The schema of the reduced specification.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave the contrast.</param>
    /// <param name="target">The target of each row, which must stay in range when it has the scale of its row. It is empty
    /// if there are none.</param>
    /// <returns>The new contrast, and the power of two that multiplies each of its rows to give the original.</returns>
    internal (Contrast Contrast, int[] Exponents) Reduce(Contrast contrast, DesignSchema schema,
        string parameter = "contrast", ReadOnlySpan<double> target = default)
    {
        CheckSchema(contrast, parameter);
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
            var conflict = FindConflict(contrast, i);
            if (conflict >= 0)
            {
                var reason = _combinations.Any(item => item.Column == conflict && item.Size == 0)
                    ? "is zero in every row" : "is a combination of other columns";
                throw new ArgumentException($"The contrast '{MessageText.Describe(contrast.Labels[i])}' is not estimable, " +
                    $"because the column '{MessageText.Describe(Schema.Columns[conflict].DisplayName)}' {reason}.", parameter);
            }

            // The reduced columns are scaled, so scale their entries to match. Only a row that would then come close to the
            // limits of a double needs a power of two of its own. A row of zeros has none.
            var largest = LargestExponent(row, _independent);
            exponents[i] = Math.Abs(largest) > 900 && row.IndexOfAnyExcept(0d) >= 0 ? largest : 0;
            if (!target.IsEmpty && target[i] != 0)
            {
                // A target can be far larger than the entries. Then leave the entries small, so that it stays below 2^1001.
                exponents[i] = Math.Max(exponents[i], Math.ILogB(target[i]) - 1000);
            }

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

    private void CheckSchema(Contrast contrast, string parameter = "contrast")
    {
        ArgumentNullException.ThrowIfNull(contrast, parameter);
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the schema of the design.", parameter);
        }
    }

    // The first limit can be smaller than the rounding in two rows that are almost equal. Each row shows how large its own
    // rounding is, so the limits for the rows can replace it. The difference must still meet the second limit: next to
    // large entries, a row can hide a mismatch that is larger than the whole difference.
    private int FindConflict(Contrast contrast, int row)
    {
        var weights = FittedRow(contrast, row);
        var conflict = FindConflict(weights);
        return conflict >= 0 && contrast.TryGetSourceRows(row, out var first, out var second) &&
            FindConflict(weights, secondOnly: true) < 0 && FindConflict(Transform(first)) < 0 && FindConflict(Transform(second)) < 0
            ? -1 : conflict;
    }

    // Returns an aliased column whose entry differs from the value that the independent columns imply, or -1.
    private int FindConflict(ReadOnlySpan<double> row, bool secondOnly = false)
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
                sum = Math.FusedMultiplyAdd(-TriangleColumn(_triangle, k)[i], solution[i], sum);
            }

            solution[k] = sum / TriangleColumn(_triangle, k)[k];
        }

        var error = solution.Length == 0 ? 0 : PinnedPrimitives.Norm<double>(solution);
        foreach (var combination in _combinations)
        {
            var (column, size) = (combination.Column, combination.Size);
            var (difference, terms) = Compare(entries[column], combination.Weights, null);
            var (needed, neededTerms) = Compare(entries[column], combination.NeededWeights, combination.Needed);

            // A column of zeros allows only an entry of zero. Scaling can round a small entry to zero, so test the original.
            // The other tests are written so that a difference that is not a number is a conflict.
            if ((size == 0 && row[column] != 0) ||
                !(secondOnly || difference <= Tolerance * (terms + size * error)) ||
                !(needed <= Math.Max(LargestMismatch * neededTerms, Tolerance * _sizes[column] * largest)))
            {
                return column;
            }
        }

        return -1;

        // Compares an entry with the value that the columns imply. Without positions, the weights are for the first columns.
        (double Difference, double Terms) Compare(double entry, double[] weights, int[]? positions)
        {
            var (difference, terms) = (entry, Math.Abs(entry));
            for (var k = 0; k < weights.Length; k++)
            {
                var term = weights[k] * entries[_independent[positions is null ? k : positions[k]]];
                difference -= term;
                terms += Math.Abs(term);
            }

            return (Math.Abs(difference), terms);
        }
    }

    // Leaves out the independent columns that a combination does not need. Two columns that nearly repeat each other can
    // share a weight in any proportion, or take weights that cancel and are only rounding.
    private static Combination FindNeeded(Combination full, double[] triangle, double[][] inverse, double[] sizes, double own,
        double tolerance)
    {
        // Without column k, what is left grows by its weight divided by the size of row k in the inverse of R. Leaving out
        // more columns only adds to that, so a column that fails here is needed. If every other piece is tiny, they can all
        // stay, because the limits for a contrast allow for them.
        var count = full.Weights.Length;
        var candidates = new List<(int Column, double Added)>();
        var tiny = true;
        for (var k = 0; k < count; k++)
        {
            var added = Math.Abs(full.Weights[k]) / PinnedPrimitives.Norm<double>(inverse[k].AsSpan(0, count - k));
            if (IsRounding(added, full.Size))
            {
                candidates.Add((k, added));
                tiny &= Math.Abs(full.Weights[k]) * sizes[k] <= tolerance * own;
            }
        }

        var needed = Enumerable.Range(0, count).ToArray();
        var weights = full.Weights;
        if (tiny)
        {
            return full with { Needed = needed, NeededWeights = weights };
        }

        // Start with the column that adds the least.
        var rows = new double[count][];
        for (var i = 0; i < count; i++)
        {
            rows[i] = new double[count];
            for (var k = i; k < count; k++)
            {
                rows[i][k] = TriangleColumn(triangle, k)[i];
            }
        }

        var projection = full.Projection;
        var rest = 0.0;
        foreach (var (column, _) in candidates.OrderBy(item => item.Added))
        {
            var position = Array.IndexOf(needed, column);
            var (nextRows, nextProjection, lost) = RemoveColumn(rows, projection, position);
            var solution = SolveUpper(nextRows, nextProjection);
            int[] remaining = [.. needed.AsSpan(0, position), .. needed.AsSpan(position + 1)];
            var size = own;
            for (var k = 0; k < remaining.Length; k++)
            {
                size += Math.Abs(solution[k]) * sizes[remaining[k]];
            }

            var total = double.Hypot(rest, lost);
            if (IsRounding(total, size))
            {
                (rows, projection, rest, needed, weights) = (nextRows, nextProjection, total, remaining, solution);
            }
        }

        return full with { Needed = needed, NeededWeights = weights };

        bool IsRounding(double added, double size) => double.Hypot(full.Left, added) <=
            Math.Min(tolerance * size, Math.Max(RoundingGrowth * full.Left, RoundingShare * tolerance * size));
    }

    // Removes one column of R, stored by rows, and rotates the rows below it until R is triangular again. The last entry of
    // the projection is then the part that only this column could rebuild.
    private static (double[][] Rows, double[] Projection, double Lost) RemoveColumn(double[][] rows, double[] projection, int column)
    {
        var next = Array.ConvertAll(rows, double[] (row) => [.. row.AsSpan(0, column), .. row.AsSpan(column + 1)]);
        var target = projection.ToArray();
        for (var i = column; i < next.Length - 1; i++)
        {
            var (upper, lower) = (next[i], next[i + 1]);
            var length = double.Hypot(upper[i], lower[i]);
            var (cosine, sine) = (upper[i] / length, lower[i] / length);
            for (var k = i; k < upper.Length; k++)
            {
                (upper[k], lower[k]) = (cosine * upper[k] + sine * lower[k], cosine * lower[k] - sine * upper[k]);
            }

            (target[i], target[i + 1]) = (cosine * target[i] + sine * target[i + 1], cosine * target[i + 1] - sine * target[i]);
        }

        return (next[..^1], target[..^1], Math.Abs(target[^1]));
    }

    // Solves R b = c, where R is stored by rows.
    private static double[] SolveUpper(double[][] rows, double[] projection)
    {
        var values = projection.ToArray();
        for (var k = values.Length - 1; k >= 0; k--)
        {
            var sum = k + 1 == values.Length ? 0 : PinnedPrimitives.Dot<double>(rows[k].AsSpan(k + 1), values.AsSpan(k + 1));
            values[k] = (values[k] - sum) / rows[k][k];
        }

        return values;
    }

    // Returns column k of R, which has k + 1 entries.
    private static Span<double> TriangleColumn(Span<double> triangle, int k) => triangle.Slice(k * (k + 1) / 2, k + 1);

    // Solves R b = c in place, where R is stored by columns.
    private static void SolveUpper(Span<double> triangle, Span<double> values)
    {
        for (var k = values.Length - 1; k >= 0; k--)
        {
            var column = TriangleColumn(triangle, k);
            values[k] /= column[k];
            PinnedPrimitives.FusedMultiplyAdd(column[..k], -values[k], values[..k], values[..k]);
        }
    }

    // Returns the inverse of R by rows. Row k starts at column k.
    private static double[][] InvertUpper(double[] triangle, int count)
    {
        var inverse = new double[count][];
        for (var k = 0; k < inverse.Length; k++)
        {
            inverse[k] = new double[inverse.Length - k];
        }

        var column = new double[inverse.Length];
        for (var j = 0; j < inverse.Length; j++)
        {
            column.AsSpan(0, j).Clear();
            column[j] = 1;
            SolveUpper(triangle, column.AsSpan(0, j + 1));
            for (var k = 0; k <= j; k++)
            {
                inverse[k][j - k] = column[k];
            }
        }

        return inverse;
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

    // Writes the column times 2 to the power of the exponent, with its largest entry between 1 and 2.
    private static void ReadColumn(DesignMatrix design, int index, Span<double> column, out int exponent)
    {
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
    }

    /// <summary>The independent columns so far, as Q R, with the rule for the next column.</summary>
    /// <remarks>The caller supplies the storage, because an ordinary fit rents it.</remarks>
    /// <param name="rows">The number of entries in a column.</param>
    /// <param name="vectors">The columns of Q, one after the other, with a place for the next one.</param>
    /// <param name="triangle">R by columns. See <see cref="TriangleColumn"/>.</param>
    /// <param name="sizes">The size of each independent column.</param>
    /// <param name="tolerance">The tolerance of the rule.</param>
    private ref struct ColumnBasis(int rows, Span<double> vectors, Span<double> triangle, Span<double> sizes, double tolerance)
    {
        private readonly Span<double> _vectors = vectors;
        private readonly Span<double> _triangle = triangle;
        private readonly Span<double> _sizes = sizes;

        /// <summary>The number of independent columns.</summary>
        public int Count { get; private set; }

        /// <summary>The place for the next column.</summary>
        public readonly Span<double> Next => _vectors.Slice(Count * rows, rows);

        /// <summary>Keeps the column in <see cref="Next"/>, unless it is a combination of the columns already kept.</summary>
        /// <param name="weights">Receives the coefficients of the combination that comes closest to the column.</param>
        /// <param name="own">The size of the column.</param>
        /// <param name="size">The size of the column plus the sizes of the pieces that rebuild it.</param>
        /// <param name="left">The size of what is left of the column.</param>
        /// <returns>Whether the column is independent. If not, its entry in the triangle still holds its coordinates.</returns>
        public bool TryKeep(Span<double> weights, out double own, out double size, out double left)
        {
            var column = Next;
            var entries = TriangleColumn(_triangle, Count);
            var projection = entries[..Count];
            own = size = PinnedPrimitives.Norm<double>(column);
            Project(column, projection);
            left = PinnedPrimitives.Norm<double>(column);

            // Solve R b = Qᵀx for the coefficients of the combination.
            weights = weights[..Count];
            projection.CopyTo(weights);
            SolveUpper(_triangle, weights);
            for (var k = 0; k < weights.Length; k++)
            {
                size += Math.Abs(weights[k]) * _sizes[k];
            }

            if (Count == rows || left <= tolerance * size)
            {
                return false;
            }

            entries[Count] = left;
            _sizes[Count] = own;
            PinnedPrimitives.Divide<double>(column, left, column);
            Count++;
            return true;
        }

        // Removes the projection on each basis vector and writes the coefficients. Rounding in the first pass leaves a part
        // of the basis behind. That part grows with the number of rows, and in a large design it can come close to the
        // tolerance or exceed it. The second pass removes it.
        // See Giraud, Langou and Rozloznik (2005), https://doi.org/10.1016/j.camwa.2005.08.009. Theorem 2 of Giraud, Langou,
        // Rozložník and van den Eshof (2005), https://doi.org/10.1007/s00211-005-0615-4, shows that two passes are enough if
        // each pass finds every coefficient from the same column. Here each one uses what is left so far.
        private readonly void Project(Span<double> column, Span<double> projection)
        {
            projection.Clear();
            for (var pass = 0; pass < 2; pass++)
            {
                for (var k = 0; k < projection.Length; k++)
                {
                    var vector = _vectors.Slice(k * rows, rows);
                    var coefficient = PinnedPrimitives.Dot<double>(vector, column);
                    PinnedPrimitives.FusedMultiplyAdd(vector, -coefficient, column, column);
                    projection[k] += coefficient;
                }
            }
        }
    }

    /// <summary>A column that repeats the independent ones.</summary>
    /// <param name="Column">The position in the schema.</param>
    /// <param name="Weights">The coefficients of the independent columns before it, in scaled units.</param>
    /// <param name="Size">The size of the column plus the sizes of its pieces, in scaled units.</param>
    /// <param name="Projection">The column in the coordinates of Q.</param>
    /// <param name="Left">The size of what is left of the column.</param>
    private sealed record Combination(int Column, double[] Weights, double Size, double[] Projection, double Left)
    {
        /// <summary>The independent columns that the combination needs, by their position among them.</summary>
        internal int[] Needed { get; init; } = [];

        /// <summary>The coefficients of the needed columns alone.</summary>
        internal double[] NeededWeights { get; init; } = [];
    }
}
