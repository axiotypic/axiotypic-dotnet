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
    [InlineData("similar-columns", 400, 30)]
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

    // The first two columns are (1, 7, d) and (1, 7, -d), and the others are columns of the identity. The right side is
    // the first column minus the second, plus (7, -1, 0), which is orthogonal to every column. Every number is exact.
    [Theory]
    [InlineData(32)]
    [InlineData(28)]
    [InlineData(24)]
    [InlineData(16)]
    [InlineData(8)]
    public void ColumnsOfOneLengthThatNearlyCancelKeepTheSolution(int exponent)
    {
        const int rows = 512;
        const int count = 8;
        var difference = Math.ScaleB(1, -exponent);
        var a = new double[rows * count];
        a[0] = a[1] = 1;
        a[count] = a[count + 1] = 7;
        a[2 * count] = difference;
        a[2 * count + 1] = -difference;
        for (var j = 2; j < count; j++)
        {
            a[(j + 1) * count + j] = 1;
        }

        var right = new double[rows];
        (right[0], right[1], right[2]) = (7, -1, 2 * difference);
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, count]));
        Assert.Equal(count, svd.Rank);
        double[] expected = [1, -1, 0, 0, 0, 0, 0, 0];
        var solution = svd.Solve(right);
        for (var j = 0; j < count; j++)
        {
            Assert.Equal(expected[j], solution[j], 1e-9);
        }
    }

    // In the product of the first two columns, each middle term is half of the last digit of the first term, and the last
    // term cancels the first. A single sum loses every middle term, so the columns look orthogonal but are not.
    [Fact]
    public void ALongSumDoesNotHideACorrelation()
    {
        const int rows = 4096;
        const int count = 8;
        const int middle = 4088;
        var small = Math.ScaleB(1, -38);
        var a = new double[rows * count];
        (a[0], a[1]) = (1, small);
        for (var i = 1; i <= middle; i++)
        {
            a[i * count] = Math.ScaleB(1, -26);
            a[i * count + 1] = small * Math.ScaleB(1, -27);
        }

        (a[(middle + 1) * count], a[(middle + 1) * count + 1]) = (1, -small);
        for (var j = 2; j < count; j++)
        {
            a[(middle + j) * count + j] = 1;
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, count]));
        var left = Transpose(svd.GetU(), rows, count);
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var product = SpectralProduct.ExactDot(left.AsSpan(i * rows, rows), left.AsSpan(j * rows, rows));
                // The tolerance of the sweeps for this many rows.
                Assert.Equal(0, product.Restore(), Math.ScaleB(64, -52));
            }
        }
    }

    // In each of these, one row is left over after the blocks of rows or after the sums in a block.
    [Theory]
    [InlineData(4097, 8)]
    [InlineData(513, 8)]
    [InlineData(2049, 16)]
    [InlineData(257, 128)]
    [InlineData(129, 32)]
    public void OneRowCanBeLeftOver(int rows, int count)
    {
        Assert.True(JacobiSvd.IsFasterInBlocks(rows, count));
        var a = Design("uniform", rows, count);
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, count]));
        var expected = Decompose(a, rows, count, inBlocks: false).Values;
        for (var k = 0; k < count; k++)
        {
            Assert.Equal(1, svd.SingularValues[k] / expected[k].Restore(), 1e-13);
        }
    }

    // Only the nonzero columns count for the choice. Sweeps skip the others, but a matrix product would not.
    [Fact]
    public void FewNonzeroColumnsUseSweeps()
    {
        const int rows = 2048;
        const int count = 128;
        var a = Design("uniform", rows, count);
        for (var i = 0; i < a.Length; i++)
        {
            a[i] = i % count % 32 == 5 ? a[i] : 0;
        }

        // Blocks round differently, so equal digits show which method ran.
        var sweeps = Decompose(a, rows, count, inBlocks: false).Values;
        Assert.NotEqual(sweeps, Decompose(a, rows, count, inBlocks: true).Values);
        Assert.Equal(sweeps, JacobiSvd.Decompose(Transpose(a, rows, count), rows, count, null));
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
                case "similar-columns" or "nearly-equal-columns" or "long-and-short-columns":
                    var difference = name == "similar-columns" ? 1e-3 : 1e-6;
                    for (var j = 1; j < count; j++)
                    {
                        row[j] = difference * row[j] + (name != "long-and-short-columns" || j % 2 == 0 ? row[0] : 0);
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
