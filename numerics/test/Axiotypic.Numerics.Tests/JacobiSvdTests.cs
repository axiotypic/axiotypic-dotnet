// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

// JacobiSvd rotates a tall matrix in blocks, and any other matrix one pair of columns at a time.
public sealed class JacobiSvdTests
{
    // The error that remains in a column, relative to the length of the column. See JacobiSvd.MaxGrowth.
    private const double ColumnTolerance = 1e-12;

    [Theory]
    [InlineData("uniform", 300, 40)]
    [InlineData("uniform", 1000, 8)]
    [InlineData("uniform", 128, 64)]
    [InlineData("uniform", 3000, 50)]
    [InlineData("orthogonal", 512, 16)]
    [InlineData("categories", 2000, 51)]
    [InlineData("weighted-categories", 2000, 51)]
    [InlineData("small-rows", 400, 30)]
    [InlineData("units", 400, 30)]
    [InlineData("units-and-small-rows", 400, 30)]
    [InlineData("zero-columns", 400, 30)]
    public void BlocksMatchSweeps(string design, int rows, int count)
    {
        var a = Design(design, rows, count);
        var blocks = Decompose(a, rows, count, inBlocks: true);
        var sweeps = Decompose(a, rows, count, inBlocks: false);
        for (var k = 0; k < count; k++)
        {
            // Relative to each singular value, not to the largest. These columns are far from dependent.
            var (actual, expected) = (blocks.Values[k], sweeps.Values[k]);
            Assert.Equal(expected.Value == 0, actual.Value == 0);
            Assert.True(expected.Value == 0 || Math.Abs(actual.Ratio(expected) - 1) <= 1e-13);
        }

        Assert.Equal(sweeps.GetError(a), blocks.GetError(a), ColumnTolerance);
    }

    // The smallest singular values of these are only rounding errors.
    [Theory]
    [InlineData("repeated-columns", 400, 30)]
    [InlineData("powers", 500, 25)]
    [InlineData("nearly-equal-columns", 400, 30)]
    public void BlocksMatchSweepsForDependentColumns(string design, int rows, int count)
    {
        var a = Design(design, rows, count);
        var blocks = Decompose(a, rows, count, inBlocks: true);
        var sweeps = Decompose(a, rows, count, inBlocks: false);
        var cutoff = rows * Math.ScaleB(1, -52);
        for (var k = 0; k < count; k++)
        {
            var expected = sweeps.Values[k].Ratio(sweeps.Values[0]);
            Assert.Equal(expected, blocks.Values[k].Ratio(sweeps.Values[0]), 1e-13);
            Assert.Equal(expected > cutoff, blocks.Values[k].Ratio(sweeps.Values[0]) > cutoff);
        }

        Assert.Equal(sweeps.GetError(a), blocks.GetError(a), ColumnTolerance);
    }

