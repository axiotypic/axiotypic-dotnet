// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

public sealed class ColumnStatisticsTests
{
    private const double Tolerance = 1e-14;

    public static TheoryData<CorrelationMethod> Methods => [.. Enum.GetValues<CorrelationMethod>()];

    [Fact]
    public void Covariance_OfThreeColumns_MatchesTheHandCalculation()
    {
        // The deviations are (-1, 0, 1), (-3, 0, 3) and (1, -2, 1), and the divisor is 2.
        var table = CreateTable<double>([1, 2, 3], [10, 13, 16], [4, 1, 4]);

        double[] expected = [1, 3, 0, 3, 9, 0, 0, 0, 3];
        Assert.Equal(expected, GetValues(ColumnStatistics.CovarianceMatrix(table)));
    }

    [Fact]
    public void PartialCorrelation_WhenEveryCorrelationIsAHalf_IsAThird()
    {
        // With r = 1/2 for every pair, the formula for three columns gives (r - r²) / (1 - r²) = 1/3.
        var table = CreateTable<int>([1, -1, 0, 0], [1, 0, -1, 0], [1, 0, 0, -1]);

        AssertClose([1, 0.5, 0.5, 0.5, 1, 0.5, 0.5, 0.5, 1], ColumnStatistics.CorrelationMatrix(table), Tolerance);

        const double Third = 1.0 / 3.0;
        AssertClose(
            [1, Third, Third, Third, 1, Third, Third, Third, 1],
            ColumnStatistics.PartialCorrelationMatrix(table),
            Tolerance);
    }

    [Fact]
    public void PartialCorrelation_CanHaveTheOppositeSign()
    {
        // Within each level of the third column y falls as x rises, although both rise with that column.
        double[] x = [2, 1, 12, 11, 22, 21];
        double[] y = [1, 2, 11, 12, 21, 22];
        double[] level = [0, 0, 1, 1, 2, 2];
        var table = CreateTable(x, y, level);

        Assert.True(ColumnStatistics.CorrelationMatrix(table)[0, 1] > 0.98);
        Assert.Equal(-1.0, ColumnStatistics.PartialCorrelationMatrix(table)[0, 1], Tolerance);
    }

