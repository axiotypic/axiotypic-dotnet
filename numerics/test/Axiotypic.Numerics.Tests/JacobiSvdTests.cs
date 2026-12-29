// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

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
    [InlineData("mostly-zero-columns", 512, 128)]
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

    // Relative to the largest singular value. The smallest ones of these have few correct digits or none.
    [Theory]
    [InlineData("similar-columns", 400, 30)]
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

    // Half of the columns are nearly equal and the others are much shorter, so rotations mix the short columns with the
    // differences of the long ones. A difference that comes from one matrix product has the rounding errors of the long
    // columns. Either limit detects the first design. The long columns of the second differ too much for MinPivot, so
    // only MaxGrowth detects it.
    [Theory]
    [InlineData("long-and-short-columns")]
    [InlineData("long-and-very-short-columns")]
    public void ShortColumnsKeepTheirDigitsWhenLongColumnsNearlyCancel(string design)
    {
        const int rows = 400;
        const int count = 30;
        var a = Design(design, rows, count);
        Assert.InRange(Decompose(a, rows, count, inBlocks: true).GetError(a), 0, ColumnTolerance);
        var work = Transpose(a, rows, count);
        var norms = Measure(work, rows, count);
        var before = work.ToArray();
        Assert.False(JacobiSvd.RotateInBlocks(work, rows, norms, null, 1e-15));
        Assert.Equal(before, work);
    }

    // The first two columns have equal lengths and differ only in the third row. The normal equations show that the
    // solution is (1, -1), which depends on that row alone. A sweep subtracts the equal entries exactly.
    [Theory]
    [InlineData(12)]
    [InlineData(32)]
    public void NearlyEqualColumnsKeepTheirDifference(int exponent)
    {
        const int rows = 512;
        const int count = 8;
        var difference = Math.ScaleB(1, -exponent);
        var a = new double[rows * count];
        a[0] = a[1] = 1;
        a[count] = a[count + 1] = 7;
        a[2 * count] = difference;
        a[2 * count + 1] = -difference;
        SetIdentity(a, count, firstRow: 3);
        var b = new double[rows];
        (b[0], b[1], b[2]) = (7, -1, 2 * difference);
        var solution = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, count])).Solve(b);
        for (var j = 0; j < count; j++)
        {
            Assert.Equal(j switch { 0 => 1, 1 => -1, _ => 0 }, solution[j], 1e-12);
        }
    }

    // The products in the first and last rows cancel, and each of the others is less than half a unit in the last place
    // of the first. One running sum would lose all of them, and find columns orthogonal that are not.
    [Fact]
    public void ConvergenceTestCountsManySmallProducts()
    {
        const int rows = 4096;
        const int count = 8;
        const int last = rows - count + 1;
        var length = Math.ScaleB(1, -38);
        var a = new double[rows * count];
        (a[0], a[1]) = (1, length);
        for (var i = 1; i < last; i++)
        {
            (a[i * count], a[i * count + 1]) = (Math.ScaleB(1, -26), length * Math.ScaleB(1, -27));
        }

        (a[last * count], a[last * count + 1]) = (1, -length);
        SetIdentity(a, count, firstRow: last + 1);
        // The tolerance of the convergence test, √4096 ε, and the same again for the error of the sums.
        var left = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, count])).GetU();
        AssertOrthogonal(left, 2 * 64 * Math.ScaleB(1, -52));
    }

    // An intercept and an indicator for the members of one group, with a weight for the rows of each group. A plain sum
    // of so many equal products has an error far above the limit of the convergence test. It changes the lengths too.
    [Theory]
    [InlineData(100_000, 26_000, 1, 1)]
    [InlineData(300_000, 144_000, 1, 1)]
    [InlineData(100_000, 47_000, 0.7, 0.3)]
    [InlineData(100_000, 50_000, 0.7, 0.3)]
    [InlineData(300_000, 156_000, 0.7, 0.3)]
    public void TwoGroupsHaveTheSingularValuesOfTheirCounts(int rows, int members, double weight, double memberWeight)
    {
        var a = new double[2 * rows];
        for (var i = 0; i < rows; i++)
        {
            a[2 * i] = i < members ? memberWeight : weight;
            a[2 * i + 1] = i < members ? memberWeight : 0;
        }

        // The products of the columns are [[b + c, b], [b, b]], with the sum of squares of each group in b and c.
        var b = members * memberWeight * memberWeight;
        var c = (rows - members) * weight * weight;
        var largest = (2 * b + c + Math.Sqrt(c * c + 4 * b * b)) / 2;
        var values = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, 2])).SingularValues;
        Assert.Equal(1, values[0] / Math.Sqrt(largest), 1e-14);
        Assert.Equal(1, values[1] / Math.Sqrt(b * c / largest), 1e-14);
    }

    // Vectors of 128 bits, as on Arm64, add only two entries at a time. Then a few equal rows are enough for that error.
    [Fact]
    public void TenEqualRowsHaveTheSingularValuesOfTheirCounts()
    {
        double[] a = [1, 0, 0, 1, 1, 0, .. Enumerable.Repeat(1.0, 30)];

        // The products of the columns are [[12, 11, 10], [11, 11, 10], [10, 10, 10]]. Its trace is 33, its principal
        // minors of two rows add to 41, and its determinant is 10.
        var values = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [12, 3])).SingularValues;
        var (x, y, z) = (values[0] * values[0], values[1] * values[1], values[2] * values[2]);
        Assert.Equal(33, x + y + z, 1e-13);
        Assert.Equal(41, x * y + x * z + y * z, 1e-13);
        Assert.Equal(10, x * y * z, 1e-13);
    }

    // An intercept and an indicator for each group, with or without the first one. With all of them the columns are
    // dependent. The third design starts with rotations in blocks, and sweeps finish the work.
    [Theory]
    [InlineData(new[] { 2000, 2000, 3000, 3000 }, new[] { 0.5, 0.5, 0.6, 0.1 }, false)]
    [InlineData(new[] { 2000, 3000, 3000, 2000 }, new[] { 0.8, 0.4, 0.7, 0.5 }, true)]
    [InlineData(new[] { 2000, 1000, 2000, 3000, 3000, 2000, 7000 }, new[] { 0.8, 0.2, 0.7, 0.4, 0.4, 0.1, 0.6 }, true)]
    public void GroupsOfEqualRowsHaveOrthogonalVectors(int[] counts, double[] weights, bool everyIndicator)
    {
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(weights);
        var rows = counts.Sum();
        var groups = counts.Length;
        var columns = everyIndicator ? groups + 1 : groups;
        var a = new double[rows * columns];
        var first = 0;
        for (var g = 0; g < groups; g++)
        {
            var indicator = everyIndicator ? g + 1 : g;
            for (var i = first; i < first + counts[g]; i++)
            {
                a[i * columns] = weights[g];
                a[i * columns + indicator] = weights[g];
            }

            first += counts[g];
        }

        // For the sums of squares s of the groups, the squares of the nonzero singular values are the eigenvalues of
        // √s (M Mᵀ) √s. M Mᵀ has determinant 1, or is I + 1 1ᵀ if the columns are dependent.
        var squares = counts.Zip(weights, (count, weight) => count * weight * weight).ToArray();
        var product = squares.Aggregate(everyIndicator ? groups + 1.0 : 1, (value, square) => value * square);
        var sum = 2 * squares.Sum() - (everyIndicator ? 0 : squares[0]);
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, columns]));
        var values = svd.SingularValues[..groups].ToArray();
        Assert.Equal(groups, svd.Rank);
        Assert.Equal(1, values.Aggregate(1.0, (value, sigma) => value * sigma * sigma) / product, 1e-13);
        Assert.Equal(1, values.Sum(sigma => sigma * sigma) / sum, 1e-13);
        AssertOrthogonal(svd.GetU(), Math.Sqrt(rows) * Math.ScaleB(1, -52));
    }

    // The last block of rows can hold a single row, or two.
    [Theory]
    [InlineData(513, 8)]
    [InlineData(514, 8)]
    [InlineData(2049, 16)]
    [InlineData(129, 32)]
    [InlineData(4831, 9)]
    public void TheLastBlockCanBeShort(int rows, int count)
    {
        var a = Design("uniform", rows, count);
        Assert.True(JacobiSvd.IsFasterInBlocks(rows, count));
        var blocks = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(a, [rows, count])).SingularValues;
        var sweeps = Decompose(a, rows, count, inBlocks: false).Values;
        for (var k = 0; k < count; k++)
        {
            Assert.Equal(1, blocks[k] / sweeps[k].Restore(), 1e-13);
        }
    }

    // Products of all the columns take much longer than sweeps that skip the columns of zeros.
    [Fact]
    public void AFewNonzeroColumnsUseSweeps()
    {
        const int rows = 512;
        const int count = 32;
        var a = Design("mostly-zero-columns", rows, count);
        var sweeps = Decompose(a, rows, count, inBlocks: false);
        Assert.NotEqual(sweeps.Left, Decompose(a, rows, count, inBlocks: true).Left);
        Assert.Equal(sweeps.Left, Decompose(a, rows, count, inBlocks: null).Left);
    }

    // The scratch for three square matrices must fit in one array, even if the input does.
    [Theory]
    [InlineData(60_000, 26_754, true)]
    [InlineData(60_000, 26_755, false)]
    public void BlocksNeedRoomForTheirScratch(int rows, int count, bool expected)
    {
        Assert.InRange((long)rows * count, 0, Array.MaxLength);
        Assert.Equal(expected, 3L * count * count <= Array.MaxLength);
        Assert.Equal(expected, JacobiSvd.IsFasterInBlocks(rows, count));
    }

    private static void AssertOrthogonal(NumericMatrix<double> left, double tolerance)
    {
        for (var j = 0; j < left.ColumnCount; j++)
        {
            for (var k = 0; k < j; k++)
            {
                var product = new ExactProductSum();
                for (var i = 0; i < left.RowCount; i++)
                {
                    product.AddProduct(left[i, j], left[i, k]);
                }

                Assert.Equal(0, product.GetSum(), tolerance);
            }
        }
    }

    // Sets the columns after the first two to those of an identity matrix that starts at a row.
    private static void SetIdentity(double[] a, int count, int firstRow)
    {
        for (var j = 2; j < count; j++)
        {
            a[(firstRow + j - 2) * count + j] = 1;
        }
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
                case "mostly-zero-columns":
                    // The others are not next to each other, so that they have to move.
                    for (var j = 0; j < count; j++)
                    {
                        row[j] = j % 8 == 3 ? row[j] : 0;
                    }

                    break;
                case "long-and-very-short-columns":
                    for (var j = 1; j < count; j++)
                    {
                        row[j] = j % 2 == 0 ? row[0] + 2e-3 * row[j] : 1e-4 * row[j];
                    }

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
                    var difference = name == "similar-columns" ? 1e-2 : 1e-6;
                    for (var j = 1; j < count; j++)
                    {
                        row[j] = difference * row[j] + (name != "long-and-short-columns" || j % 2 == 0 ? row[0] : 0);
                    }

                    break;
            }
        }

        return a;
    }

    private static Result Decompose(double[] a, int rows, int count, bool? inBlocks)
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