    // Otherwise the tests above could pass because every matrix goes back to sweeps.
    [Theory]
    [InlineData("uniform", 3000, 50)]
    [InlineData("weighted-categories", 2000, 51)]
    [InlineData("units", 400, 30)]
    [InlineData("nearly-equal-columns", 400, 30)]
    public void BlocksLeaveLittleForSweeps(string design, int rows, int count)
    {
        var work = Transpose(Design(design, rows, count), rows, count);
        var norms = Measure(work, rows, count);
        JacobiSvd.RotateInBlocks(work, rows, norms, null, 1e-15);
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var product = TensorPrimitives.Dot<double>(work.AsSpan(i * rows, rows), work.AsSpan(j * rows, rows));
                Assert.Equal(0, product / (norms[i].Value * norms[j].Value), 1e-8);
            }
        }
    }

    // Half of the columns are nearly equal. Their differences are as short as the other half, so rotations mix the two.
    // A difference that comes from one matrix product has the rounding errors of the long columns.
    [Fact]
    public void ShortColumnsKeepTheirDigitsWhenLongColumnsNearlyCancel()
    {
        const int rows = 400;
        const int count = 30;
        var a = Design("long-and-short-columns", rows, count);
        Assert.InRange(Decompose(a, rows, count, inBlocks: true).GetError(a), 0, ColumnTolerance);
        var work = Transpose(a, rows, count);
        var norms = Measure(work, rows, count);
        var before = work.ToArray();
        Assert.False(JacobiSvd.RotateInBlocks(work, rows, norms, null, 1e-15));
        Assert.Equal(before, work);
    }

    private static double[] Design(string name, int rows, int count)
    {
        var rng = new Pcg64Dxsm(11006);
        var a = new double[rows * count];
        for (var i = 0; i < rows; i++)
        {
            var row = a.AsSpan(i * count, count);
            for (var j = 0; j < count; j++)
            {
                row[j] = 2 * rng.NextDouble() - 1;
            }

            switch (name)
            {
                case "orthogonal":
                    row.Clear();
                    row[i % count] = 1 + i % count;
                    break;
                case "categories" or "weighted-categories":
                    // An intercept, a predictor, and an indicator for each category but the first.
                    var category = i < count ? i : (int)(rng.NextDouble() * (count - 1));
                    var weight = name == "categories" ? 1 : Math.Pow(10, -4 * rng.NextDouble());
                    for (var j = 0; j < count; j++)
                    {
                        row[j] = weight * (j switch { 0 => 1, 1 => row[1], _ => j - 1 == category ? 1 : 0 });
                    }

                    break;
                case "small-rows":
                    TensorPrimitives.Multiply(row, Math.Pow(10, -30 * rng.NextDouble()), row);
                    break;
                case "units" or "units-and-small-rows":
                    var exponent = name == "units" ? 0 : (int)(-100 * rng.NextDouble());
                    for (var j = 0; j < count; j++)
                    {
                        row[j] = Math.ScaleB(row[j], exponent + 211 * j % 900 - 450);
                    }

                    break;
                case "zero-columns":
                    row[0] = row[count / 2] = 0;
                    break;
                case "repeated-columns":
                    row[count / 2] = row[1];
                    row[count - 1] = row[2] - row[3];
                    break;
                case "powers":
                    for (var j = 0; j < count; j++)
                    {
                        row[j] = Math.Pow((i + 1.0) / rows, j);
                    }

                    break;
                case "nearly-equal-columns" or "long-and-short-columns":
                    for (var j = 1; j < count; j++)
                    {
                        row[j] = 1e-6 * row[j] + (name == "nearly-equal-columns" || j % 2 == 0 ? row[0] : 0);
                    }

                    break;
            }
        }

        return a;
    }

    private static Result Decompose(double[] a, int rows, int count, bool inBlocks)
    {
        var left = Transpose(a, rows, count);
        var right = Jacobi.Identity(count);
        var values = JacobiSvd.Decompose(left, rows, count, right, inBlocks);
        var result = new Result(rows, count, left, values, right);
        // Without the right vectors, the singular values must be exactly the same.
        Assert.Equal(values, JacobiSvd.Decompose(Transpose(a, rows, count), rows, count, null, inBlocks));
        return result;
    }

    private static Scaled[] Measure(double[] work, int rows, int count)
        => [.. Enumerable.Range(0, count).Select(j => JacobiSvd.Measure(work.AsSpan(j * rows, rows), 0))];

    private static double[] Transpose(double[] a, int rows, int count)
    {
        var result = new double[a.Length];
        DenseMatrix.Transpose(a, rows, count, result);
        return result;
    }

    private sealed record Result(int Rows, int Count, double[] Left, Scaled[] Values, double[] Right)
    {
        // Checks that the factors have orthogonal columns, and returns the largest error in their product relative to
        // the largest entry of the same column.
        public double GetError(double[] a)
        {
            var nonzero = Values.Count(value => value.Value != 0);
            for (var i = 0; i < Count; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    var expected = i == j ? 1 : 0;
                    Assert.Equal(expected, TensorPrimitives.Dot<double>(Column(Right, i, Count), Column(Right, j, Count)), 1e-13);
                    if (i < nonzero)
                    {
                        var product = TensorPrimitives.Dot<double>(Column(Left, i, Rows), Column(Left, j, Rows));
                        Assert.Equal(expected, product / (Values[i].Value * Values[j].Value), 1e-13);
                    }
                }
            }

            var worst = 0.0;
            for (var j = 0; j < Count; j++)
            {
                var largest = Enumerable.Range(0, Rows).Max(i => Math.Abs(a[i * Count + j]));
                for (var i = 0; i < Rows && largest > 0; i++)
                {
                    var error = -a[i * Count + j] / largest;
                    for (var k = 0; k < nonzero; k++)
                    {
                        error += Left[k * Rows + i] * (Math.ScaleB(Right[k * Count + j], Values[k].Exponent) / largest);
                    }

                    worst = Math.Max(worst, Math.Abs(error));
                }
            }

            return worst;
        }

        private static ReadOnlySpan<double> Column(double[] matrix, int index, int length)
            => matrix.AsSpan(index * length, length);
    }
}
