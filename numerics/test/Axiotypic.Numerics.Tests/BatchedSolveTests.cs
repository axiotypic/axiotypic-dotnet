// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class BatchedSolveTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(67)]
    public void PivotedSolvesRestoreEachColumnInPlaceAndPreservePadding(int count)
    {
        // LU cycles the rows. QR moves the largest column to the front.
        var matrix = new ReadOnlyTensorSpan<double>([0, 0, 4, 2, 0, 0, 0, 3, 0], [3, 3]);
        var lu = LuFactorization.Create(matrix);
        var qr = QrFactorization.Create(matrix, pivotColumns: true);
        Assert.Equal([1, 2, 0], lu.RowPermutation.ToArray());
        Assert.Equal(2, qr.ColumnPermutation[0]);
        var pitch = count + 1;
        var data = new double[3 * pitch];
        foreach (var useQr in new[] { false, true })
        {
            Array.Fill(data, double.NaN);
            var view = new TensorSpan<double>(data, [3, count], [pitch, count == 1 ? 0 : 1]);
            for (var j = 0; j < count; j++)
            {
                view[0, j] = 4 * (j % 7);
                view[1, j] = 2 * (j + 1);
                view[2, j] = -3 * j;
            }

            if (useQr)
            {
                qr.SolveMany(view, view);
            }
            else
            {
                lu.SolveMany(view, view);
            }

            for (var j = 0; j < count; j++)
            {
                Assert.Equal(j + 1, view[0, j], 1e-12);
                Assert.Equal(-j, view[1, j], 1e-12);
                Assert.Equal(j % 7, view[2, j], 1e-12);
            }

            for (var i = 0; i < 3; i++)
            {
                Assert.True(double.IsNaN(data[i * pitch + count]));
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TallQrMinimizesEachResidualWithIndependentStrides(bool pivot)
    {
        // Add residuals proportional to (1, 0, -1, 0), orthogonal to both columns.
        var design = new ReadOnlyTensorSpan<int>([1, 4, 1, -4, 1, 4, 1, -4], [4, 2]);
        var qr = QrFactorization.Create(design, pivotColumns: pivot);
        const int count = 65;
        var input = new double[6 * count];
        var result = new double[4 * count];
        Array.Fill(input, double.NaN);
        Array.Fill(result, double.NaN);
        var b = new TensorSpan<double>(input, [4, count], [1, 6]);
        var x = new TensorSpan<double>(result, [2, count], [2 * count, 2]);
        for (var j = 0; j < count; j++)
        {
            var a = j - 7;
            var slope = j % 5;
            b[0, j] = a + 4 * slope + j;
            b[1, j] = a - 4 * slope;
            b[2, j] = a + 4 * slope - j;
            b[3, j] = a - 4 * slope;
        }

        var original = input.ToArray();
        qr.SolveMany(b, x);
        Assert.Equal(original, input);
        for (var j = 0; j < count; j++)
        {
            Assert.Equal(j - 7, x[0, j], 1e-12);
            Assert.Equal(j % 5, x[1, j], 1e-12);
            Assert.True(double.IsNaN(result[2 * j + 1]));
            Assert.True(double.IsNaN(result[2 * (count + j) + 1]));
        }
    }

    [Fact]
    public void CholeskySolvesWithTheStoredFactorInBothDirections()
    {
        // L has rows (2, 0, 0), (1, 3, 0), (-1, 2, 3).
        double[] data = [4, 2, -2, 2, 10, 5, -2, 5, 14];
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(data, [3, 3]));
        Array.Clear(data);
        factor.GetL().AsTensorSpan().Clear();
        // Column-major right-hand sides include a zero column and a signed column.
        double[] rhs = [2, 37, 50, 0, 0, 0, -4, 4, 20];
        var b = new ReadOnlyTensorSpan<double>(rhs, [3, 3], [1, 3]);
        double[] output = new double[9];
        var x = new TensorSpan<double>(output, [3, 3], [1, 3]);
        factor.SolveLowerMany(b, x);
        Assert.Equal<double[]>([1, 12, 9, 0, 0, 0, -2, 2, 14.0 / 3], output);
        factor.SolveLowerMany(x, x, transpose: true);
        var expected = new double[] { 1, 2, 3, 0, 0, 0, -1.0 / 27, -10.0 / 27, 14.0 / 9 };
        for (var i = 0; i < output.Length; i++)
        {
            Assert.Equal(expected[i], output[i], 1e-14);
        }

        var inPlace = new TensorSpan<double>(rhs, [3, 3], [1, 3]);
        factor.SolveMany(inPlace, inPlace);
        Assert.Equal(output, rhs);

        double[] vector = [2, 37, 50, 51];
        factor.SolveLower(vector.AsSpan(0, 3), vector.AsSpan(1));
        Assert.Equal<double[]>([2, 1, 12, 9], vector);
        factor.SolveLower(vector.AsSpan(1), vector, transpose: true);
        Assert.Equal<double[]>([1, 2, 3, 9], vector);
    }

    [Theory]
    [InlineData(Triangle.Lower, false)]
    [InlineData(Triangle.Lower, true)]
    [InlineData(Triangle.Upper, false)]
    [InlineData(Triangle.Upper, true)]
    public void TriangularReadsOnlyTheRequestedEntries(Triangle triangle, bool transpose)
    {
        var entries = new double[4];
        Array.Fill(entries, double.NaN);
        entries[triangle == Triangle.Lower ? 2 : 1] = 2;
        var matrix = new ReadOnlyTensorSpan<double>(entries, [2, 2]);
        double[] data = [3, 8, -1, 2];
        var rhs = new TensorSpan<double>(data, [2, 2]);
        Triangular.SolveMany(matrix, rhs, rhs, triangle, transpose, unitDiagonal: true);
        if ((triangle == Triangle.Lower) != transpose)
        {
            Assert.Equal<double[]>([3, 8, -7, -14], data);
        }
        else
        {
            Assert.Equal<double[]>([5, 4, -1, 2], data);
        }
    }

    [Theory]
    [InlineData(Triangle.Lower)]
    [InlineData(Triangle.Upper)]
    public void IdenticalColumnsHaveIdenticalSolutionsAcrossAPanelBoundary(Triangle triangle)
    {
        // A transposed solve of order nine could take its single-vector row sweep for the one-column tail
        // after a full panel. That sweep adds a backward solve's terms in reverse, and these terms do not
        // cancel the same way in both orders.
        const int order = 9;
        var entries = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            entries[(i * order) + i] = 1;
        }

        var lower = triangle == Triangle.Lower;
        double[] couplings = [1e16, -1e16, 1];
        for (var k = 0; k < couplings.Length; k++)
        {
            // The first unknown that a backward or forward solve finds last depends on the next three.
            var (row, col) = lower ? (k + 1, 0) : (order - k - 2, order - 1);
            entries[(row * order) + col] = couplings[k];
        }

        var matrix = new ReadOnlyTensorSpan<double>(entries, [order, order]);
        const int count = SolvePanels.MaxWidth + 1;
        double[] column = lower ? [3, 1, 1, 1, 0, 0, 0, 0, 0] : [0, 0, 0, 0, 0, 1, 1, 1, 3];
        var data = new double[order * count];
        for (var i = 0; i < order; i++)
        {
            data.AsSpan(i * count, count).Fill(column[i]);
        }

        var rhs = new TensorSpan<double>(data, [order, count]);
        Triangular.SolveMany(matrix, rhs, rhs, triangle, transpose: true);
        for (var i = 0; i < order; i++)
        {
            var solved = data.AsSpan(i * count, count).ToArray();
            Assert.All(solved, value => Assert.Equal(solved[0], value));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtremeRowRecoveryUsesTheCorrectRightHandSide(bool transpose)
    {
        // The first three products overflow before cancellation in the first column.
        // The fourth contributes one there and zero in the other columns.
        var g = Math.ScaleB(1, 1023);
        var d = Math.ScaleB(1, -1000);
        double[] data =
        [
            1, 0, 0, 0, 0,
            0, 1, 0, 0, 0,
            0, 0, 1, 0, 0,
            0, 0, 0, 1, 0,
            g, g, -g, d, 1,
        ];
        ReadOnlySpan<nint> strides = transpose ? [1, 5] : [5, 1];
        var a = new ReadOnlyTensorSpan<double>(data, [5, 5], strides);
        double[] rhs = [1, 0, 0, 1, 0, 0, 2, 0, 0, 1 / d, 0, 0, 0, 7, 0];
        var b = new TensorSpan<double>(rhs, [5, 3]);
        Triangular.SolveMany(a, b, b, transpose ? Triangle.Upper : Triangle.Lower, transpose);
        Assert.Equal<double[]>([-1, 7, 0], rhs[^3..]);

        var tiny = new ReadOnlyTensorSpan<double>([1, 0, d, d], [2, 2]);
        double[] subnormal = [double.Epsilon, 3 * double.Epsilon, 1, 0, 0, 0];
        b = new TensorSpan<double>(subnormal, [2, 3]);
        Triangular.SolveMany(tiny, b, b, Triangle.Lower);
        Assert.Equal<double[]>([-double.Epsilon, -3 * double.Epsilon, -1], subnormal[3..]);
    }

    [Theory]
    [InlineData(Triangle.Lower, false)]
    [InlineData(Triangle.Lower, true)]
    [InlineData(Triangle.Upper, false)]
    [InlineData(Triangle.Upper, true)]
    public void EachColumnTakesItsProductsInOrderWithOneRoundingEach(Triangle triangle, bool transpose)
    {
        // Two to 33 columns need whole strips, single vectors and single columns, for vectors of any width.
        var random = new Pcg64Dxsm(20261);
        var forward = (triangle == Triangle.Lower) != transpose;
        foreach (var order in new[] { 2, 4, 5, 6, 17 })
        {
            var entries = new double[order * order];
            for (var i = 0; i < entries.Length; i++)
            {
                entries[i] = i % (order + 1) == 0 ? 1 + random.NextDouble() : random.NextDouble() - 0.5;
            }

            // The other storage has a gap after each entry, so no row is a span.
            var spread = new double[2 * entries.Length];
            Array.Fill(spread, double.NaN);
            for (var i = 0; i < entries.Length; i++)
            {
                spread[2 * i] = entries[i];
            }

            for (var count = 2; count <= SolvePanels.MaxWidth + 1; count++)
            {
                var rhs = new double[order * count];
                foreach (ref var value in rhs.AsSpan())
                {
                    value = random.NextDouble() - 0.5;
                }

                foreach (var unitDiagonal in new[] { false, true })
                {
                    var expected = rhs.ToArray();
                    for (var column = 0; column < count; column++)
                    {
                        for (var step = 0; step < order; step++)
                        {
                            var i = forward ? step : order - 1 - step;
                            var sum = expected[i * count + column];
                            for (var j = forward ? 0 : i + 1; j < (forward ? i : order); j++)
                            {
                                var entry = entries[transpose ? j * order + i : i * order + j];
                                sum = Math.FusedMultiplyAdd(-entry, expected[j * count + column], sum);
                            }

                            expected[i * count + column] = unitDiagonal ? sum : sum / entries[i * (order + 1)];
                        }
                    }

                    var b = new ReadOnlyTensorSpan<double>(rhs, [order, count]);
                    var actual = new double[rhs.Length];
                    var x = new TensorSpan<double>(actual, [order, count]);
                    Triangular.SolveMany(new ReadOnlyTensorSpan<double>(entries, [order, order]), b, x, triangle,
                        transpose, unitDiagonal);
                    Assert.Equal(expected, actual);

                    Array.Clear(actual);
                    Triangular.SolveMany(new ReadOnlyTensorSpan<double>(spread, [order, order], [2 * order, 2]), b, x,
                        triangle, transpose, unitDiagonal);
                    Assert.Equal(expected, actual);
                }
            }
        }
    }

    [Theory]
    [InlineData(Triangle.Lower)]
    [InlineData(Triangle.Upper)]
    public void EveryColumnOfAWidePanelRecoversAnExtremeRow(Triangle triangle)
    {
        // As above, the last row to solve has products that overflow before they cancel. Every third column needs the
        // exact sum, wherever it is in a strip. An upper triangle holds the rows and columns in reverse.
        const int order = 6;
        const int count = 31;
        var g = Math.ScaleB(1, 1023);
        var d = Math.ScaleB(1, -1000);
        double[] last = [g, g, -g, d, 0];
        double[] extreme = [1, 1, 2, 1 / d, 0, 0];
        double[] ordinary = [0, 0, 0, 0, 3, 7];
        var data = new double[order * order];
        var rhs = new double[order * count];
        for (var i = 0; i < order; i++)
        {
            var row = triangle == Triangle.Lower ? i : order - 1 - i;
            data[row * (order + 1)] = 1;
            for (var j = 0; j < count; j++)
            {
                rhs[row * count + j] = j % 3 == 1 ? extreme[i] : ordinary[i];
            }

            if (i < last.Length)
            {
                data[triangle == Triangle.Lower ? (order - 1) * order + i : row] = last[i];
            }
        }

        var b = new TensorSpan<double>(rhs, [order, count]);
        Triangular.SolveMany(new ReadOnlyTensorSpan<double>(data, [order, order]), b, b, triangle);
        for (var j = 0; j < count; j++)
        {
            Assert.Equal(j % 3 == 1 ? -1 : 7, b[triangle == Triangle.Lower ? order - 1 : 0, j]);
        }
    }

    [Theory]
    [InlineData(Triangle.Lower, false)]
    [InlineData(Triangle.Lower, true)]
    [InlineData(Triangle.Upper, false)]
    [InlineData(Triangle.Upper, true)]
    public void AZeroSumIsRecoveredOnlyIfAProductHasNoZeroFactor(Triangle triangle, bool transpose)
    {
        // Only the last equation has terms. Its diagonal is -2⁻¹⁰⁰⁰. In double precision each of its sums is zero.
        const int order = 5;
        const int count = 5;
        var tiny = Math.ScaleB(1, -600);
        double[] last = [-0.0, tiny, 1, 1, Math.ScaleB(-1, -1000)];
        double[][] columns =
        [
            [3, 0, 0, 0, 0], // Every product has a zero factor.
            [0, tiny, 0, 0, 0], // The product 2⁻¹²⁰⁰ underflows.
            [3, tiny, 1, -1, 0], // The same product is beside two that cancel.
            [0, 0, 1, -1, Math.ScaleB(1, -80)], // The right-hand side is lost when one is subtracted from it.
            [3, 0, 1, -1, 0], // The exact sum is zero.
        ];
        double[] expected = [0, Math.ScaleB(1, -200), Math.ScaleB(1, -200), Math.ScaleB(-1, 920), 0];

        var forward = (triangle == Triangle.Lower) != transpose;
        var data = new double[order * order];
        var rhs = new double[order * count];
        for (var i = 0; i < order; i++)
        {
            var (row, final) = forward ? (i, order - 1) : (order - 1 - i, 0);
            data[row * (order + 1)] = 1;
            data[transpose ? row * order + final : final * order + row] = last[i];
            for (var j = 0; j < count; j++)
            {
                rhs[row * count + j] = columns[j][i];
            }
        }

        var b = new TensorSpan<double>(rhs, [order, count]);
        Triangular.SolveMany(new ReadOnlyTensorSpan<double>(data, [order, order]), b, b, triangle, transpose);
        for (var j = 0; j < count; j++)
        {
            Assert.Equal(expected[j], b[forward ? order - 1 : 0, j]);
            Assert.False(double.IsNegative(expected[j] == 0 ? b[forward ? order - 1 : 0, j] : 0));
        }
    }

    [Theory]
    [InlineData(Triangle.Lower, false)]
    [InlineData(Triangle.Lower, true)]
    [InlineData(Triangle.Upper, false)]
    [InlineData(Triangle.Upper, true)]
    public void ASparsePanelMatchesTheSolvesOfItsColumns(Triangle triangle, bool transpose)
    {
        // A panel of one column has no shortcut for zeros. Small whole numbers often cancel exactly, and the powers of
        // two put many products and quotients outside the range of a double.
        var random = new Pcg64Dxsm(20262);
        double[] scales = [1, 1, 1, 1, Math.ScaleB(1, -600), Math.ScaleB(1, 500)];
        var (solved, overflowed, lost) = (0, 0, 0);
        for (var trial = 0; trial < 400; trial++)
        {
            var order = random.NextInt32(2, 40);
            var width = random.NextInt32(2, SolvePanels.MaxWidth + 1);
            var matrix = new double[order * order];
            for (var i = 0; i < matrix.Length; i++)
            {
                matrix[i] = CreateEntry(i % (order + 1) == 0 ? 1 : 0.1);
            }

            var rhs = Enumerable.Range(0, order * width).Select(_ => CreateEntry(0.1)).ToArray();
            var view = new ReadOnlyTensorSpan<double>(matrix, [order, order]);
            var expected = new double[rhs.Length];
            var expectedLost = new bool[width];
            var column = new double[order];
            var overflows = false;
            for (var j = 0; j < width && !overflows; j++)
            {
                for (var i = 0; i < order; i++)
                {
                    column[i] = rhs[i * width + j];
                }

                try
                {
                    Triangular.SubstitutePanel(view, column, 1, triangle, transpose,
                        underflowed: expectedLost.AsSpan(j, 1));
                }
                catch (OverflowException)
                {
                    overflows = true;
                }

                for (var i = 0; i < order; i++)
                {
                    expected[i * width + j] = column[i];
                }
            }

            if (overflows)
            {
                overflowed++;
                Assert.Throws<OverflowException>(() => Triangular.SubstitutePanel(
                    new ReadOnlyTensorSpan<double>(matrix, [order, order]), rhs, width, triangle, transpose));
                continue;
            }

            solved++;
            var actualLost = new bool[width];
            Triangular.SubstitutePanel(view, rhs, width, triangle, transpose, underflowed: actualLost);
            Assert.Equal(expectedLost, actualLost);
            Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), rhs.Select(BitConverter.DoubleToInt64Bits));
            lost += actualLost.Count(value => value);
        }

        Assert.True(solved >= 40 && overflowed >= 40 && lost >= 40, $"{solved} solved, {overflowed} not, {lost} lost");

        double CreateEntry(double density)
        {
            // The sign of a zero is random too.
            var sign = random.NextInt32(2) == 0 ? -1.0 : 1.0;
            var isZero = random.NextDouble() >= density;
            return isZero ? 0 * sign : sign * random.NextInt32(1, 3) * scales[random.NextInt32(scales.Length)];
        }
    }

    [Fact]
    public void EqualColumnsUseTheSameArithmeticAcrossPanelBoundaries()
    {
        // Subtracting the first term cancels the right-hand side exactly. Adding the
        // terms in a separate dot product first would round away two units.
        const int count = 65;
        var large = Math.ScaleB(1, 56);
        var matrix = new ReadOnlyTensorSpan<double>([1, 0, 0, 0, 1, 0, large, 18, 1], [3, 3]);
        var rhs = new ReadOnlyTensorSpan<double>([1, 1, large], [3, count], [1, 0]);
        var x = new TensorSpan<double>(new double[3 * count], [3, count]);
        Triangular.SolveMany(matrix, rhs, x, Triangle.Lower);
        for (var j = 0; j < count; j++)
        {
            Assert.Equal(-18, x[2, j]);
        }

        var single = new TensorSpan<double>(new double[] { 1, 1, large }, [3, 1]);
        Triangular.SolveMany(matrix, single, single, Triangle.Lower);
        Assert.Equal(-18, single[2, 0]);
    }

    [Fact]
    public void EmptyBatchesHaveTheRequiredRowCount()
    {
        var matrix = new ReadOnlyTensorSpan<int>([2, 1, 1, 2], [2, 2]);
        var empty = new TensorSpan<double>(Array.Empty<double>(), [2, 0]);
        Triangular.SolveMany(matrix, empty, empty, Triangle.Lower);
        LuFactorization.Create(matrix).SolveMany(empty, empty);
        CholeskyFactorization.Create(matrix).SolveMany(empty, empty);
        CholeskyFactorization.Create(matrix).SolveLowerMany(empty, empty);
        QrFactorization.Create(matrix).SolveMany(empty, empty);
    }

    [Fact]
    public void InvalidSolvesAndUnrepresentableResultsThrow()
    {
        var rectangular = new ReadOnlyTensorSpan<int>([2, 0, 1, 1, 1, 2], [2, 3]);
        var lu = LuFactorization.Create(rectangular);
        var qr = QrFactorization.Create(rectangular);
        var singular = new ReadOnlyTensorSpan<int>([1, 2, 2, 4], [2, 2]);
        var rankDeficient = QrFactorization.Create(singular, pivotColumns: true);
        var zeroPivot = LuFactorization.Create(singular);
        Assert.Throws<InvalidOperationException>(() => lu.SolveMany(Rhs(), Output()));
        Assert.Throws<InvalidOperationException>(() => qr.SolveMany(Rhs(), new TensorSpan<double>(new double[6], [3, 2])));
        Assert.Throws<InvalidOperationException>(() => rankDeficient.SolveMany(Rhs(), Output()));
        Assert.Throws<InvalidOperationException>(() => zeroPivot.SolveMany(Rhs(), Output()));
        Assert.Throws<InvalidOperationException>(() => Triangular.SolveMany(
            new ReadOnlyTensorSpan<int>([1, 0, 2, 0], [2, 2]), Rhs(), Output(), Triangle.Lower));
        Assert.Throws<OverflowException>(() => Triangular.SolveMany(
            new ReadOnlyTensorSpan<double>([double.Epsilon, 0, 0, 1], [2, 2]), Rhs(), Output(), Triangle.Lower));
        Assert.Throws<ArgumentOutOfRangeException>(() => Triangular.SolveMany(
            Rhs(), Rhs(), Output(), (Triangle)42));
    }

    [Fact]
    public void InvalidShapesValuesAndOverlapsFailBeforeWriting()
    {
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([2, 1, 1, 2], [2, 2]));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => factor.SolveLowerMany(
            new ReadOnlyTensorSpan<double>([1, 2]), Output()));
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => factor.SolveMany(
            new ReadOnlyTensorSpan<double>([1, 2], [1, 2]), Output()));
        Assert.Throws<NumericsArgumentException>("destination", () => factor.SolveMany(
            Rhs(), new TensorSpan<double>(new double[6], [2, 3])));
        Assert.Throws<NumericsArgumentException>("destination", () => factor.SolveMany(
            Rhs(), new TensorSpan<double>(new double[2], [2, 2], [1, 0])));
        Assert.Throws<NumericsArgumentException>("matrix", () => Triangular.SolveMany(
            new ReadOnlyTensorSpan<double>([1, double.NaN, 0, 1], [2, 2]), Rhs(), Output(), Triangle.Upper));

        double[] data = [1, 2, 3, 4, 5];
        Assert.Throws<NumericsArgumentException>("destination", () => factor.SolveMany(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), new TensorSpan<double>(data.AsSpan(1), [2, 2])));
        Assert.Throws<NumericsArgumentException>("destination", () => Triangular.SolveMany(
            new ReadOnlyTensorSpan<double>(data, [2, 2]), Rhs(), new TensorSpan<double>(data, [2, 2]), Triangle.Upper));
        Assert.Equal<double[]>([1, 2, 3, 4, 5], data);

        var late = new double[2 * 33];
        Array.Fill(late, 1);
        late[^1] = double.NaN;
        var original = late.ToArray();
        Assert.Throws<NumericsArgumentException>("rightHandSide", () => factor.SolveMany(
            new ReadOnlyTensorSpan<double>(late, [2, 33]), new TensorSpan<double>(late, [2, 33])));
        Assert.Equal(original, late);
    }

    private static ReadOnlyTensorSpan<double> Rhs() => new(new double[] { 1, 2, 3, 4 }, [2, 2]);

    private static TensorSpan<double> Output() => new(new double[4], [2, 2]);
}
