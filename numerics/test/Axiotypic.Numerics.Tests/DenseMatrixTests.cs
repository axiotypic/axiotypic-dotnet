// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// <see cref="DenseMatrix.Copy"/> reads dense and padded rows as spans and other views element by element.
/// Every layout must give the same copy and reject the same entries.
/// </summary>
public sealed class DenseMatrixTests
{
    public static TheoryData<int, int> Shapes => new()
    {
        { 1, 1 }, { 1, 9 }, { 9, 1 }, { 3, 5 }, { 15, 2 }, { 16, 3 }, { 17, 4 }, { 33, 7 }, { 7, 33 }, { 40, 40 },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryLayoutCopiesTheSameEntriesInEitherOrder(int rows, int columns)
    {
        var logical = Values(rows, columns);
        var expectedRows = logical;
        var expectedColumns = new double[rows * columns];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                expectedColumns[j * rows + i] = logical[i * columns + j];
            }
        }

        foreach (var (layout, data, strides) in Layouts(logical, rows, columns))
        {
            var matrix = new ReadOnlyTensorSpan<double>(data, [rows, columns], strides);
            AssertBits(expectedRows, DenseMatrix.Copy(matrix, rows, columns), layout);
            AssertBits(expectedColumns, DenseMatrix.Copy(matrix, rows, columns, columnMajor: true), layout);
        }
    }

    [Fact]
    public void BroadcastRowsCopyTheSharedRow()
    {
        double[] row = [-0.0, double.Epsilon, 3, double.MaxValue];
        var matrix = new ReadOnlyTensorSpan<double>(row, [3, 4], [0, 1]);
        AssertBits([.. row, .. row, .. row], DenseMatrix.Copy(matrix, 3, 4), "broadcast");
        AssertBits([-0.0, -0.0, -0.0, double.Epsilon, double.Epsilon, double.Epsilon, 3, 3, 3,
            double.MaxValue, double.MaxValue, double.MaxValue],
            DenseMatrix.Copy(matrix, 3, 4, columnMajor: true), "broadcast");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EveryLayoutRejectsANonFiniteEntryAtEveryPosition(double value)
    {
        const int Rows = 5;
        const int Columns = 7;
        for (var position = 0; position < Rows * Columns; position++)
        {
            var logical = Values(Rows, Columns);
            logical[position] = value;
            foreach (var (layout, data, strides) in Layouts(logical, Rows, Columns))
            {
                foreach (var columnMajor in new[] { false, true })
                {
                    var error = Assert.Throws<NumericsArgumentException>(() => DenseMatrix.Copy(
                        new ReadOnlyTensorSpan<double>(data, [Rows, Columns], strides), Rows, Columns, columnMajor,
                        "matrix"));
                    Assert.Equal("matrix", error.ParamName);
                }
            }
        }
    }

    [Fact]
    public void OtherTypesAreConvertedAndCheckedInEveryLayout()
    {
        int[] integers = [1, 2, 0, 3, 4, 0, 5, 6, 0];
        var padded = new ReadOnlyTensorSpan<int>(integers, [3, 2], [3, 1]);
        Assert.Equal([1, 2, 3, 4, 5, 6], DenseMatrix.Copy(padded, 3, 2));
        Assert.Equal([1, 3, 5, 2, 4, 6], DenseMatrix.Copy(padded, 3, 2, columnMajor: true));

        NaFloat<double>[] missing = [1, 2, 3, NaFloat<double>.Na, 5, 6];
        foreach (var strides in new nint[][] { [2, 1], [1, 3] })
        {
            foreach (var columnMajor in new[] { false, true })
            {
                var error = Assert.Throws<NumericsArgumentException>(() => DenseMatrix.Copy(
                    new ReadOnlyTensorSpan<NaFloat<double>>(missing, [3, 2], strides), 3, 2, columnMajor, "matrix"));
                Assert.Equal("matrix", error.ParamName);
            }
        }
    }

    private static double[] Values(int rows, int columns)
    {
        var values = new double[rows * columns];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (i % 5) switch
            {
                0 => -0.0,
                1 => double.Epsilon * (i + 1),
                2 => -double.MaxValue,
                3 => Math.ScaleB(1, -1022),
                _ => i - 0.5,
            };
        }

        return values;
    }

    // Dense, padded with NaN that must not be read, and transposed storage of the same logical matrix.
    private static IEnumerable<(string Layout, double[] Data, nint[] Strides)> Layouts(double[] logical, int rows,
        int columns)
    {
        // A dimension of length one must have stride zero.
        yield return ("dense", logical, Strides(columns, 1));
        var padded = new double[rows * (columns + 2)];
        Array.Fill(padded, double.NaN);
        var transposed = new double[rows * columns];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                padded[i * (columns + 2) + j] = logical[i * columns + j];
                transposed[j * rows + i] = logical[i * columns + j];
            }
        }

        yield return ("padded", padded, Strides(columns + 2, 1));
        yield return ("transposed", transposed, Strides(1, rows));

        nint[] Strides(int rowStride, int columnStride) => [rows == 1 ? 0 : rowStride, columns == 1 ? 0 : columnStride];
    }

    private static void AssertBits(double[] expected, double[] actual, string layout)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(BitConverter.DoubleToInt64Bits(expected[i]) == BitConverter.DoubleToInt64Bits(actual[i]),
                $"{layout} entry {i}: expected {expected[i]}, actual {actual[i]}.");
        }
    }
}
