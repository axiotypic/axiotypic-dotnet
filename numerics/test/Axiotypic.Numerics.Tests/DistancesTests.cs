// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Numerics;

public sealed class DistancesTests
{
    [Fact]
    public void DifferencesKeepSmallOffsetsNearLargeIntegerAndDecimalLimits()
    {
        Assert.Equal(5,
            Distances.Between<long>([long.MaxValue, long.MinValue], [long.MaxValue - 3, long.MinValue + 4]));
        Assert.Equal(5, Distances.Between<ulong>([ulong.MaxValue - 3, 4], [ulong.MaxValue, 0]));
        Assert.Equal(1, Distances.Between<decimal>([decimal.MaxValue], [decimal.MaxValue - 1]));
        Assert.Equal(Math.ScaleB(1, 64), Distances.Between<long>([long.MaxValue], [long.MinValue]));
        Assert.Equal(25,
            Distances.Between<Half>([(Half)1, (Half)4], [(Half)4, (Half)0], DistanceMetric.SquaredEuclidean));
        Assert.Equal(2,
            Distances.Between<long>([long.MaxValue - 1, long.MaxValue], [2, 1], DistanceMetric.Correlation));
    }

    [Theory]
    [InlineData(1_000_001, -7, 1_000_004, -7, 3e-7)]
    [InlineData(-9_999_999, 90, -9_999_998, 90, 1e90)]
    // The difference has more than seven digits.
    [InlineData(1_000_001, 0, 5_500_000, -7, 1_000_000.45)]
    [InlineData(1_000_001, 0, -5_500_000, -7, 1_000_001.55)]
    [InlineData(9_999_999, 10, 1, 0, 99_999_989_999_999_999.0)]
    public void DifferencesOfDecimal32_RoundOnlyToADouble(
        int digitsX, int exponentX, int digitsY, int exponentY, double expected)
    {
        Check<Decimal32>();
        Check<NaFloat<Decimal32>>();

        void Check<T>()
            where T : struct, INumberBase<T>
        {
            var x = ParseDecimal<T>(digitsX, exponentX);
            var y = ParseDecimal<T>(digitsY, exponentY);

            foreach (var metric in new[] { DistanceMetric.Manhattan, DistanceMetric.Chebyshev })
            {
                Assert.Equal(expected, Distances.Between<T>([x], [y], metric));
                Assert.Equal(expected, Distances.Between<T>([y], [x], metric));
            }

            Assert.Equal(1.0, Distances.Between<T>([x], [y]) / expected, 1e-15);
        }
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e-160)]
    [InlineData(1e200)]
    [InlineData(1e307)]
    public void NormAndCosineKeepScale(double scale)
    {
        double[] x = [3 * scale, 4 * scale];
        var norm = Distances.Between(x, new double[2]);
        Assert.Equal(5, norm / scale, 2e-14);
        Assert.Equal(1, Distances.Between<double>(x, [-4 * scale, 3 * scale], DistanceMetric.Cosine), 2e-15);
        Assert.Equal(2, Distances.Between<double>(x, [-3 * scale, -4 * scale], DistanceMetric.Cosine), 2e-15);
    }

    [Fact]
    public void SquaredNormKeepsRepresentableSumOfTinySquares()
    {
        var x = Enumerable.Repeat(Math.ScaleB(1.0, -540), 64).ToArray();
        Assert.Equal(double.Epsilon, Distances.Between(x, new double[64], DistanceMetric.SquaredEuclidean));
        Assert.Equal(double.PositiveInfinity, Distances.Between<double>([1e200], [0], DistanceMetric.SquaredEuclidean));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(255)]
    public void DifferencesAddInTheSameOrderForEveryElementType(int length)
    {
        var rng = new Pcg64Dxsm(7301);
        for (var trial = 0; trial < 20; trial++)
        {
            // Values of many sizes make the order show in the last bits.
            var x = Values();
            var y = Values();
            Check(DistanceMetric.SquaredEuclidean, value => value * value, (a, b) => a + b);
            Check(DistanceMetric.Manhattan, Math.Abs, (a, b) => a + b);
            Check(DistanceMetric.Chebyshev, Math.Abs, Math.Max);

            void Check(DistanceMetric metric, Func<double, double> term, Func<double, double, double> combine)
            {
                var expected = InDocumentedOrder([.. x.Zip(y, (a, b) => term((double)a - b))], combine);
                Assert.Equal(expected, Between(value => value));
                Assert.Equal(expected, Between(value => (double)value));
                Assert.Equal(expected, Between(value => new NaFloat<double>(value)));

                double Between<T>(Func<float, T> convert) where T : struct, INumberBase<T>
                    => Distances.Between<T>([.. x.Select(convert)], [.. y.Select(convert)], metric);
            }
        }

        float[] Values()
        {
            return [.. Enumerable.Range(0, length)
                .Select(_ => (float)((rng.NextDouble() - 0.5) * Math.Pow(10, 6 * rng.NextDouble())))];
        }
    }

    // Fewer than 16 terms combine from left to right. From 16 on, lane j takes the terms at j, j + 4, j + 8 and so on.
    // The lanes combine as (0 and 2) and (1 and 3), and the terms after the last whole block follow from left to right.
    private static double InDocumentedOrder(double[] terms, Func<double, double, double> combine)
    {
        var blocks = terms.Length < 16 ? 0 : terms.Length - terms.Length % 4;
        var lanes = new double[4];
        for (var i = 0; i < blocks; i++)
        {
            lanes[i % 4] = combine(lanes[i % 4], terms[i]);
        }

        var total = combine(combine(lanes[0], lanes[2]), combine(lanes[1], lanes[3]));
        return terms.Skip(blocks).Aggregate(total, combine);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(9)]
    [InlineData(16)]
    [InlineData(19)]
    public void NonfiniteValuesPropagateFromEveryPosition(int length)
    {
        const double infinity = double.PositiveInfinity;
        foreach (var metric in Enum.GetValues<DistanceMetric>())
        {
            var angle = metric is DistanceMetric.Cosine or DistanceMetric.Correlation;
            for (var i = 0; i < length; i++)
            {
                Assert.Equal(double.NaN, Between(i, double.NaN, 1));
                Assert.Equal(double.NaN, Between(i, 1, double.NaN));
                Assert.Equal(double.NaN, Between(i, infinity, infinity));
                Assert.Equal(angle ? double.NaN : infinity, Between(i, infinity, 1));
                Assert.Equal(angle ? double.NaN : infinity, Between(i, 1, -infinity));
                // NaN takes precedence over an infinity before or after it.
                Assert.Equal(double.NaN, Between(i, infinity, 1, missing: length - 1 - i));
            }

            double Between(int position, double left, double right, int missing = -1)
            {
                double[] x = [.. Enumerable.Range(0, length).Select(i => (double)i)];
                double[] y = [.. Enumerable.Range(0, length).Select(i => (double)i * i)];
                x[position] = left;
                y[position] = right;
                if (missing >= 0)
                {
                    y[missing] = double.NaN;
                }

                return Distances.Between<double>(x, y, metric);
            }
        }
    }

    [Fact]
    public void UndefinedAnglesAndCorrelationReturnNaN()
    {
        Assert.True(double.IsNaN(Distances.Between<double>([0, 0], [1, 2], DistanceMetric.Cosine)));
        Assert.True(double.IsNaN(Distances.Between<int>([1], [2], DistanceMetric.Correlation)));
        Assert.True(double.IsNaN(Distances.Between<int>([1, 2], [7, 7], DistanceMetric.Correlation)));
        Assert.Equal(0, Distances.Between<int>([7, 7], [7, 7], DistanceMetric.Cosine));
    }

    [Fact]
    public void MissingValuesAffectOnlyPairsContainingThatObservation()
    {
        NaInt<int>[] values = [1, 2, 3, NaInt<int>.Na, 4, 5, 4, 1, 3];
        var matrix = new ReadOnlyTensorSpan<NaInt<int>>(values, [3, 3]);
        foreach (var metric in Enum.GetValues<DistanceMetric>())
        {
            var pairs = Distances.Pairwise(matrix, metric);
            Assert.True(double.IsNaN(pairs[0]));
            Assert.True(double.IsFinite(pairs[1]));
            Assert.True(double.IsNaN(pairs[2]));
            Assert.True(double.IsNaN(Distances.Between<double>([1, 2], [3, double.NaN], metric)));
            Assert.True(double.IsNaN(Distances.Between<NaFloat<double>>(
                [new(1), new(2)], [new(3), NaFloat<double>.Na], metric)));
        }
    }

    [Fact]
    public void StridedAndPaddedRowsAndColumnsUseLogicalCoordinates()
    {
        int[] values = [0, 99, 0, 99, 3, 99, 4, 99, 3, 99, 0, 99];
        var strided = new ReadOnlyTensorSpan<int>(values, [3, 2], [4, 2]);
        var padded = new ReadOnlyTensorSpan<int>([0, 0, 99, 3, 4, 99, 3, 0, 99], [3, 2], [3, 1]);
        double[] destination = [-1, -1, -1, -1];
        Distances.Pairwise(strided, destination);
        Assert.Equal(new double[] { 5, 3, 4, -1 }, destination);
        Assert.Equal(new double[] { 5, 3, 4 }, Distances.Pairwise(padded));
        double[] cross = new double[9];
        Distances.Cross(padded, strided, cross);
        Assert.Equal(new double[] { 0, 5, 3, 5, 0, 4, 3, 4, 0 }, cross);
        TensorStatistics.Mean(strided, 1, destination);
        Assert.Equal(new double[] { 0, 3.5, 1.5, -1 }, destination);
        TensorStatistics.Variance(strided, 0, destination);
        Assert.Equal(3, destination[0]);
        Assert.Equal(16.0 / 3, destination[1], 1e-14);
        TensorStatistics.PopulationVariance(strided, 1, destination);
        Assert.Equal(new double[] { 0, 0.25, 2.25, -1 }, destination);
    }

    [Fact]
    public void PreparedCosineAndCorrelationMatchIndividualPairsForLargeOffsetsAndConstants()
    {
        const long offset = long.MaxValue;
        long[] data = [offset - 1, offset - 2, offset - 3, 0, 0, 0, 4, 4, 4, -1, -2, -3];
        var matrix = new ReadOnlyTensorSpan<long>(data, [4, 3]);
        foreach (var metric in new[] { DistanceMetric.Cosine, DistanceMetric.Correlation })
        {
            var pairs = Distances.Pairwise(matrix, metric);
            var index = 0;
            for (var i = 0; i < 4; i++)
            {
                for (var j = i + 1; j < 4; j++)
                {
                    var expected = Distances.Between(data.AsSpan(3 * i, 3), data.AsSpan(3 * j, 3), metric);
                    Assert.Equal(expected, pairs[index++]);
                }
            }
        }
    }

    [Fact]
    public void CorrelationOfIntegersBeyondTheRangeOfADouble_DependsOnlyOnTheirDistances()
    {
        var h = BigInteger.One << 1100;
        int[] near = [0, 1, 2, 5, 9, 7, 3, 3, 3, 1, 0, 6];
        BigInteger[] far = [h, h + 1, h + 2, h + 5, h + 9, h + 7, -h - 3, -h - 3, -h - 3, 1 - h, -h, 6 - h];
        var expected = Distances.Pairwise(new ReadOnlyTensorSpan<int>(near, [4, 3]), DistanceMetric.Correlation);
        var matrix = new ReadOnlyTensorSpan<BigInteger>(far, [4, 3]);
        var actual = Distances.Pairwise(matrix, DistanceMetric.Correlation);

        Assert.Equal(3, expected.Count(double.IsFinite));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-15);
        }

        Assert.Equal(actual[0], Distances.Between(far.AsSpan(0, 3), far.AsSpan(3, 3), DistanceMetric.Correlation));

        // An angle at zero needs the values themselves.
        Assert.All(Distances.Pairwise(matrix, DistanceMetric.Cosine), value => Assert.Equal(double.NaN, value));
    }

    [Fact]
    public void TransposedViewKeepsRowAndColumnOrder()
    {
        int[] data = [0, 3, 3, 0, 4, 0];
        var transposed = new ReadOnlyTensorSpan<int>(data, [3, 2], [1, 3]);
        Assert.Equal(new double[] { 5, 3, 4 }, Distances.Pairwise(transposed));
        double[] means = new double[2];
        TensorStatistics.Mean(transposed, 0, means);
        Assert.Equal(2, means[0]);
        Assert.Equal(4.0 / 3, means[1], 1e-15);
    }

    [Fact]
    public void ColumnWithGapsGivesTheDistancesBetweenItsRows()
    {
        var column = new ReadOnlyTensorSpan<double>([0, 99, 3, 99, 7], [3, 1], [2, 0]);
        Assert.Equal<double[]>([3, 7, 4], Distances.Pairwise(column));
        var cross = new double[9];
        Distances.Cross(column, column, cross);
        Assert.Equal<double[]>([0, 3, 7, 3, 0, 4, 7, 4, 0], cross);
    }

    [Fact]
    public void TransposedRowsGiveTheSameDistancesAsContiguousRows()
    {
        AssertTransposedRowsMatch(n: 3, width: 5, Enum.GetValues<DistanceMetric>());
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TransposedRowsTooWideToCopyTogetherGiveTheSameDistances()
    {
        // Unlike Euclidean, Correlation prepares every row in one buffer when they fit.
        const int width = MatrixLanes<double>.MaxCopiedElements / 2 + 1;
        AssertTransposedRowsMatch(n: 2, width, DistanceMetric.Euclidean, DistanceMetric.Correlation);
    }

    private static void AssertTransposedRowsMatch(int n, int width, params DistanceMetric[] metrics)
    {
        var rng = new Pcg64Dxsm(4021);
        var data = new double[n * width];
        var columns = new double[data.Length];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = columns[i % width * n + i / width] = rng.NextDouble();
        }

        var rows = new ReadOnlyTensorSpan<double>(data, [n, width]);
        var transposed = new ReadOnlyTensorSpan<double>(columns, [n, width], [1, n]);
        foreach (var metric in metrics)
        {
            Assert.Equal(Distances.Pairwise(rows, metric), Distances.Pairwise(transposed, metric));
            var expected = new double[n * n];
            var actual = new double[n * n];
            Distances.Cross(rows, rows, expected, metric);
            Distances.Cross(transposed, transposed, actual, metric);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void ReductionsPropagateMissingValuesWithinEachLane()
    {
        NaInt<int>[] values = [1, 2, 3, NaInt<int>.Na];
        var matrix = new ReadOnlyTensorSpan<NaInt<int>>(values, [2, 2]);
        var output = new double[2];
        TensorStatistics.Mean(matrix, 1, output);
        Assert.Equal(1.5, output[0]);
        Assert.True(double.IsNaN(output[1]));
        TensorStatistics.Variance(matrix, 0, output);
        Assert.Equal(2, output[0]);
        Assert.True(double.IsNaN(output[1]));
    }

    [Fact]
    public void SquareConversionIncludesZeroDiagonalAndMirrorsNaN()
    {
        double[] pairs = [2, double.NaN, 7];
        var output = Enumerable.Repeat(-1.0, 10).ToArray();
        Distances.ToSquare(pairs, output);
        Assert.Equal(new double[] { 0, 2, double.NaN, 2, 0, 7, double.NaN, 7, 0, -1 }, output);
        var roundTrip = new double[3];
        Distances.ToCondensed(new ReadOnlyTensorSpan<double>(output.AsSpan(0, 9), [3, 3]), roundTrip);
        Assert.Equal(pairs, roundTrip);
        Distances.ToSquare([], output);
        Assert.Equal(0, output[0]);
        Assert.Empty(Distances.Pairwise(new ReadOnlyTensorSpan<double>([1, 2], [1, 2])));
        Assert.Equal(0, Distances.CondensedLength(0));
        Assert.Equal(2_147_450_880, Distances.CondensedLength(65_536));
        Assert.Throws<OverflowException>(() => Distances.CondensedLength(65_537));
        Assert.Throws<ArgumentOutOfRangeException>(() => Distances.CondensedLength(-1));
    }

    [Fact]
    public void InvalidMetricsShapesAndDestinationsFail()
    {
        Assert.Throws<EmptySequenceException>(() => Distances.Between<int>([], []));
        Assert.Throws<NumericsArgumentException>(() => Distances.Between<int>([1], [1, 2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Distances.Between<int>([1], [2], (DistanceMetric)(-1)));
        Assert.Throws<NumericsArgumentException>("observations", () =>
            Distances.Pairwise(new ReadOnlyTensorSpan<int>([1, 2])));
        Assert.Throws<NumericsArgumentException>("observations", () =>
            Distances.Pairwise(new ReadOnlyTensorSpan<int>([1, 2]), new double[1]));
        Assert.Throws<NumericsArgumentException>("destination", () =>
            Distances.Pairwise(new ReadOnlyTensorSpan<double>(new double[6], [3, 2]), new double[2]));
        Assert.Throws<NumericsArgumentException>("x", () => Distances.Cross(
            new ReadOnlyTensorSpan<int>([1, 2]), new ReadOnlyTensorSpan<int>([1], [1, 1]), new double[1]));
        Assert.Throws<NumericsArgumentException>("y", () => Distances.Cross(
            new ReadOnlyTensorSpan<int>([1], [1, 1]), new ReadOnlyTensorSpan<int>([1, 2]), new double[1]));
        Assert.Throws<NumericsArgumentException>("y", () => Distances.Cross(
            new ReadOnlyTensorSpan<int>([1, 2], [1, 2]), new ReadOnlyTensorSpan<int>([1], [1, 1]), new double[1]));
        Assert.Throws<NumericsArgumentException>("destination", () => Distances.Cross(
            new ReadOnlyTensorSpan<int>([1, 2], [2, 1]), new ReadOnlyTensorSpan<int>([1], [1, 1]), new double[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TensorStatistics.Mean(new ReadOnlyTensorSpan<int>([1], [1, 1]), 2, new double[1]));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Mean(new ReadOnlyTensorSpan<int>([1], [1, 1]), 0, []));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Variance(new ReadOnlyTensorSpan<int>([1], [1, 1]), 1, new double[1]));
    }

    [Fact]
    public void MatrixOperationsRejectAliasedOutputsBeforeWriting()
    {
        double[] data = [0, 1, 2, 1, 0, 3, 2, 3, 0];
        var original = data.ToArray();
        Assert.Throws<NumericsArgumentException>(() => Distances.Pairwise(
            new ReadOnlyTensorSpan<double>(data, [3, 3]), data.AsSpan(2, 3)));
        Assert.Throws<NumericsArgumentException>(() => Distances.Cross(
            new ReadOnlyTensorSpan<double>(original, [3, 3]), new ReadOnlyTensorSpan<double>(data, [3, 3]), data));
        Assert.Throws<NumericsArgumentException>(() => Distances.Cross(
            new ReadOnlyTensorSpan<double>(data, [3, 3]), new ReadOnlyTensorSpan<double>(original, [3, 3]), data));
        Assert.Throws<NumericsArgumentException>(() => Distances.ToCondensed(
            new ReadOnlyTensorSpan<double>(data, [3, 3]), data.AsSpan(4)));
        Assert.Throws<NumericsArgumentException>(() => TensorStatistics.Mean(
            new ReadOnlyTensorSpan<double>(data, [3, 3], [1, 3]), 0, data.AsSpan(5)));
        Assert.Equal(original, data);
    }

    [Fact]
    public void OutputMayUsePaddingBetweenRowsAndIgnoreUnusedCapacity()
    {
        double[] data = [1, 2, -1, -1, -1, 4, 6, -1, -1, -1, 1, 6];
        var rows = new ReadOnlyTensorSpan<double>(data, [3, 2], [5, 1]);
        Distances.Pairwise(rows, data.AsSpan(2));
        TensorStatistics.Mean(rows, 1, data.AsSpan(7));
        Assert.Equal<double[]>([1, 2, 5, 4, 3, 4, 6, 1.5, 5, 3.5, 1, 6], data);
        Distances.ToSquare(data.AsSpan(9), data);
        Assert.Equal<double[]>([0, 3.5, 1, 3.5, 0, 6, 1, 6, 0, 3.5, 1, 6], data);
    }

    [Fact]
    public void SquareConversionRejectsInvalidShapesDiagonalSymmetryAndOverlap()
    {
        Assert.Throws<NumericsArgumentException>("condensed", () => Distances.ToSquare([1, 2], new double[9]));
        Assert.Throws<NumericsArgumentException>("destination", () => Distances.ToSquare([1], new double[3]));
        Assert.Throws<NumericsArgumentException>("square", () =>
            Distances.ToCondensed(new ReadOnlyTensorSpan<double>([0]), []));
        var buffer = new double[9];
        Assert.Throws<NumericsArgumentException>(() => Distances.ToSquare(buffer.AsSpan(0, 3), buffer));
        Assert.Throws<NumericsArgumentException>(() =>
            Distances.ToCondensed(new ReadOnlyTensorSpan<double>([0, 1], [1, 2]), buffer));
        Assert.Throws<NumericsArgumentException>(() =>
            Distances.ToCondensed(new ReadOnlyTensorSpan<double>([1, 0, 0, 0], [2, 2]), buffer));
        Assert.Throws<NumericsArgumentException>(() =>
            Distances.ToCondensed(new ReadOnlyTensorSpan<double>([0, 1, 2, 0], [2, 2]), buffer));
    }
}
