// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class SparseMatrixReferenceTests
{
    private static readonly JsonElement s_matrices = ReferenceFile.Load("sparse_matrices.json").GetProperty("matrices");

    public static TheoryData<string> Matrices => ReferenceFile.Names(s_matrices);

    [Theory]
    [MemberData(nameof(Matrices))]
    public void EntriesSelectionAndScalingMatchSciPy(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Run(name, CheckEntries<float>, CheckEntries<double>);
    }

    [Theory]
    [MemberData(nameof(Matrices))]
    public void ProductsMatchSciPy(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Run(name, CheckProducts<float>, CheckProducts<double>);
    }

    private static void Run(string name, Action<JsonElement> single, Action<JsonElement> twice)
    {
        var test = ReferenceFile.Find(s_matrices, name);
        (name.StartsWith("float32", StringComparison.Ordinal) ? single : twice)(test);
    }

    private static void CheckEntries<T>(JsonElement test) where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = Create<T>(test);
        Assert.Equal(Size(test, "m"), matrix.RowCount);
        Assert.Equal(Size(test, "n"), matrix.ColumnCount);
        CheckMatrix(test, "offsets", "indices", "sums", matrix);

        var copy = SparseMatrix.FromCompressedRows(matrix.RowCount, matrix.ColumnCount, Indices(test, "offsets"),
            Indices(test, "indices"), Read<T>(test, "sums"));
        CheckMatrix(test, "offsets", "indices", "sums", copy);

        CheckMatrix(test, "selectedOffsets", "selectedIndices", "selectedValues",
            matrix.SelectRows(Indices(test, "selected")));

        var scaled = matrix.ScaleColumns(Read<T>(test, "factors"));
        Check(ReferenceFile.Doubles(test.GetProperty("scaled")), Dense(scaled));
        CheckMatrix(test, "offsets", "indices", "sums",
            SparseMatrix.FromDense(new ReadOnlyTensorSpan<T>(Dense(matrix), [matrix.RowCount, matrix.ColumnCount])));
    }

    private static void CheckProducts<T>(JsonElement test) where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = Create<T>(test);
        var (m, n, k) = (matrix.RowCount, matrix.ColumnCount, Size(test, "k"));
        var alpha = T.CreateChecked(test.GetProperty("alpha").GetDouble());
        var beta = T.CreateChecked(test.GetProperty("beta").GetDouble());
        foreach (var transpose in new[] { false, true })
        {
            var (rows, inner) = transpose ? (n, m) : (m, n);
            var input = Read<T>(test, transpose ? "left" : "right");
            var previous = Read<T>(test, transpose ? "tall" : "wide");
            var expected = ReferenceFile.Doubles(test.GetProperty(transpose ? "transposed" : "product"));

            var output = (T[])previous.Clone();
            Matrix.Multiply(matrix, new ReadOnlyTensorSpan<T>(input, [inner, k]), new TensorSpan<T>(output, [rows, k]),
                alpha, beta, transpose);
            Check(expected, output);

            // Views stored by columns, with a gap after each column.
            var columns = Enumerable.Repeat(T.NaN, (inner + 1) * k).ToArray();
            var results = Enumerable.Repeat(T.NaN, (rows + 1) * k).ToArray();
            for (var j = 0; j < k; j++)
            {
                for (var i = 0; i < inner; i++)
                {
                    columns[j * (inner + 1) + i] = input[i * k + j];
                }

                for (var i = 0; i < rows; i++)
                {
                    results[j * (rows + 1) + i] = previous[i * k + j];
                }
            }

            Matrix.Multiply(matrix, ByColumns<T>(columns, inner, k), ByColumns<T>(results, rows, k), alpha, beta,
                transpose);
            Check(expected, Enumerable.Range(0, rows * k).Select(e => results[e % k * (rows + 1) + e / k]).ToArray());
            Assert.All(Enumerable.Range(0, k), j => Assert.True(T.IsNaN(results[j * (rows + 1) + rows])));

            // One column of the same product.
            var vector = new T[rows + 1];
            vector[rows] = T.NaN;
            for (var i = 0; i < rows; i++)
            {
                vector[i] = previous[i * k];
            }

            Matrix.MultiplyVector(matrix, columns.AsSpan(0, inner), vector, alpha, beta, transpose);
            Check(expected.Where((_, e) => e % k == 0).ToArray(), vector.AsSpan(0, rows), expected.Max(Math.Abs));
            Assert.True(T.IsNaN(vector[rows]));
        }
    }

    private static TensorSpan<T> ByColumns<T>(T[] values, int rows, int columns)
        => new(values, [rows, columns], [rows == 1 ? 0 : 1, columns == 1 ? 0 : rows + 1]);

    private static SparseMatrix<T> Create<T>(JsonElement test) where T : struct, IFloatingPointIeee754<T>
        => SparseMatrix.FromCoordinates(Size(test, "m"), Size(test, "n"), Indices(test, "rows"),
            Indices(test, "columns"), Read<T>(test, "values"));

    private static int Size(JsonElement test, string key) => test.GetProperty(key).GetInt32();

    private static int[] Indices(JsonElement test, string key)
        => [.. test.GetProperty(key).EnumerateArray().Select(e => e.GetInt32())];

    private static T[] Read<T>(JsonElement test, string key) where T : IFloatingPointIeee754<T>
        => Array.ConvertAll(ReferenceFile.Doubles(test.GetProperty(key)), T.CreateChecked);

    private static T[] Dense<T>(SparseMatrix<T> matrix) where T : struct, IFloatingPointIeee754<T>
    {
        var values = new T[matrix.RowCount * matrix.ColumnCount];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = matrix[i / matrix.ColumnCount, i % matrix.ColumnCount];
        }

        return values;
    }

    private static void CheckMatrix<T>(JsonElement test, string offsets, string indices, string values,
        SparseMatrix<T> matrix) where T : struct, IFloatingPointIeee754<T>
    {
        Assert.Equal(Indices(test, offsets), matrix.RowOffsets);
        Assert.Equal(Indices(test, indices), matrix.ColumnIndices);
        Assert.Equal(matrix.Values.Length, matrix.StoredCount);
        Check(ReferenceFile.Doubles(test.GetProperty(values)), matrix.Values);
    }

    // The tolerance of the dense products, which is relative to the largest expected value.
    private static void Check<T>(double[] expected, ReadOnlySpan<T> actual, double? scale = null)
        where T : IFloatingPointIeee754<T>
    {
        Assert.Equal(expected.Length, actual.Length);
        var tolerance = (typeof(T) == typeof(float) ? 3e-6 : 3e-12) * (scale ?? expected.Select(Math.Abs).DefaultIfEmpty().Max());
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.Equal(expected[i], double.CreateChecked(actual[i]), tolerance);
        }
    }
}
