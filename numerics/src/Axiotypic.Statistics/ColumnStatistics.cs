// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>Measures how the columns of a table vary together or agree.</summary>
/// <remarks>
/// <para>
/// Each row is one observation and each column one variable. Pass the table as a rank-two tensor, or as one series
/// for each column. All results are in double precision. An intraclass correlation is one number for the whole table.
/// For p columns, the other methods return a symmetric p by p matrix. The value for columns i and j is at
/// <c>[i, j]</c>, and also at <c>[j, i]</c>.
/// </para>
/// <para>
/// A finite value can be too large for a <see cref="double"/>, as a <see cref="BigInteger"/> can. Except for ranks, it
/// counts as infinite unless the distances between the values of its column fit in a <see cref="double"/>.
/// </para>
/// <para>
/// The methods take buffers with room for every value in the table from
/// <see cref="System.Buffers.ArrayPool{T}.Shared"/>, and so throw an <see cref="OverflowException"/> for a table of
/// more than <see cref="int.MaxValue"/> values. Those that return a matrix also throw one for more than 46,340
/// columns, because the matrix has the same limit.
/// </para>
/// </remarks>
public static partial class ColumnStatistics
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // One overload takes a tensor and the other a list of series, so no call can match both.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>
    /// Gets the sample covariance of every two columns. The diagonal holds the variance of each column.
    /// </summary>
    /// <remarks>
    /// For each row, subtract the column means from the two measurements and multiply the deviations. Sum the products
    /// and divide by the number of rows minus one. Positive covariance means the two variables tend to be above or
    /// below their means together. The magnitude depends on the units of both columns. Use <c>CorrelationMatrix</c>
    /// for a unitless comparison.
    /// A missing or infinite value in column i makes row i and column i of the result NaN. Other entries are
    /// unaffected. A covariance too large for a <see cref="double"/> is infinite.
    /// </remarks>
    /// <param name="observations">The table, with one observation in each row and at least two rows.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, or it has fewer than two rows
    /// or no columns.</exception>
    public static NumericMatrix<double> CovarianceMatrix<T>(in ReadOnlyTensorSpan<T> observations)
        where T : struct, INumber<T>
    {
        var (rows, columns) = GetShape(observations);
        using var values = RentColumnBuffer(rows, columns);
        var table = new CenteredColumns(values.Values, rows, columns, keepSmallOffsets: true);
        table.Fill(observations, CorrelationMethod.Pearson);
        return GetCovariance(table);
    }

    /// <summary>
    /// Gets the sample covariance of every two columns. The diagonal holds the variance of each column.
    /// </summary>
    /// <remarks>
    /// The result is the same as that of <see cref="CovarianceMatrix{T}(in ReadOnlyTensorSpan{T})"/> for a table with
    /// these columns, and a missing value or a constant column has the same effect.
    /// </remarks>
    /// <param name="columns">The columns of the table, which all have the same length of at least two.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> or one of them is
    /// <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are no columns, they differ in length, or they have fewer
    /// than two values.</exception>
    public static NumericMatrix<double> CovarianceMatrix<T>(IReadOnlyList<IReadOnlySeries<T>> columns)
        where T : struct, INumber<T>
    {
        var rows = GetRowCount(columns);
        using var values = RentColumnBuffer(rows, columns.Count);
        var table = new CenteredColumns(values.Values, rows, columns.Count, keepSmallOffsets: true);
        table.Fill(columns, CorrelationMethod.Pearson);
        return GetCovariance(table);
    }

    /// <summary>Gets the correlation of every two columns.</summary>
    /// <remarks>
    /// Each value is from -1 to 1, and the diagonal is 1. If the values of a column are all the same, the row and the
    /// column of the result for that column are NaN, including the diagonal. A missing value has the same effect. So
    /// does an infinite one with <see cref="CorrelationMethod.Pearson"/>. The other results stay as they are.
    /// </remarks>
    /// <param name="observations">The table, with one observation in each row and at least two rows.</param>
    /// <param name="method">The kind of correlation.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, or it has fewer than two rows
    /// or no columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="method"/> is not a named one.</exception>
    public static NumericMatrix<double> CorrelationMatrix<T>(
        in ReadOnlyTensorSpan<T> observations, CorrelationMethod method = CorrelationMethod.Pearson)
        where T : struct, INumber<T>
    {
        ValidateMethod(method);
        var (rows, columns) = GetShape(observations);
        using var values = RentColumnBuffer(rows, columns);
        var table = new CenteredColumns(values.Values, rows, columns);
        table.Fill(observations, method);
        return GetCorrelation(table);
    }

    /// <summary>Gets the correlation of every two columns.</summary>
    /// <remarks>
    /// The result is the same as that of
    /// <see cref="CorrelationMatrix{T}(in ReadOnlyTensorSpan{T}, CorrelationMethod)"/> for a table with these
    /// columns, and a missing value or a constant column has the same effect.
    /// </remarks>
    /// <param name="columns">The columns of the table, which all have the same length of at least two.</param>
    /// <param name="method">The kind of correlation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> or one of them is
    /// <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are no columns, they differ in length, or they have fewer
    /// than two values.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="method"/> is not a named one.</exception>
    public static NumericMatrix<double> CorrelationMatrix<T>(
        IReadOnlyList<IReadOnlySeries<T>> columns, CorrelationMethod method = CorrelationMethod.Pearson)
        where T : struct, INumber<T>
    {
        ValidateMethod(method);
        var rows = GetRowCount(columns);
        using var values = RentColumnBuffer(rows, columns.Count);
        var table = new CenteredColumns(values.Values, rows, columns.Count);
        table.Fill(columns, method);
        return GetCorrelation(table);
    }

    /// <summary>
    /// Returns the correlation of each pair of columns after removing the linear effects of the remaining columns.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the correlation of what is left of the two columns after a linear regression of each on all the other
    /// columns, with an intercept. With <see cref="CorrelationMethod.Spearman"/>, ranks take the place of the values.
    /// To allow for fewer columns, leave the others out of the table. Each value is from -1 to 1, and the diagonal is
    /// 1. With two columns there is nothing to allow for, and the result is their correlation.
    /// </para>
    /// <para>
    /// A result is NaN if the other columns determine one of the two, because nothing is left of it. This includes a
    /// column whose values are all the same, for which the diagonal is NaN too. If the two columns determine each
    /// other once the others are allowed for, the result is -1 or 1. With as many rows as columns or fewer, the
    /// centered columns are necessarily dependent.
    /// </para>
    /// <para>
    /// Every result uses every column, so a single missing value makes them all NaN. So does an infinite one with
    /// <see cref="CorrelationMethod.Pearson"/>. Rounding hides whether one column determines another exactly, so
    /// differences about as small as the rounding of the values count as none. A column whose values differ by no more
    /// than that counts as one whose values are all the same.
    /// </para>
    /// </remarks>
    /// <param name="observations">The table, with one observation in each row and at least two rows.</param>
    /// <param name="method">The kind of correlation.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, or it has fewer than two rows
    /// or no columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="method"/> is not a named one.</exception>
    public static NumericMatrix<double> PartialCorrelationMatrix<T>(
        in ReadOnlyTensorSpan<T> observations, CorrelationMethod method = CorrelationMethod.Pearson)
        where T : struct, INumber<T>
    {
        ValidateMethod(method);
        var (rows, columns) = GetShape(observations);
        using var values = RentColumnBuffer(rows, columns);
        var table = new CenteredColumns(values.Values, rows, columns, measureRoundings: true);
        table.Fill(observations, method);
        return GetPartialCorrelation(table);
    }

    /// <summary>Gets the partial correlation of every two columns, which allows for all the other columns.</summary>
    /// <remarks>
    /// The result is the same as that of
    /// <see cref="PartialCorrelationMatrix{T}(in ReadOnlyTensorSpan{T}, CorrelationMethod)"/> for a table with these
    /// columns, and a missing value or a constant column has the same effect.
    /// </remarks>
    /// <param name="columns">The columns of the table, which all have the same length of at least two.</param>
    /// <param name="method">The kind of correlation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> or one of them is
    /// <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are no columns, they differ in length, or they have fewer
    /// than two values.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="method"/> is not a named one.</exception>
    public static NumericMatrix<double> PartialCorrelationMatrix<T>(
        IReadOnlyList<IReadOnlySeries<T>> columns, CorrelationMethod method = CorrelationMethod.Pearson)
        where T : struct, INumber<T>
    {
        ValidateMethod(method);
        var rows = GetRowCount(columns);
        using var values = RentColumnBuffer(rows, columns.Count);
        var table = new CenteredColumns(values.Values, rows, columns.Count, measureRoundings: true);
        table.Fill(columns, method);
        return GetPartialCorrelation(table);
    }

