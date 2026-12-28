// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests <see cref="LuFactorization.Create{T}"/> on each side of 72 pivots, from which it uses blocks of 24 columns. The
/// first takes from 24 to 47, so that a multiple of 24 is left.
/// </summary>
public class LuBlockTests
{
    public static TheoryData<int, int> Shapes => new()
    {
        { 71, 71 }, { 72, 72 }, { 73, 73 }, { 95, 95 }, { 96, 96 }, { 97, 97 }, { 171, 171 },
        // The rows after a block that do not fill a tile of four
        { 98, 96 }, { 99, 96 }, { 101, 96 },
        // Tall and wide
        { 200, 71 }, { 200, 72 }, { 173, 100 }, { 71, 200 }, { 72, 95 }, { 72, 200 }, { 100, 173 },
        // More columns than are copied at a time
        { 101, 700 },
    };

    // Partial pivoting that updates every row after each column. Blocks must not change a single bit of it.
    private static (double[] Packed, int[] Permutation, bool HasZeroPivot) FactorByColumns(double[] matrix, int rows,
        int columns)
    {
        var packed = matrix.ToArray();
        var permutation = Enumerable.Range(0, rows).ToArray();
        var hasZeroPivot = false;
        for (var k = 0; k < Math.Min(rows, columns); k++)
        {
            var pivot = k;
            for (var i = k + 1; i < rows; i++)
            {
                if (Math.Abs(packed[i * columns + k]) > Math.Abs(packed[pivot * columns + k]))
                {
                    pivot = i;
                }
            }

            (permutation[k], permutation[pivot]) = (permutation[pivot], permutation[k]);
            for (var j = 0; j < columns; j++)
            {
                (packed[k * columns + j], packed[pivot * columns + j]) =
                    (packed[pivot * columns + j], packed[k * columns + j]);
            }

            if (packed[k * columns + k] == 0)
            {
                hasZeroPivot = true;
                continue;
            }

            for (var i = k + 1; i < rows; i++)
            {
                var multiplier = packed[i * columns + k] /= packed[k * columns + k];
                for (var j = k + 1; j < columns; j++)
                {
                    packed[i * columns + j] =
                        Math.FusedMultiplyAdd(-multiplier, packed[k * columns + j], packed[i * columns + j]);
                }
            }
        }

        return (packed, permutation, hasZeroPivot);
    }