    [Theory]
    [InlineData(-324)]
    [InlineData(-380)]
    public void Matrices_OfDecimalsTooSmallForADouble_MatchThoseOfOrdinaryOnes(int exponent)
    {
        int[] first = [2006, 2089, 2066, 2081, 2043, 2043, 2007];
        int[] second = [2069, 2042, 2080, 2061, 2035, 2061, 2080];
        int[] third = [2089, 2085, 2054, 2048, 2050, 2075, 2009];
        var x = Array.ConvertAll(first, v => (Decimal64)v / 7);
        var y = Array.ConvertAll(second, v => (Decimal64)v / 3);
        var z = Array.ConvertAll(third, v => (Decimal64)v / 7);

        // This depends on two of the others, apart from rounding. Partial correlations that hold it fixed along with one of
        // those are undefined, which the test for that can only see if it knows how much the values round.
        Decimal64[] sum = [.. z.Zip(y, (a, b) => (a / 3) + (b / 7))];
        var table = CreateTable(x, y, z, sum);
        var scaled = CreateTable(Scale(x), Scale(y), Scale(z), Scale(sum));
        var partial = ColumnStatistics.PartialCorrelationMatrix(table);

        Assert.Equal(double.NaN, partial[0, 1]);
        Assert.True(double.IsFinite(partial[1, 3]));
        AssertClose(partial, ColumnStatistics.PartialCorrelationMatrix(scaled), Tolerance);
        AssertClose(ColumnStatistics.CorrelationMatrix(table), ColumnStatistics.CorrelationMatrix(scaled), Tolerance);

        Decimal64[] Scale(Decimal64[] column) => Array.ConvertAll(column, v => Decimal64.ScaleB(v, exponent));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-324)]
    [InlineData(-380)]
    public void Covariance_OfDecimalsTooSmallForADouble_KeepsASmallOffset(int exponent)
    {
        // The products of the large offsets cancel, which leaves 3e-6 to divide by three. The other column is large, so
        // that the covariance fits in a double.
        int[] close = [0, 3, 1_000_000, 1_000_000];
        int[] far = [-1, 1, -1, 1];
        var x = Array.ConvertAll(close, v => Decimal64.ScaleB(v, exponent - 6));
        var y = Array.ConvertAll(far, v => Decimal64.ScaleB(v, 200));
        var expected = double.Parse($"1e{exponent + 194}", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, ColumnStatistics.CovarianceMatrix(CreateTable(x, y))[0, 1], 1e-9 * expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-290)]
    [InlineData(-300)]
    [InlineData(-330)]
    public void Covariance_OfSmallDecimals_KeepsAnOffsetLostBesideTheMean(int exponent)
    {
        // The small offset is 17 digits below the others, too few for a double to keep both. The products of the others
        // cancel, which leaves the small one to divide by three.
        var large = Decimal128.ScaleB(1, exponent);
        Decimal128[] x = [0, Decimal128.ScaleB(3, exponent - 17), large, large];
        var y = Array.ConvertAll([-1, 1, -1, 1], v => Decimal128.ScaleB(v, 200));
        var expected = double.Parse($"1e{exponent + 183}", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, ColumnStatistics.CovarianceMatrix(CreateTable(x, y))[0, 1], 1e-14 * expected);
    }

    [Fact]
    public void Matrices_MatchTheStatisticsOfEachPair()
    {
        // More columns than the matrix product takes at once, with ties and very different sizes.
        var random = new Random(20);
        var columns = Enumerable.Range(0, 21)
            .Select(j => Enumerable.Range(0, 67)
                .Select(_ => Math.ScaleB(random.Next(-9, 10), (30 * j) - 300))
                .ToArray())
            .ToArray();
        var table = CreateTable(columns);
        var covariance = ColumnStatistics.CovarianceMatrix(table);
        var pearson = ColumnStatistics.CorrelationMatrix(table);
        var spearman = ColumnStatistics.CorrelationMatrix(table, CorrelationMethod.Spearman);

        for (var i = 0; i < columns.Length; i++)
        {
            var variance = Stats.Variance<double>(columns[i]);
            Assert.Equal(1.0, covariance[i, i] / variance, Tolerance);

            for (var j = 0; j < columns.Length; j++)
            {
                var expected = Stats.PearsonCorrelation<double>(columns[i], columns[j]);
                Assert.Equal(expected, pearson[i, j], Tolerance);
                Assert.Equal(
                    expected,
                    covariance[i, j] / Stats.StandardDeviation<double>(columns[i])
                        / Stats.StandardDeviation<double>(columns[j]),
                    Tolerance);
                Assert.Equal(
                    Stats.SpearmanCorrelation<double>(columns[i], columns[j]), spearman[i, j], Tolerance);
            }
        }
    }

    [Fact]
    public void Covariance_IsWithinRoundingOfTheExactAnswer()
    {
        // Values near a large number, where a calculation with their plain products would lose every digit.
        var random = new Random(21);

        for (var seed = 0; seed < 50; seed++)
        {
            double[][] columns =
            [
                .. Enumerable.Range(0, 3)
                    .Select(j => Enumerable.Range(0, 12).Select(_ => (j * 1e9) + random.NextDouble()).ToArray()),
            ];
            var exact = ExactAssociation.CovarianceMatrix(columns);
            var actual = ColumnStatistics.CovarianceMatrix(CreateTable(columns));

            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    var scale = Math.Sqrt(exact[i][i].ToDouble() * exact[j][j].ToDouble());
                    Assert.Equal(exact[i][j].ToDouble() / scale, actual[i, j] / scale, Tolerance);
                }
            }
        }
    }

    [Theory]
    [InlineData(1e150, 1e-20)]
    [InlineData(1e10, 1e-150)]
    [InlineData(1e-10, 1e-150)]
    [InlineData(1e300, 1e-150)]
    [InlineData(1e170, 1e-150)]
    public void Covariance_KeepsSmallProductsBesideLargeValues(double large, double small)
    {
        // Each large value is beside a zero, so only the last two rows count. Both means are zero.
        var table = CreateTable([large, -large, 0, 0, small, -small], [0, 0, large, -large, small, -small]);
        var expected = 2.0 * small * small / 5.0;

        Assert.Equal(1.0, ColumnStatistics.CovarianceMatrix(table)[0, 1] / expected, Tolerance);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(double.Epsilon)]
    [InlineData(3 * double.Epsilon)]
    public void Covariance_DistinguishesZerosFromOffsetsRoundedByScaling(double small)
    {
        // Both means are zero. Scaling x divides by two, which can round a small offset to zero
        // or to a nearby nonzero value. The last two rows alone determine the covariance.
        var large = Math.ScaleB(1.0, 1022);
        double[] x = [2, -2, small, -small];
        double[] y = [0, 0, large, -large];
        var expected = 2 * (small * large) / 3;

        Assert.Equal(expected, ColumnStatistics.CovarianceMatrix(CreateTable(x, y))[0, 1]);
        Assert.Equal(expected, ColumnStatistics.CovarianceMatrix([Series.Create(x), Series.Create(y)])[1, 0]);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(53)]
    [InlineData(300)]
    public void Covariance_KeepsAnOffsetLostWhenSubtractingTheMean(int exponent)
    {
        // The dot product is 5 and x sums to 1. Centering y can round its first offset or lose it altogether.
        var large = Math.ScaleB(1.0, exponent);
        double[] x = [large, -large, 1];
        double[] y = [1 / large, 0, 4];
        var covariance = ColumnStatistics.CovarianceMatrix(CreateTable(x, y));
        var expected = (5 - ((4 + y[0]) / 3)) / 2;
        Assert.Equal(expected, covariance[0, 1], Tolerance);
    }

    [Theory]
    [InlineData(1e300, 1e-150)]
    [InlineData(1e100, 1.0)]
    public void Covariance_KeepsASmallMeanBesideOpposingValues(double large, double small)
    {
        // Only the last row contributes to the dot product. Its x is also the sum of the first column.
        double[] x = [large, -large, small];
        double[] y = [1, 1, 4];
        var tensor = ColumnStatistics.CovarianceMatrix(CreateTable(x, y));
        var series = ColumnStatistics.CovarianceMatrix([Series.Create(x), Series.Create(y)]);

        Assert.Equal(1.0, tensor[0, 1] / small, Tolerance);
        Assert.Equal(tensor[0, 1], series[1, 0]);
    }

    [Fact]
    public void Matrices_OfValuesTooFarApartForADouble_AreNaN()
    {
        var h = BigInteger.One << 1100;
        var table = CreateTable([-h, 0, h], [1, 2, 4]);

        const double NaN = double.NaN;
        AssertClose([NaN, NaN, NaN, 7.0 / 3.0], ColumnStatistics.CovarianceMatrix(table), Tolerance);
        AssertClose([NaN, NaN, NaN, 1], ColumnStatistics.CorrelationMatrix(table), Tolerance);
        AssertClose([NaN, NaN, NaN, NaN], ColumnStatistics.PartialCorrelationMatrix(table), Tolerance);
        AssertClose([1, 1, 1, 1], ColumnStatistics.CorrelationMatrix(table, CorrelationMethod.Spearman), Tolerance);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void PartialCorrelation_MatchesTheExactAnswer_ForAnyDependence()
    {
        // Small whole numbers, so that columns often determine each other. Some tables have fewer rows than columns.
        var random = new Random(22);
        var (numbers, units, undefined) = (0, 0, 0);

        for (var trial = 0; trial < 1_500; trial++)
        {
            var rows = random.Next(2, 9);
            var columns = new double[random.Next(1, 7)][];

            for (var j = 0; j < columns.Length; j++)
            {
                var (first, second) = (random.Next(Math.Max(j, 1)), random.Next(Math.Max(j, 1)));
                var weight = random.Next(-2, 3);
                columns[j] =
                [
                    .. Enumerable.Range(0, rows).Select(row => j == 0 || trial % 3 == 0 || random.Next(4) == 0
                        ? random.Next(-2, 3)
                        : columns[first][row] + (weight * columns[second][row]) + 1),
                ];
            }

            var actual = ColumnStatistics.PartialCorrelationMatrix(CreateTable(columns));

            for (var i = 0; i < columns.Length; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    var exact = ExactAssociation.PartialCorrelation(columns, i, j)?.ToDouble();
                    var name = $"Trial {trial}, columns {i} and {j}: "
                        + string.Join("; ", columns.Select(c => string.Join(" ", c)));
                    var value = actual[i, j];
                    Assert.Equal(value, actual[j, i]);

                    if (exact is not { } expected)
                    {
                        Assert.True(double.IsNaN(value), $"{name}. Expected NaN, got {value:R}.");
                        undefined++;
                        continue;
                    }

                    Assert.True(Math.Abs(expected - value) < 1e-12, $"{name}. Expected {expected:R}, got {value:R}.");
                    _ = Math.Abs(expected) == 1.0 ? units++ : numbers++;
                }
            }
        }

        // The tables cover all three cases.
        Assert.True(numbers > 1_000 && units > 1_000 && undefined > 1_000, $"{numbers}, {units}, {undefined}");
    }

    [Fact]
    public void PartialCorrelation_OfColumnsThatNearlyDetermineEachOther_KeepsItsDigits()
    {
        // The second column differs from the first by about a millionth. The inverse of the correlation matrix, taken
        // directly, would leave about four correct digits.
        var random = new Random(23);
        var first = Enumerable.Range(0, 30).Select(_ => random.NextDouble()).ToArray();
        double[][] columns =
        [
            first,
            [.. first.Select(v => v + (1e-6 * random.NextDouble()))],
            [.. first.Select(v => v + random.NextDouble())],
        ];
        var actual = ColumnStatistics.PartialCorrelationMatrix(CreateTable(columns));

        foreach (var i in new[] { 0, 1 })
        {
            var expected = ExactAssociation.PartialCorrelation(columns, 2, i)!.Value.ToDouble();
            Assert.InRange(Math.Abs(expected), 0.01, 0.9);
            Assert.Equal(expected, actual[2, i], 1e-9);
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1_000.0)]
    [InlineData(1_000_000.0)]
    public void PartialCorrelation_AllowsForATotalThatIsRounded(double offset)
    {
        // Decimal fractions add up only to within rounding, which is larger beside a large offset. The total is the sum
        // of the first two columns, so allowing for it leaves them exactly opposed and nothing of the other pairs.
        var random = new Random(24);
        var a = Enumerable.Range(0, 40).Select(_ => offset + (random.Next(1_000) / 1_000.0)).ToArray();
        var b = Enumerable.Range(0, 40).Select(_ => offset + (random.Next(1_000) / 1_000.0)).ToArray();
        var other = Enumerable.Range(0, 40).Select(_ => random.NextDouble()).ToArray();
        var total = a.Zip(b, (x, y) => x + y).ToArray();
        var actual = ColumnStatistics.PartialCorrelationMatrix(CreateTable(a, b, total, other));

        const double NaN = double.NaN;
        AssertClose([1, -1, 1, NaN, -1, 1, 1, NaN, 1, 1, 1, NaN, NaN, NaN, NaN, 1], actual, 0.0);
    }

    [Fact]
    public void PartialCorrelation_AllowsForTheRoundingOfNarrowTypes()
    {
        // A float holds a total to about seven digits, and a decimal holds this one exactly.
        var random = new Random(26);
        var a = Enumerable.Range(0, 40).Select(_ => 100 + (random.Next(1_000) / 1_000m)).ToArray();
        var b = Enumerable.Range(0, 40).Select(_ => 100 + (random.Next(1_000) / 1_000m)).ToArray();
        decimal[] total = [.. a.Zip(b, (x, y) => x + y)];
        float[][] narrow = [Array.ConvertAll(a, v => (float)v), Array.ConvertAll(b, v => (float)v), []];
        narrow[2] = [.. narrow[0].Zip(narrow[1], (x, y) => x + y)];

        double[] expected = [1, -1, 1, -1, 1, 1, 1, 1, 1];
        Assert.Equal(expected, GetValues(ColumnStatistics.PartialCorrelationMatrix(CreateTable(narrow))));
        Assert.Equal(expected, GetValues(ColumnStatistics.PartialCorrelationMatrix(CreateTable(a, b, total))));

        // Decimals keep a difference far too small for a double to hold beside values of this size.
        total[0] += 1e-14m;
        var actual = ColumnStatistics.PartialCorrelationMatrix(CreateTable(a, b, total));
        Assert.InRange(actual[0, 1], -1.0, -0.99);
    }

    [Fact]
    public void PartialCorrelation_OfManyTimestamps_KeepsASmallDifference()
    {
        // Seconds since 1970, over about a second. A tolerance that multiplied the size of these values by the number
        // of rows would take the two columns for copies.
        var random = new Random(27);
        var first = Enumerable.Range(0, 5_000).Select(_ => 1.7e9 + random.NextDouble()).ToArray();
        var second = first.Select(v => v + (0.002 * random.NextDouble())).ToArray();
        var table = CreateTable(first, second);

        var expected = ColumnStatistics.CorrelationMatrix(table)[0, 1];
        Assert.InRange(expected, 0.99999, 0.999999);
        Assert.Equal(expected, ColumnStatistics.PartialCorrelationMatrix(table)[0, 1], 1e-12);
    }

    [Fact]
    public void PartialCorrelation_OfLargeWholeNumbers_TakesThemAsExact()
    {
        // Doubles hold whole numbers of this size exactly, although fractions beside them would be rounded.
        double[] x = [1, 2, 3, 4, 5, 6];
        double[] y = [2, 1, 4, 3, 6, 5];
        var far = CreateTable(Array.ConvertAll(x, v => 4e15 + v), Array.ConvertAll(y, v => 4e15 + v));

        Assert.Equal(29.0 / 35.0, ColumnStatistics.PartialCorrelationMatrix(far)[0, 1], Tolerance);
    }

    [Fact]
    public void PartialCorrelation_FindsADependentColumn_AmongManyRows()
    {
        // A few whole numbers many times over, for which the rounding of the factorization builds up most.
        var random = new Random(28);
        var columns = Enumerable.Range(0, 5)
            .Select(_ => Enumerable.Range(0, 20_000).Select(_ => (double)random.Next(-50, 51)).ToArray())
            .ToList();
        columns.Add([.. Enumerable.Range(0, 20_000).Select(i => columns[0][i] - (2 * columns[1][i]) + columns[2][i])]);
        var actual = ColumnStatistics.PartialCorrelationMatrix(CreateTable([.. columns]));

        Assert.Equal(1.0, actual[0, 1]);
        Assert.Equal(-1.0, actual[0, 2]);
        Assert.Equal(double.NaN, actual[0, 3]);
        Assert.InRange(actual[3, 4], -0.05, 0.05);
    }

    [Fact]
    public void PartialCorrelation_TakesAColumnThatVariesOnlyByRounding_AsConstant()
    {
        // Three shares of a whole add up to 1, or to the nearest number on either side of it.
        var random = new Random(29);
        var parts = Enumerable.Range(0, 50)
            .Select(_ => new[] { random.NextDouble(), random.NextDouble(), random.NextDouble() })
            .ToArray();
        double[][] shares = [.. Enumerable.Range(0, 3).Select(k => parts.Select(p => p[k] / p.Sum()).ToArray())];
        double[] total = [.. Enumerable.Range(0, 50).Select(i => shares[0][i] + shares[1][i] + shares[2][i])];
        double[] x = [.. Enumerable.Range(0, 50).Select(_ => random.NextDouble())];
        double[] y = [.. x.Select(v => v + random.NextDouble())];
        Assert.Equal(3, total.Distinct().Count());

        double[] one = [.. total.Select(_ => 1.0)];
        var expected = GetValues(ColumnStatistics.PartialCorrelationMatrix(CreateTable([.. shares, x, y, one])));
        var actual = GetValues(ColumnStatistics.PartialCorrelationMatrix(CreateTable([.. shares, x, y, total])));

        Assert.Equal(-1.0, expected[1]);
        Assert.InRange(expected[(3 * 6) + 4], 0.1, 0.99);
        Assert.Equal(double.NaN, expected[^1]);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void PartialCorrelation_MeasuresEachColumnAgainstItsOwnRounding()
    {
        // A float holds an air pressure in pascals to about a hundredth, and the other columns far more closely.
        var random = new Random(30);
        var a = Enumerable.Range(0, 200).Select(_ => random.NextDouble()).ToArray();
        double[] b = [.. a.Select(v => v + (0.02 * random.NextDouble()))];
        double[] c = [.. a.Select(v => v + random.NextDouble())];
        double[] pressure = [.. a.Select(_ => 101_325 + (10 * random.NextDouble()))];
        double[][] columns = [a, b, c, pressure];
        var expected = ColumnStatistics.PartialCorrelationMatrix(CreateTable(columns));
        var actual = ColumnStatistics.PartialCorrelationMatrix(
            CreateTable([.. columns.Select(column => Array.ConvertAll(column, v => (float)v))]));

        Assert.InRange(expected[0, 1], 0.99, 0.9999);
        AssertClose(expected, actual, 0.001);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1_000_000.25f)]
    public void PartialCorrelation_IsTheSame_WhenAnUnrelatedColumnMoves(float offset)
    {
        // The third column has a correlation of zero with the other two, and a float holds each of its values exactly.
        float[] x = [1, -1, 1, -1];
        float[] y = [7, -1, 1, -7];
        float[] other = [2 + offset, -2 + offset, -2 + offset, 2 + offset];

        AssertClose(
            [1, 0.8, 0, 0.8, 1, 0, 0, 0, 1],
            ColumnStatistics.PartialCorrelationMatrix(CreateTable(x, y, other)),
            Tolerance);
    }

    [Fact]
    public void PartialCorrelation_OfManyColumnsOfANarrowType_IsClose()
    {
        // Columns that have nothing to do with each other, in types that hold two or three digits. The values are from
        // 1 to 2, so that their rounding is large beside the differences between them.
        var random = new Random(31);
        var columns = Enumerable.Range(0, 40)
            .Select(_ => Enumerable.Range(0, 300).Select(_ => 1.0 + random.NextDouble()).ToArray())
            .ToArray();
        var expected = ColumnStatistics.PartialCorrelationMatrix(CreateTable(columns));

        AssertClose(expected, GetPartialCorrelations<BFloat16>(), 0.02);
        AssertClose(expected, GetPartialCorrelations<Half>(), 0.002);
        AssertClose(expected, GetPartialCorrelations<float>(), 1e-6);

        NumericMatrix<double> GetPartialCorrelations<T>()
            where T : struct, INumber<T>
        {
            return ColumnStatistics.PartialCorrelationMatrix(
                CreateTable([.. columns.Select(column => Array.ConvertAll(column, T.CreateChecked))]));
        }
    }

    [Fact]
    public void PartialCorrelation_OfUnrelatedColumns_IsNeverOne()
    {
        // Two other columns differ from a third pair by a trace of a and of b. As the trace gets smaller, it changes
        // from a relation that determines a and b, which gives NaN, to rounding, which leaves their own weak
        // correlation.
        var random = new Random(32);
        var (undefined, numbers) = (0, 0);

        for (var trial = 0; trial < 1_000; trial++)
        {
            var trace = Math.Pow(10, -15 + (trial % 100 / 25.0));
            var columns = Enumerable.Range(0, 4)
                .Select(_ => Enumerable.Range(0, 40).Select(_ => random.NextDouble() - 0.5).ToArray())
                .ToList();
            columns.Add([.. columns[2].Zip(columns[0], (c, a) => c + (trace * a))]);
            columns.Add([.. columns[3].Zip(columns[1], (c, b) => c + (trace * b))]);
            var value = ColumnStatistics.PartialCorrelationMatrix(CreateTable([.. columns]))[0, 1];

            if (double.IsNaN(value))
            {
                undefined++;
                continue;
            }

            Assert.True(Math.Abs(value) is > 0.0 and < 0.9, $"Trial {trial}, trace {trace:E1}: {value:R}.");
            numbers++;
        }

        Assert.True(undefined > 100 && numbers > 100, $"{undefined}, {numbers}");
    }

    [Fact]
    public void PartialCorrelation_IgnoresARepeatedColumnToAllowFor()
    {
        // An age in years and in months. Allowing for both is the same as allowing for one.
        double[] x = [3, 1, 4, 1, 5, 9, 2, 6];
        double[] y = [2, 7, 1, 8, 2, 8, 1, 8];
        double[] years = [1, 2, 3, 4, 5, 6, 7, 9];
        double[] months = [.. years.Select(v => 12 * v)];
        double[] same = [5, 5, 5, 5, 5, 5, 5, 5];

        var expected = ColumnStatistics.PartialCorrelationMatrix(CreateTable(x, y, years))[0, 1];
        var actual = ColumnStatistics.PartialCorrelationMatrix(CreateTable(x, y, years, months, same));

        Assert.Equal(expected, actual[0, 1], Tolerance);
        Assert.Equal(1.0, actual[2, 3]);
        Assert.Equal(double.NaN, actual[0, 2]);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void PartialCorrelation_OfTwoColumns_IsTheirCorrelation(CorrelationMethod method)
    {
        var table = CreateTable<double>([3, 1, 4, 1, 5], [9, 2, 6, 5, 3]);
        AssertClose(
            ColumnStatistics.CorrelationMatrix(table, method),
            ColumnStatistics.PartialCorrelationMatrix(table, method),
            Tolerance);
    }

    [Fact]
    public void PartialCorrelation_WithSpearman_UsesTheRanks()
    {
        double[][] columns = [[3, 1, 4, 1, 5, 90], [2, 7, 1, 8, 20, 8], [1, 6, 1, 8, 0, 3]];
        double[][] ranks = [[3, 1.5, 4, 1.5, 5, 6], [2, 3, 1, 4.5, 6, 4.5], [2.5, 5, 2.5, 6, 1, 4]];

        AssertClose(
            ColumnStatistics.PartialCorrelationMatrix(CreateTable(ranks)),
            ColumnStatistics.PartialCorrelationMatrix(CreateTable(columns), CorrelationMethod.Spearman),
            Tolerance);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void AMissingValue_AffectsOnlyItsOwnColumn(CorrelationMethod method)
    {
        // Enough columns that several share one step of the matrix product.
        var random = new Random(25);
        var columns = Enumerable.Range(0, 11)
            .Select(_ => Enumerable.Range(0, 19).Select(_ => random.NextDouble()).ToArray())
            .ToArray();
        var table = CreateTable(columns);
        var complete = (Covariance: ColumnStatistics.CovarianceMatrix(table),
            Correlation: ColumnStatistics.CorrelationMatrix(table, method));
        columns[4][7] = double.NaN;
        table = CreateTable(columns);

        AssertOnlyColumnIsNaN(complete.Covariance, ColumnStatistics.CovarianceMatrix(table));
        AssertOnlyColumnIsNaN(complete.Correlation, ColumnStatistics.CorrelationMatrix(table, method));
        Assert.All(
            GetValues(ColumnStatistics.PartialCorrelationMatrix(table, method)), v => Assert.Equal(double.NaN, v));

        void AssertOnlyColumnIsNaN(NumericMatrix<double> before, NumericMatrix<double> after)
        {
            for (var i = 0; i < 11; i++)
            {
                for (var j = 0; j < 11; j++)
                {
                    Assert.Equal(i == 4 || j == 4 ? double.NaN : before[i, j], after[i, j]);
                }
            }
        }
    }

    [Fact]
    public void NullableNumbers_CanBeMissing()
    {
        ReadOnlySeries<NaInt<int>> x = new([1, 2, 3]);
        ReadOnlySeries<NaInt<int>> y = new([2, NaInt<int>.Na, 5]);

        const double NaN = double.NaN;
        Assert.Equal([1, NaN, NaN, NaN], GetValues(ColumnStatistics.CovarianceMatrix([x, y])));
        Assert.Equal([1, NaN, NaN, NaN], GetValues(ColumnStatistics.CorrelationMatrix([x, y])));
        Assert.Equal(
            [1, NaN, NaN, NaN], GetValues(ColumnStatistics.CorrelationMatrix([x, y], CorrelationMethod.Spearman)));
    }

    [Fact]
    public void AnInfinity_HasARankButNoCovariance()
    {
        const double NaN = double.NaN;
        var table = CreateTable<double>([1, 2, 3], [1, 2, double.PositiveInfinity]);

        AssertClose([1, NaN, NaN, NaN], ColumnStatistics.CovarianceMatrix(table), 0.0);
        AssertClose([1, NaN, NaN, NaN], ColumnStatistics.CorrelationMatrix(table), 0.0);
        AssertClose([NaN, NaN, NaN, NaN], ColumnStatistics.PartialCorrelationMatrix(table), 0.0);
        AssertClose([1, 1, 1, 1], ColumnStatistics.CorrelationMatrix(table, CorrelationMethod.Spearman), Tolerance);
        AssertClose(
            [1, 1, 1, 1], ColumnStatistics.PartialCorrelationMatrix(table, CorrelationMethod.Spearman), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void AConstantColumn_HasNoCorrelation(CorrelationMethod method)
    {
        const double NaN = double.NaN;
        var table = CreateTable([0.1, 0.1, 0.1], [1, 2, 4], [4, 4, 1]);
        var expected = Stats.SpearmanCorrelation<double>([1, 2, 4], [4, 4, 1]);

        if (method == CorrelationMethod.Pearson)
        {
            expected = Stats.PearsonCorrelation<double>([1, 2, 4], [4, 4, 1]);
        }

        double[] correlations = [NaN, NaN, NaN, NaN, 1, expected, NaN, expected, 1];
        AssertClose(correlations, ColumnStatistics.CorrelationMatrix(table, method), Tolerance);
        AssertClose(correlations, ColumnStatistics.PartialCorrelationMatrix(table, method), Tolerance);

        var covariance = ColumnStatistics.CovarianceMatrix(table);
        Assert.Equal([0, 0, 0], covariance.RowSpan(0));
        Assert.Equal(3.0, covariance[2, 2], Tolerance);
    }

    [Fact]
    public void OneColumn_GivesOneValue()
    {
        var table = CreateTable<double>([1, 2, 6]);

        Assert.Equal([7.0], GetValues(ColumnStatistics.CovarianceMatrix(table)));
        Assert.Equal([1.0], GetValues(ColumnStatistics.CorrelationMatrix(table)));
        Assert.Equal([1.0], GetValues(ColumnStatistics.PartialCorrelationMatrix(table)));
        Assert.Equal(
            [double.NaN], GetValues(ColumnStatistics.PartialCorrelationMatrix(CreateTable<double>([2, 2, 2]))));
    }

    [Fact]
    public void VeryLargeAndSmallValues_KeepTheirCorrelations()
    {
        double[] x = [1, 2, 4, 3];
        double[] y = [2, 1, 3, 5];
        double[] z = [1, 0, 0, 3];
        var plain = CreateTable(x, y, z);
        var scaled = CreateTable(Scale(x, 1000), Scale(y, -1060), Scale(z, 0));

        AssertClose(ColumnStatistics.CorrelationMatrix(plain), ColumnStatistics.CorrelationMatrix(scaled), 0.0);
        AssertClose(
            ColumnStatistics.PartialCorrelationMatrix(plain),
            ColumnStatistics.PartialCorrelationMatrix(scaled),
            Tolerance);

        var covariance = ColumnStatistics.CovarianceMatrix(scaled);
        Assert.Equal(double.PositiveInfinity, covariance[0, 0]);
        Assert.Equal(Math.ScaleB(ColumnStatistics.CovarianceMatrix(plain)[0, 1], -60), covariance[0, 1]);

        static double[] Scale(double[] values, int exponent)
        {
            return [.. values.Select(v => Math.ScaleB(v, exponent))];
        }
    }

    [Fact]
    public void LargeIntegersCloseTogether_KeepTheirDifferences()
    {
        var origin = BigInteger.One << 1100;
        BigInteger[] far = [origin, origin + 2, origin + 1, origin + 5];
        BigInteger[] near = [0, 2, 1, 5];
        BigInteger[] other = [3, 1, 4, 1];

        AssertClose(
            ColumnStatistics.CovarianceMatrix(CreateTable(near, other)),
            ColumnStatistics.CovarianceMatrix(CreateTable(far, other)),
            0.0);
        AssertClose(
            ColumnStatistics.PartialCorrelationMatrix(CreateTable(near, other)),
            ColumnStatistics.PartialCorrelationMatrix(CreateTable(far, other)),
            0.0);
    }

    [Fact]
    public void ATableInAnyLayout_GivesTheSameMatrices()
    {
        double[][] columns = [[1, 2, 4, 3, 0], [2, 1, 3, 5, 9], [1, 0, 0, 3, 2]];
        var dense = CreateTable(columns);

        // The columns one after another, and then with a gap after each value and each column.
        var byColumn = new ReadOnlyTensorSpan<double>(columns.SelectMany(c => c).ToArray(), [5, 3], [1, 5]);
        var spaced = new double[3 * 12];
        Array.Fill(spaced, double.NaN);

        for (var i = 0; i < 15; i++)
        {
            spaced[(i / 5 * 12) + (i % 5 * 2)] = columns[i / 5][i % 5];
        }

        var padded = new ReadOnlyTensorSpan<double>(spaced, [5, 3], [2, 12]);
        var expected = GetValues(ColumnStatistics.PartialCorrelationMatrix(dense));
        Assert.Equal(expected, GetValues(ColumnStatistics.PartialCorrelationMatrix(byColumn)));
        Assert.Equal(expected, GetValues(ColumnStatistics.PartialCorrelationMatrix(padded)));
        AssertClose(ColumnStatistics.CovarianceMatrix(dense), ColumnStatistics.CovarianceMatrix(padded), 0.0);
        AssertClose(ColumnStatistics.CorrelationMatrix(dense), ColumnStatistics.CorrelationMatrix(byColumn), 0.0);

        var series = columns.Select(c => Series.Create(c)).ToArray();
        AssertClose(ColumnStatistics.CovarianceMatrix(dense), ColumnStatistics.CovarianceMatrix(series), 0.0);
        AssertClose(ColumnStatistics.CorrelationMatrix(dense), ColumnStatistics.CorrelationMatrix(series), 0.0);
        Assert.Equal(expected, GetValues(ColumnStatistics.PartialCorrelationMatrix(series)));
    }

    [Fact]
    public void Matrices_OfMoreThan46340Columns_Overflow()
    {
        // 46,341 is the first number whose square is more than int.MaxValue.
        const int Columns = 46_341;
        var values = new byte[2 * Columns];

        Assert.Throws<OverflowException>(() => ColumnStatistics.CovarianceMatrix(Table()));
        Assert.Throws<OverflowException>(() => ColumnStatistics.CorrelationMatrix(Table()));
        Assert.Throws<OverflowException>(() => ColumnStatistics.PartialCorrelationMatrix(Table()));

        ReadOnlyTensorSpan<byte> Table() => new(values, [2, Columns]);
    }

    [Fact]
    public void Covariance_DoesNotCopyAColumnWhenCenteringPreservesASmallValue()
    {
        // Both means are 32,768. Subtracting the mean from 1 still keeps every digit.
        Assert.Equal(Allocated([16_384, 49_152]), Allocated([1, 65_535]));

        static long Allocated(double[] values) =>
            AllocationCounter.Allocated(() => ColumnStatistics.CovarianceMatrix(new ReadOnlyTensorSpan<double>(values, [2, 1])));
    }

    [Fact]
    public void AnOversizedResult_IsRejectedBeforeAllocatingColumnBuffers()
    {
        // The exception costs the same however many columns could have been read.
        Assert.Equal(Allocated(46_341), Allocated(92_682));

        static long Allocated(int count)
        {
            var series = Series.Create([1.0, 2.0]);
            var columns = Enumerable.Repeat(series, count).ToArray();
            return AllocationCounter.Allocated(
                () => Assert.Throws<OverflowException>(() => ColumnStatistics.CovarianceMatrix(columns)));
        }
    }

    [Fact]
    public void InvalidArguments_AreNamed()
    {
        Assert.Throws<NumericsArgumentException>(
            "observations", () => ColumnStatistics.CovarianceMatrix(CreateTable<double>([1], [2])));
        Assert.Throws<NumericsArgumentException>(
            "observations",
            () => ColumnStatistics.CorrelationMatrix(new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [2, 0])));
        Assert.Throws<NumericsArgumentException>(
            "observations", () => ColumnStatistics.PartialCorrelationMatrix(new ReadOnlyTensorSpan<double>([1, 2])));
        Assert.Throws<ArgumentOutOfRangeException>(
            "method", () => ColumnStatistics.CorrelationMatrix(CreateTable<double>([1, 2]), (CorrelationMethod)2));
        Assert.Throws<ArgumentOutOfRangeException>(
            "method",
            () => ColumnStatistics.PartialCorrelationMatrix(CreateTable<double>([1, 2]), (CorrelationMethod)(-1)));

        var series = Series.Create([1.0, 2.0]);
        Assert.Throws<ArgumentNullException>(
            "columns", () => ColumnStatistics.CovarianceMatrix((IReadOnlyList<IReadOnlySeries<double>>)null!));
        Assert.Throws<ArgumentNullException>("columns", () => ColumnStatistics.CorrelationMatrix([series, null!]));
        Assert.Throws<NumericsArgumentException>(
            "columns", () => ColumnStatistics.CorrelationMatrix(Array.Empty<IReadOnlySeries<double>>()));
        Assert.Throws<NumericsArgumentException>(
            "columns", () => ColumnStatistics.PartialCorrelationMatrix([series, Series.Create([1.0])]));
        Assert.Throws<NumericsArgumentException>(
            "columns", () => ColumnStatistics.CovarianceMatrix([Series.Create([1.0])]));
    }

    private static ReadOnlyTensorSpan<T> CreateTable<T>(params T[][] columns)
    {
        var rows = columns[0].Length;
        var values = new T[rows * columns.Length];

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = columns[i % columns.Length][i / columns.Length];
        }

        return new ReadOnlyTensorSpan<T>(values, [rows, columns.Length]);
    }

    private static void AssertClose(NumericMatrix<double> expected, NumericMatrix<double> actual, double tolerance)
    {
        AssertClose(GetValues(expected), actual, tolerance);
    }

    private static void AssertClose(double[] expected, NumericMatrix<double> actual, double tolerance)
    {
        var values = GetValues(actual);
        Assert.Equal(expected.Length, values.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], values[i], tolerance);
        }
    }

    /// <summary>Gets the values row by row, after checking that the matrix is square.</summary>
    private static double[] GetValues(NumericMatrix<double> matrix)
    {
        Assert.Equal(matrix.RowCount, matrix.ColumnCount);
        return [.. Enumerable.Range(0, matrix.RowCount).SelectMany(i => matrix.RowSpan(i).ToArray())];
    }
}
