// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class DenseOperationReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("dense_operations.json");

    public static TheoryData<string> Products => Names("products");
    public static TheoryData<string> Symmetric => Names("symmetric");
    public static TheoryData<string> General => Names("general");
    public static TheoryData<string> Positive => Names("positive");
    public static TheoryData<string> Triangles => Names("triangular");

    [Theory]
    [MemberData(nameof(Products))]
    public void MatrixAndVectorProductsMatchNumPyAndSciPy(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var test = ReferenceFile.Find(s_data.GetProperty("products"), name);
        if (name.StartsWith("float32", StringComparison.Ordinal))
        {
            ProductsFor<float>(test);
        }
        else
        {
            ProductsFor<double>(test);
        }
    }

    private static void ProductsFor<T>(JsonElement test) where T : struct, IFloatingPointIeee754<T>
    {
        var m = Size(test, "m");
        var k = Size(test, "k");
        var n = Size(test, "n");
        var alpha = T.CreateChecked(test.GetProperty("alpha").GetDouble());
        var beta = T.CreateChecked(test.GetProperty("beta").GetDouble());
        foreach (var left in new[] { false, true })
        {
            var a = Operand<T>(test, "a", m, k, left);
            var x = Array.ConvertAll(Read(test, "x"), T.CreateChecked);
            var y = Array.ConvertAll(Read(test, "y"), T.CreateChecked);
            Matrix.MultiplyVector(a, x, y, alpha, beta, left);
            Check<T>(Read(test, "vector"), y);
            foreach (var right in new[] { false, true })
            {
                var b = Operand<T>(test, "b", k, n, right);
                var c = Padded<T>(test, "c", m, n, out var storage);
                Matrix.Multiply(a, b, c, alpha, beta, left, right);
                Check<T>(Read(test, "product"), Flatten(c));
                CheckPadding(storage, m, n);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Symmetric))]
    public void GramAndSymmetricUpdatesMatchNumPyAndSciPy(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var test = ReferenceFile.Find(s_data.GetProperty("symmetric"), name);
        if (name.StartsWith("float32", StringComparison.Ordinal))
        {
            SymmetricFor<float>(test);
        }
        else
        {
            SymmetricFor<double>(test);
        }
    }

    private static void SymmetricFor<T>(JsonElement test) where T : struct, IFloatingPointIeee754<T>
    {
        var m = Size(test, "m");
        var n = Size(test, "n");
        var transpose = test.GetProperty("transpose").GetBoolean();
        var size = transpose ? m : n;
        var a = Operand<T>(test, "a", m, n, false);
        var gram = new T[size * size];
        Matrix.Gram(a, new TensorSpan<T>(gram, [size, size]), transpose);
        Check<T>(Read(test, "gram"), gram);
        foreach (var triangle in new[] { Triangle.Lower, Triangle.Upper })
        {
            var c = Padded<T>(test, "c", size, size, out var storage);
            for (var i = 0; i < size; i++)
            {
                for (var j = 0; j < size; j++)
                {
                    if (triangle == Triangle.Lower ? i < j : i > j)
                    {
                        c[i, j] = T.NaN;
                    }
                }
            }

            Matrix.SymmetricRankK(a, c, T.CreateChecked(test.GetProperty("alpha").GetDouble()),
                T.CreateChecked(test.GetProperty("beta").GetDouble()), triangle, transpose);
            Check<T>(Read(test, "update"), Flatten(c));
            CheckPadding(storage, size, size);
        }
    }

    [Theory]
    [MemberData(nameof(General))]
    public void BatchedLeastSquaresAndLuMatchNumPyAndSciPy(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("general"), name);
        var m = Size(test, "m");
        var n = Size(test, "n");
        var k = Size(test, "k");
        var a = Operand<double>(test, "a", m, n, false);
        ReadOnlyTensorSpan<double> b = Padded<double>(test, "b", m, k, out _);
        var storage = new double[k * (n + 1)];
        var x = new TensorSpan<double>(storage, [n, k], [n == 1 ? 0 : 1, k == 1 ? 0 : n + 1]);
        var expected = Read(test, "solution");
        foreach (var pivot in new[] { false, true })
        {
            QrFactorization.Create(a, pivot).SolveMany(b, x);
            Check<double>(expected, Flatten(x));
        }

        if (m == n)
        {
            LuFactorization.Create(a).SolveMany(b, x);
            Check<double>(expected, Flatten(x));
        }
    }

    [Theory]
    [MemberData(nameof(Positive))]
    public void CholeskySolvesAndLogDeterminantsMatchNumPyAndSciPy(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("positive"), name);
        var n = Size(test, "n");
        var k = Size(test, "k");
        var a = Operand<double>(test, "a", n, n, false);
        var factor = CholeskyFactorization.Create(a);
        Assert.Equal(test.GetProperty("logdet").GetDouble(), factor.LogDeterminant(), 2e-12);
        ReadOnlyTensorSpan<double> b = Padded<double>(test, "b", n, k, out _);
        var result = new double[n * k];
        var x = new TensorSpan<double>(result, [n, k]);
        factor.SolveMany(b, x);
        Check<double>(Read(test, "solution"), result);
        foreach (var transpose in new[] { false, true })
        {
            factor.SolveLowerMany(b, x, transpose);
            var expected = Read(test, transpose ? "backward" : "forward");
            Check<double>(expected, result);
            var rhs = Read(test, "b");
            var column = Enumerable.Range(0, n).Select(i => rhs[i * k]).ToArray();
            factor.SolveLower(column, column, transpose);
            Check<double>(Enumerable.Range(0, n).Select(i => expected[i * k]).ToArray(), column);
        }
    }

    [Theory]
    [MemberData(nameof(Triangles))]
    public void MultipleTriangularRightHandSidesMatchNumPyAndSciPy(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("triangular"), name);
        var n = Size(test, "n");
        var k = Size(test, "k");
        var a = Operand<double>(test, "a", n, n, false);
        var b = Padded<double>(test, "b", n, k, out var storage);
        Triangular.SolveMany(a, b, b, test.GetProperty("lower").GetBoolean() ? Triangle.Lower : Triangle.Upper,
            test.GetProperty("transpose").GetBoolean(), test.GetProperty("unit").GetBoolean());
        Check<double>(Read(test, "solution"), Flatten(b));
        CheckPadding(storage, n, k);
    }

    private static TheoryData<string> Names(string key) => ReferenceFile.Names(s_data.GetProperty(key));

    private static T[] Flatten<T>(TensorSpan<T> matrix)
    {
        var values = new T[checked((int)matrix.FlattenedLength)];
        matrix.FlattenTo(values);
        return values;
    }

    private static int Size(JsonElement test, string key) => test.GetProperty(key).GetInt32();

    private static double[] Read(JsonElement test, string key) => ReferenceFile.Doubles(test.GetProperty(key));

    private static ReadOnlyTensorSpan<T> Operand<T>(JsonElement test, string key, int rows, int columns, bool transpose)
        where T : struct, IFloatingPointIeee754<T>
    {
        var values = Array.ConvertAll(Read(test, key), T.CreateChecked);
        if (!transpose)
        {
            return new ReadOnlyTensorSpan<T>(values, [rows, columns]);
        }

        var data = new T[values.Length];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                data[j * rows + i] = values[i * columns + j];
            }
        }

        return new ReadOnlyTensorSpan<T>(data, [columns, rows]);
    }

    private static TensorSpan<T> Padded<T>(JsonElement test, string key, int rows, int columns, out T[] storage)
        where T : struct, IFloatingPointIeee754<T>
    {
        var values = Read(test, key);
        storage = new T[rows * (columns + 1)];
        for (var i = 0; i < rows; i++)
        {
            var offset = i * (columns + 1);
            for (var j = 0; j < columns; j++)
            {
                storage[offset + j] = T.CreateChecked(values[i * columns + j]);
            }

            storage[offset + columns] = T.NaN;
        }

        return new TensorSpan<T>(storage, [rows, columns], [rows == 1 ? 0 : columns + 1, columns == 1 ? 0 : 1]);
    }

    private static void CheckPadding<T>(T[] storage, int rows, int columns) where T : IFloatingPointIeee754<T>
    {
        for (var i = 0; i < rows; i++)
        {
            Assert.True(T.IsNaN(storage[i * (columns + 1) + columns]));
        }
    }

    private static void Check<T>(double[] expected, ReadOnlySpan<T> actual) where T : IFloatingPointIeee754<T>
    {
        Assert.Equal(expected.Length, actual.Length);
        // Use a norm-relative absolute tolerance so even solutions of order 1e-120 are checked.
        var tolerance = (typeof(T) == typeof(float) ? 3e-6 : 3e-12) * expected.Max(Math.Abs);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.Equal(expected[i], double.CreateChecked(actual[i]), tolerance);
        }
    }
}