    private static LuFactorization Create(double[] matrix, int rows, int columns) =>
        LuFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [rows, columns]));

    // Returns whether a pivot is zero.
    private static bool AssertMatchesTheColumns(double[] matrix, int rows, int columns)
    {
        var (packed, permutation, hasZeroPivot) = FactorByColumns(matrix, rows, columns);
        var lu = Create(matrix, rows, columns);
        Assert.Equal(permutation, lu.RowPermutation);
        Assert.Equal(hasZeroPivot, lu.HasZeroPivot);

        // Compare the bits, because Equal does not tell the two zeros apart.
        var count = Math.Min(rows, columns);
        var lower = new double[rows * count];
        var upper = new double[count * columns];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                if (j < i && j < count)
                {
                    lower[i * count + j] = packed[i * columns + j];
                }
                else if (i < count)
                {
                    upper[i * columns + j] = packed[i * columns + j];
                }
            }

            if (i < count)
            {
                lower[i * count + i] = 1;
            }
        }

        Assert.Equal(Array.ConvertAll(lower, BitConverter.DoubleToInt64Bits),
            Array.ConvertAll(lu.GetL().ToRowMajor(), BitConverter.DoubleToInt64Bits));
        Assert.Equal(Array.ConvertAll(upper, BitConverter.DoubleToInt64Bits),
            Array.ConvertAll(lu.GetU().ToRowMajor(), BitConverter.DoubleToInt64Bits));
        return hasZeroPivot;
    }

    private static double[] CreateRandom(int rows, int columns)
    {
        var rng = new Pcg64Dxsm((ulong)(1_000 * rows + columns));
        var matrix = new double[rows * columns];
        foreach (ref var entry in matrix.AsSpan())
        {
            entry = 2 * rng.NextDouble() - 1;
        }

        return matrix;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void BlocksDoNotChangeTheFactorsOrThePermutation(int rows, int columns)
    {
        var matrix = CreateRandom(rows, columns);
        Assert.False(AssertMatchesTheColumns(matrix, rows, columns));

        // Many pivots now have ties, in absolute value too, and many entries are zeros of either sign.
        var ties = Array.ConvertAll(matrix, value => Math.Round(1.4 * value));
        AssertMatchesTheColumns(ties, rows, columns);
    }

    [Theory]
    [InlineData(3, 9)] // Zeros in the first block
    [InlineData(80, 100)] // Zeros in two later blocks
    [InlineData(20, 60)] // Zeros in every column of a block
    [InlineData(119, 119)]
    public void ZeroPivotsLeaveTheRestOfTheirColumnsAlone(int first, int last)
    {
        foreach (var (rows, columns) in new[] { (120, 120), (150, 120), (120, 200) })
        {
            var matrix = CreateRandom(rows, columns);
            for (var i = 0; i < rows; i++)
            {
                matrix.AsSpan(i * columns + first, last - first + 1).Clear();
            }

            Assert.True(AssertMatchesTheColumns(matrix, rows, columns));
        }

        // The rows of a matrix of ones are equal, so every pivot after the first is an exact zero.
        var ones = new double[120 * 120];
        Array.Fill(ones, 1);
        Assert.True(AssertMatchesTheColumns(ones, 120, 120));
    }

    [Fact]
    public void ZeroPivotsKeepTheSignOfAZero()
    {
        // Row 72 has negative zeros. The other pivots subtract 0 × 0 from them, which leaves them alone. The column
        // with a zero pivot would subtract 0 × -1, and make them positive.
        const int n = 98;
        var matrix = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            matrix[i * n + i] = i == 10 ? 0 : 1;
        }

        matrix.AsSpan(10 * n + 73, n - 73).Fill(-1);
        matrix.AsSpan(72 * n + 73, n - 73).Fill(-0.0);
        Assert.True(AssertMatchesTheColumns(matrix, n, n));
        Assert.All(Create(matrix, n, n).GetU().ToRowMajor()[(72 * n + 73)..(73 * n)],
            value => Assert.True(double.IsNegative(value)));
    }

    [Theory]
    [InlineData(72, 72)]
    [InlineData(121, 97)]
    [InlineData(97, 121)]
    [InlineData(200, 200)]
    public void IntegerAndHalfIntegerFactorsAreRecoveredExactly(int rows, int columns)
    {
        // The multipliers are at most a half, so the pivots are the diagonal of U. Every step is exact, however the
        // sums are rounded or split.
        var rng = new Pcg64Dxsm((ulong)rows);
        var count = Math.Min(rows, columns);
        var lower = new double[rows * count];
        var upper = new double[count * columns];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < Math.Min(i, count); j++)
            {
                lower[i * count + j] = (Math.Floor(3 * rng.NextDouble()) - 1) / 2;
            }

            if (i < count)
            {
                lower[i * count + i] = 1;
                upper[i * columns + i] = i % 3 == 0 ? -2 : 4;
                for (var j = i + 1; j < columns; j++)
                {
                    upper[i * columns + j] = Math.Floor(7 * rng.NextDouble()) - 3;
                }
            }
        }

        var permutation = Enumerable.Range(0, rows).ToArray();
        rng.Shuffle(permutation.AsSpan());
        var matrix = new double[rows * columns];
        for (var i = 0; i < rows; i++)
        {
            for (var k = 0; k <= Math.Min(i, count - 1); k++)
            {
                for (var j = k; j < columns; j++)
                {
                    matrix[permutation[i] * columns + j] += lower[i * count + k] * upper[k * columns + j];
                }
            }
        }

        var lu = Create(matrix, rows, columns);
        Assert.Equal(upper, lu.GetU().ToRowMajor());
        Assert.Equal(permutation.AsSpan(0, count), lu.RowPermutation[..count]);
        Assert.False(lu.HasZeroPivot);

        // The rows after the last pivot can be in any order.
        var actual = lu.GetL().ToRowMajor();
        for (var i = 0; i < rows; i++)
        {
            var row = Array.IndexOf(permutation, lu.RowPermutation[i]);
            Assert.Equal(lower.AsSpan(row * count, count), actual.AsSpan(i * count, count));
        }
    }

    [Theory]
    [InlineData(96, 96)]
    [InlineData(97, 150)]
    [InlineData(150, 97)]
    public void AnEntryBeyondTheRangeOfADoubleThrows(int rows, int columns)
    {
        // The factors have the same digits near the largest number, until an entry of U is beyond it.
        var matrix = CreateRandom(rows, columns);
        AssertMatchesTheColumns(Array.ConvertAll(matrix, value => Math.ScaleB(value, 1020)), rows, columns);

        var large = Array.ConvertAll(matrix, value => value * double.MaxValue);
        Assert.Contains(FactorByColumns(large, rows, columns).Packed, value => !double.IsFinite(value));
        Assert.Throws<OverflowException>(() => Create(large, rows, columns));

        // Only the last entry overflows. A block of columns updates it with a tile, or with the rows left over.
        var last = new double[rows * columns];
        for (var i = 0; i < Math.Min(rows, columns); i++)
        {
            last[i * columns + i] = 1;
        }

        last[columns - 1] = -double.MaxValue;
        last[^1] = double.MaxValue;
        last[(rows - 1) * columns] = 1;
        Assert.Throws<OverflowException>(() => Create(last, rows, columns));
    }
}