#pragma warning restore RS0026

    private static PooledBuffer<double> RentColumnBuffer(int rows, int columns)
    {
        // A wide table can fit even when the square result cannot. Reject it before copying or ranking the columns.
        _ = checked(columns * columns);
        return new PooledBuffer<double>(checked(rows * columns));
    }

    private static NumericMatrix<double> GetCovariance(in CenteredColumns table)
    {
        var count = table.Count;
        var result = table.GetProducts();
        var smallest = new double[count];

        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var product = result[(i * count) + j];
                var exponent = table.Exponents[i] + table.Exponents[j];

                // When the products nearly cancel, a small mean lost in centering or an offset lost in
                // scaling can determine the covariance. Center the saved values in the exact sum.
                if (Math.Abs(product) < Stats.SmallOffset
                    && (table.Offsets[i] is not null || table.Offsets[j] is not null))
                {
                    result[(i * count) + j] = result[(j * count) + i] = GetExactCovariance(table, i, j);
                    continue;
                }

                // If the large values of one column are beside zeros in the other, only small products are left. They
                // can round to zero, although the covariance fits once it has its units again.
                if (Math.Abs(product) < NegligibleRounding
                    && GetSmallest(table[i], ref smallest[i]) * GetSmallest(table[j], ref smallest[j])
                        < DoubleConstants.SmallestNormal)
                {
                    var exact = ExactDotProduct.Compute(table[i], table[j]);
                    exact.Multiply(1.0, exponent);
                    result[(i * count) + j] = result[(j * count) + i] = exact.GetSum(table.Length - 1);
                    continue;
                }

                result[(i * count) + j] = result[(j * count) + i] =
                    double.ScaleB(product / (table.Length - 1), exponent);
            }
        }

        return new NumericMatrix<double>(result, count, count);

        // Few tables need the smallest sizes, so measure one when a product first asks for it. None is zero, so a zero
        // is one that has not been measured.
        static double GetSmallest(ReadOnlySpan<double> column, ref double smallest)
        {
            return smallest == 0.0 ? smallest = GetSmallestSize(column) : smallest;
        }
    }

    private static double GetExactCovariance(in CenteredColumns table, int i, int j)
    {
        // A saved column contains offsets from its origin. Subtract the product of the sums to center them exactly.
        var x = table.Offsets[i] is { } a ? a.AsSpan() : table[i];
        var y = table.Offsets[j] is { } b ? b.AsSpan() : table[j];
        var sumX = ExactDotProduct.Sum(x, CancellationToken.None);
        var sumY = ExactDotProduct.Sum(y, CancellationToken.None);
        var spread = Stats.GetSpread(x, y, sumX, sumY);
        spread.Multiply(1.0, table.OffsetExponents[i] + table.OffsetExponents[j]);
        return spread.GetSum(ExactProductSum.FromFixedPoint((long)table.Length * (table.Length - 1), 0));
    }

    // Products that round below the smallest normal number are off by at most 2⁻¹⁰⁷⁵ each. For any number of rows,
    // that is too little to change a sum of this size, which is about 2⁻⁹⁵⁰.
    private const double NegligibleRounding = 1e-286;

    /// <summary>Gets the size of the value nearest to zero, leaving out zeros.</summary>
    private static double GetSmallestSize(ReadOnlySpan<double> values)
    {
        var smallest = double.PositiveInfinity;

        foreach (var value in values)
        {
            var size = Math.Abs(value);

            if (size > 0.0 && size < smallest)
            {
                smallest = size;
            }
        }

        return smallest;
    }

    private static NumericMatrix<double> GetCorrelation(in CenteredColumns table)
    {
        var result = table.GetProducts();
        Normalize(result, table.Count);
        return new NumericMatrix<double>(result, table.Count, table.Count);
    }

    /// <summary>
    /// Divides each product by the lengths of its two vectors. A vector of length zero gives NaN, and the diagonal is
    /// otherwise exactly 1.
    /// </summary>
    private static void Normalize(Span<double> products, int count)
    {
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var length = Math.Sqrt(products[(i * count) + i] * products[(j * count) + j]);

                // Rounding can carry a perfect correlation just past one. Clamp keeps NaN.
                products[(i * count) + j] = products[(j * count) + i] =
                    Math.Clamp(products[(i * count) + j] / length, -1.0, 1.0);
            }
        }

        for (var i = 0; i < count; i++)
        {
            products[(i * count) + i] = products[(i * count) + i] > 0.0 ? 1.0 : double.NaN;
        }
    }

    private static void ValidateMethod(CorrelationMethod method)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)method, (uint)CorrelationMethod.Spearman, nameof(method));
    }

    private static (int Rows, int Columns) GetShape<T>(in ReadOnlyTensorSpan<T> observations)
    {
        var (rows, columns) = TensorViews.Dimensions(observations);

        if (rows < 2 || columns == 0)
        {
            throw new NumericsArgumentException(
                "Expected at least two rows and one column.", nameof(observations));
        }

        return (rows, columns);
    }

    private static int GetRowCount<T>(
        IReadOnlyList<IReadOnlySeries<T>> columns, [CallerArgumentExpression(nameof(columns))] string? name = null)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(columns, name);

        if (columns.Count == 0)
        {
            throw new NumericsArgumentException("Expected at least one column.", name);
        }

        foreach (var column in columns)
        {
            ArgumentNullException.ThrowIfNull(column, name);
        }

        var rows = columns[0].Count;

        if (columns.Any(column => column.Count != rows))
        {
            throw new NumericsArgumentException("The columns must have the same length.", name);
        }

        return rows < 2
            ? throw new NumericsArgumentException("The columns need at least two values.", name)
            : rows;
    }

    /// <summary>
    /// Holds how far each value lies from the mean of its column, divided by a power of two that brings the largest
    /// near one. A column with a missing value holds NaN, and one whose values are all the same holds zeros.
    /// </summary>
    private readonly ref struct CenteredColumns(
        Span<double> values, int length, int count, bool measureRoundings = false, bool keepSmallOffsets = false)
    {
        private readonly Span<double> _values = values;

        public int Length => length;

        public int Count => count;

        public int[] Exponents { get; } = new int[count];

        // Only covariance restores the original units. Keep the offsets only for columns that lose digits.
        public double[]?[] Offsets { get; } = keepSmallOffsets ? new double[count][] : [];

        // The power of two that the offsets of each column are divided by. Without offsets it is that of the column.
        public int[] OffsetExponents { get; } = keepSmallOffsets ? new int[count] : [];

        /// <summary>
        /// Gets the typical rounding of the values of each column, as a multiple of the column's standard deviation. It
        /// is zero for exact values. It takes another pass over the values, so it is empty unless asked for.
        /// </summary>
        public double[] Roundings { get; } = measureRoundings ? new double[count] : [];

        public Span<double> this[int column] => _values.Slice(column * length, length);

        public void Fill<T>(in ReadOnlyTensorSpan<T> observations, CorrelationMethod method)
            where T : struct, INumber<T>
        {
            using var scratch = new PooledBuffer<T>(length);

            for (var i = 0; i < count; i++)
            {
                Fill(i, TensorViews.ReadLane(observations, [0, i], 0, scratch.Values), method);
            }
        }

        public void Fill<T>(IReadOnlyList<IReadOnlySeries<T>> columns, CorrelationMethod method)
            where T : struct, INumber<T>
        {
            for (var i = 0; i < count; i++)
            {
                Fill(i, columns[i].AsReadOnlySpan(), method);
            }
        }

        /// <summary>
        /// Fills the table from observations that were converted to <see cref="double"/>, one column after the other.
        /// The rounding of a column is that of its original type or of a <see cref="double"/>, whichever is larger.
        /// </summary>
        public void FillConverted<T>(in ReadOnlyTensorSpan<T> observations, ReadOnlySpan<double> columns)
            where T : struct, INumber<T>
        {
            using var scratch = new PooledBuffer<T>(length);
            var step = Math.Max(GetStep<T>(), Epsilon);

            for (var i = 0; i < count; i++)
            {
                Center(i, columns.Slice(i * length, length));
                Roundings[i] = GetRounding(i, TensorViews.ReadLane(observations, [0, i], 0, scratch.Values), step);
            }
        }

        private void Fill<T>(int column, ReadOnlySpan<T> source, CorrelationMethod method)
            where T : struct, INumber<T>
        {
            if (method != CorrelationMethod.Spearman)
            {
                var center = Center(column, source);

                if (measureRoundings)
                {
                    Roundings[column] = GetRounding(column, source, GetStep<T>(), center);
                }

                return;
            }

            using var ranks = new PooledBuffer<double>(length);

            if (Stats.TryGetMeanRanks(source, ranks.Values))
            {
                Center<double>(column, ranks.Values);
            }
            else
            {
                this[column].Fill(double.NaN);
            }
        }

        private SampleCenter<T, double> Center<T>(int column, ReadOnlySpan<T> source)
            where T : struct, INumber<T>
        {
            var center = new SampleCenter<T, double>(source);
            var destination = this[column];
            Exponents[column] = center.Exponent;

            // Scaling can lose digits only below the smallest normal number. Centering can lose a small
            // offset beside the mean. One comparison rules out both for most values. At the origin the
            // offset is exactly zero, even if another value in the column rounds to zero.
            var saveOffsets = keepSmallOffsets && Stats.HasSmallSum(center.MeanOffset, length);
            var checkBelow = keepSmallOffsets
                ? double.MaxNumber(DoubleConstants.SmallestNormal, Stats.SmallOffsetLimit(center.MeanOffset))
                : 0.0;

            for (var i = 0; i < destination.Length; i++)
            {
                var offset = center.GetValue(source[i]);
                destination[i] = offset - center.MeanOffset;
                if (Math.Abs(offset) < checkBelow && source[i] != center.Origin
                    && (center.Underflows(source[i], offset)
                        || Stats.LostSmallOffset(offset, center.MeanOffset, destination[i])))
                {
                    saveOffsets = true;
                }
            }

            if (keepSmallOffsets)
            {
                OffsetExponents[column] = center.Exponent;
            }

            if (saveOffsets)
            {
                var offsets = new double[length];
                if (center.IsBelowResult)
                {
                    // Without their scale these would lose digits, or become zero.
                    for (var i = 0; i < offsets.Length; i++)
                    {
                        offsets[i] = center.GetValue(source[i]);
                    }

                    Offsets[column] = offsets;
                }
                else if (ExactOffsets.TryRead(source, center.Origin, offsets))
                {
                    Offsets[column] = offsets;
                    OffsetExponents[column] = 0;
                }
            }

            return center;
        }

        private double GetRounding<T>(
            int column, ReadOnlySpan<T> source, double step, SampleCenter<T, double>? center = null)
            where T : struct, INumber<T>
        {
            if (step == 0.0)
            {
                return 0.0;
            }

            var largest = 0.0;
            var squares = 0.0;
            var isWhole = true;

            foreach (var value in source)
            {
                var size = Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(value));
                var scaled = center is { IsBelowResult: true } small
                    ? small.GetSmallDistance(value, T.Zero)
                    : double.ScaleB(size, -Exponents[column]);
                largest = Math.Max(largest, size);
                squares += scaled * scaled;
                isWhole &= T.IsInteger(value);
            }

            // Whole numbers are exact up to the size where they get further apart than one. If the source has more
            // digits than the step, the next whole number can round to that size, so a number of that size may not be
            // exact.
            var distance = largest * step;
            if (isWhole && (distance < 2.0 || (distance == 2.0 && step <= GetStep<T>())))
            {
                return 0.0;
            }

            // Rounding moves a value by up to half a step times its size either way. If every distance is equally
            // likely, the standard deviation is the whole range divided by √12.
            return step * Math.Sqrt(squares / 12.0) / PinnedPrimitives.Norm<double>(this[column]);
        }

        /// <summary>
        /// Gets the distance from one to the next number that the type can hold, such as 2⁻⁵² for a
        /// <see cref="double"/> and 2⁻²³ for a <see cref="float"/>. It is zero for whole-number types, and for types
        /// with more digits than a <see cref="double"/>.
        /// </summary>
        private static double GetStep<T>()
            where T : struct, INumber<T>
        {
            var half = T.One / (T.One + T.One);
            var step = half;

            for (var power = 1; power <= 53 && !T.IsZero(step); power++)
            {
                if (T.One + step == T.One)
                {
                    return double.ScaleB(1.0, 1 - power);
                }

                step *= half;
            }

            return 0.0;
        }

        /// <summary>Gets a view with one observation in each row.</summary>
        public ReadOnlyTensorSpan<double> AsTensor()
        {
            return TensorViews.AsMatrix(_values, length, count, 1, length);
        }

        /// <summary>Gets the sum of the products of every two columns, as a symmetric matrix.</summary>
        public double[] GetProducts()
        {
            var products = new double[checked(count * count)];
            Matrix.Gram(
                new ReadOnlyTensorSpan<double>(_values, [count, length]),
                new TensorSpan<double>(products, [count, count]),
                transpose: true);
            return products;
        }
    }
}
