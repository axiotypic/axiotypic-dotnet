// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks the measures of association in a table of counts against values worked out by hand or with whole numbers of
/// any size.
/// </summary>
public sealed class ContingencyTableTests
{
    private const double Tolerance = 1e-14;

    // Two thirds of the observations are on the diagonal and each total is a half. The tetrachoric correlation of such a
    // table is sin(2π(1/3 - 1/4)), which is the sine of 30 degrees.
    private static readonly int[] s_example = [20, 10, 10, 20];

    /// <summary>The name of each statistic in the table.</summary>
    public static TheoryData<string> Statistics => [.. s_statistics.Keys];

    private static readonly Dictionary<string, Func<ReadOnlyNumericMatrix<double>, double>> s_statistics = new()
    {
        ["phi"] = ContingencyTableStatistics.Phi,
        ["V"] = ContingencyTableStatistics.CramersV,
        ["information"] = ContingencyTableStatistics.MutualInformation,
        ["tetrachoric"] = ContingencyTableStatistics.TetrachoricCorrelation,
        ["polychoric"] = ContingencyTableStatistics.PolychoricCorrelation,
    };

    [Fact]
    public void Example_MatchesTheValuesWorkedOutByHand()
    {
        var table = Matrix.Create<int>(s_example, 2, 2);

        Assert.Equal(1.0 / 3.0, ContingencyTableStatistics.Phi(table), Tolerance);
        Assert.Equal(1.0 / 3.0, ContingencyTableStatistics.CramersV(table), Tolerance);
        Assert.Equal(0.5, ContingencyTableStatistics.TetrachoricCorrelation(table), Tolerance);
        Assert.Equal(0.5, ContingencyTableStatistics.PolychoricCorrelation(table), Tolerance);
        Assert.Equal(
            ((5.0 * Math.Log(2.0)) - (3.0 * Math.Log(3.0))) / 3.0,
            ContingencyTableStatistics.MutualInformation(table),
            Tolerance);
    }

    [Fact]
    public void ExchangingTheColumns_ChangesOnlyTheSign()
    {
        var table = Matrix.Create<int>([30, 7, 11, 25], 2, 2);
        var exchanged = Matrix.Create<int>([7, 30, 25, 11], 2, 2);

        Assert.True(ContingencyTableStatistics.Phi(table) > 0.0);
        Assert.Equal(-ContingencyTableStatistics.Phi(table), ContingencyTableStatistics.Phi(exchanged));
        Assert.Equal(ContingencyTableStatistics.CramersV(table), ContingencyTableStatistics.CramersV(exchanged));
        Assert.Equal(
            -ContingencyTableStatistics.TetrachoricCorrelation(table),
            ContingencyTableStatistics.TetrachoricCorrelation(exchanged),
            Tolerance);
        Assert.Equal(
            ContingencyTableStatistics.MutualInformation(table),
            ContingencyTableStatistics.MutualInformation(exchanged),
            Tolerance);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.1)]
    [InlineData(0.24)]
    [InlineData(0.26)]
    [InlineData(0.49)]
    public void Tetrachoric_OfEvenTotals_IsASine(double share)
    {
        // With every total a half, the share p of the first cell and the correlation r are linked by
        // p = 1/4 + arcsin(r) / 2π.
        double[] counts = [share, 0.5 - share, 0.5 - share, share];

        Assert.Equal(
            Math.Sin(Math.Tau * (share - 0.25)),
            ContingencyTableStatistics.TetrachoricCorrelation(Matrix.Create<double>(counts, 2, 2)),
            Tolerance);
    }

    [Fact]
    public void Phi_IsThePearsonCorrelationOfZerosAndOnes()
    {
        double[] rows = [0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1];
        double[] columns = [0, 0, 0, 1, 1, 0, 1, 1, 1, 1, 1, 1];

        Assert.Equal(
            Stats.PearsonCorrelation(rows, columns),
            ContingencyTableStatistics.Phi(Matrix.Create<int>([3, 2, 1, 6], 2, 2)),
            Tolerance);
    }

    [Fact]
    public void Phi_HasTheSignOfTheDifferenceFromIndependence()
    {
        // Nine of the 15 observations are on the main diagonal, but 8 · 1 is less than 3 · 3.
        Assert.Equal(
            -1.0 / 44.0, ContingencyTableStatistics.Phi(Matrix.Create<int>([8, 3, 3, 1], 2, 2)), Tolerance);
    }

    [Fact]
    public void CramersV_FollowsFromTheChiSquaredStatistic()
    {
        int[] counts = [12, 5, 9, 1, 7, 20, 3, 3, 14, 6, 2, 11];
        var table = Matrix.Create<int>(counts, 3, 4);
        var statistic = ChiSquaredTest.Independence(table).Statistic;

        Assert.Equal(
            Math.Sqrt(statistic / (counts.Sum() * 2.0)), ContingencyTableStatistics.CramersV(table), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Statistics))]
    public void MissingOrInfiniteCount_GivesNaN(string name)
    {
        foreach (var count in new[] { double.NaN, double.PositiveInfinity })
        {
            for (var i = 0; i < 4; i++)
            {
                double[] counts = [20, 10, 10, 20];
                counts[i] = count;
                Assert.Equal(double.NaN, s_statistics[name](Matrix.Create<double>(counts, 2, 2)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Statistics))]
    public void NegativeCount_IsRejected(string name)
    {
        // Also if another count is missing.
        foreach (var other in new[] { 5.0, double.NaN })
        {
            var table = Matrix.Create<double>([other, 1.0, -1.0, 5.0], 2, 2);
            var exception = Assert.Throws<NumericsArgumentException>(() => s_statistics[name](table));
            Assert.Equal("observed", exception.ParamName);
        }
    }

    [Theory]
    [MemberData(nameof(Statistics))]
    public void OneRowOrColumn_IsRejected(string name)
    {
        foreach (var (rows, columns) in new[] { (1, 4), (4, 1), (0, 0), (0, 3) })
        {
            var table = Matrix.Create<double>(Enumerable.Repeat(1.0, rows * columns).ToArray(), rows, columns);
            var exception = Assert.Throws<NumericsArgumentException>(() => s_statistics[name](table));
            Assert.Equal("observed", exception.ParamName);
        }
    }

    [Fact]
    public void PhiAndTetrachoric_RejectALargerTable()
    {
        foreach (var (rows, columns) in new[] { (2, 3), (3, 2) })
        {
            var table = Matrix.Create<int>([1, 2, 3, 4, 5, 6], rows, columns);
            Assert.Equal(
                "observed",
                Assert.Throws<NumericsArgumentException>(() => ContingencyTableStatistics.Phi(table)).ParamName);
            Assert.Equal(
                "observed",
                Assert.Throws<NumericsArgumentException>(
                    () => ContingencyTableStatistics.TetrachoricCorrelation(table)).ParamName);
        }
    }

    [Fact]
    public void EmptyRowOrColumn_MakesVUndefinedButLeavesInformationAndPolychoricUnchanged()
    {
        var table = Matrix.Create<int>([9, 4, 2, 3, 8, 7], 2, 3);
        var padded = Matrix.Create<int>([9, 4, 0, 2, 0, 0, 0, 0, 3, 8, 0, 7], 3, 4);

        Assert.Equal(double.NaN, ContingencyTableStatistics.CramersV(padded));
        Assert.Equal(
            double.NaN, ContingencyTableStatistics.CramersV(Matrix.Create<int>([9, 0, 2, 3, 0, 7], 2, 3)));
        Assert.Equal(
            double.NaN, ContingencyTableStatistics.CramersV(Matrix.Create<int>([9, 2, 0, 0, 3, 7], 3, 2)));
        Assert.Equal(
            ContingencyTableStatistics.MutualInformation(table), ContingencyTableStatistics.MutualInformation(padded));
        Assert.Equal(
            ContingencyTableStatistics.PolychoricCorrelation(table),
            ContingencyTableStatistics.PolychoricCorrelation(padded),
            Tolerance);
    }

    [Theory]
    [InlineData(3, 4, 0, 0)]
    [InlineData(3, 0, 4, 0)]
    [InlineData(0, 0, 0, 5)]
    public void ConstantInput_HasNoCorrelationAndNoInformation(int a, int b, int c, int d)
    {
        var table = Matrix.Create<int>([a, b, c, d], 2, 2);

        Assert.Equal(double.NaN, ContingencyTableStatistics.Phi(table));
        Assert.Equal(double.NaN, ContingencyTableStatistics.CramersV(table));
        Assert.Equal(double.NaN, ContingencyTableStatistics.TetrachoricCorrelation(table));
        Assert.Equal(double.NaN, ContingencyTableStatistics.PolychoricCorrelation(table));
        Assert.Equal(0.0, ContingencyTableStatistics.MutualInformation(table));
    }

    [Theory]
    [MemberData(nameof(Statistics))]
    public void NoObservations_GiveNaN(string name)
    {
        Assert.Equal(double.NaN, s_statistics[name](Matrix.Create<double>([0, 0, 0, 0], 2, 2)));
    }

    [Fact]
    public void PerfectAssociation_IsExactlyOne()
    {
        var table = Matrix.Create<int>([7, 0, 0, 0, 11, 0, 0, 0, 3], 3, 3);
        var reversed = Matrix.Create<int>([0, 0, 7, 0, 11, 0, 3, 0, 0], 3, 3);

        Assert.Equal(1.0, ContingencyTableStatistics.CramersV(table));
        Assert.Equal(1.0, ContingencyTableStatistics.CramersV(reversed));
        Assert.Equal(1.0, ContingencyTableStatistics.PolychoricCorrelation(table));
        Assert.Equal(-1.0, ContingencyTableStatistics.PolychoricCorrelation(reversed));
        Assert.Equal(1.0, ContingencyTableStatistics.Phi(Matrix.Create<int>([7, 0, 0, 4], 2, 2)));
        Assert.Equal(-1.0, ContingencyTableStatistics.Phi(Matrix.Create<int>([0, 7, 4, 0], 2, 2)));

        // The information is then all the uncertainty about the row.
        var entropy = ((7.0 * Math.Log(3.0)) + (11.0 * Math.Log(21.0 / 11.0)) + (3.0 * Math.Log(7.0))) / 21.0;
        Assert.Equal(entropy, ContingencyTableStatistics.MutualInformation(table), Tolerance);
    }

    [Theory]
    [InlineData(0, 5, 6, 7, -1)]
    [InlineData(5, 0, 6, 7, 1)]
    [InlineData(5, 6, 0, 7, 1)]
    [InlineData(5, 6, 7, 0, -1)]
    public void Tetrachoric_WithOneZero_IsOneOrMinusOne(int a, int b, int c, int d, double expected)
    {
        var table = Matrix.Create<int>([a, b, c, d], 2, 2);

        Assert.Equal(expected, ContingencyTableStatistics.TetrachoricCorrelation(table));
        Assert.True(Math.Abs(ContingencyTableStatistics.Phi(table)) < 1.0);
    }

    [Fact]
    public void Polychoric_WithNoPairInTheOppositeOrder_IsOne()
    {
        Assert.Equal(
            1.0, ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<int>([4, 2, 0, 0, 3, 5], 2, 3)));
        Assert.Equal(
            -1.0, ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<int>([0, 2, 4, 5, 3, 0], 2, 3)));
        Assert.InRange(
            ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<int>([4, 2, 1, 0, 3, 5], 2, 3)), 0.5, 0.999);
    }

    [Fact]
    public void IndependentRowsAndColumns_GiveZero()
    {
        int[][] tables = [[3, 6, 5, 10], [1, 2, 3, 2, 4, 6], [1, 2, 3, 2, 4, 6, 7, 14, 21]];

        foreach (var counts in tables)
        {
            var table = Matrix.Create<int>(counts, counts.Length == 9 ? 3 : 2, counts.Length == 4 ? 2 : 3);
            Assert.Equal(0.0, ContingencyTableStatistics.CramersV(table));
            Assert.Equal(0.0, ContingencyTableStatistics.MutualInformation(table));
            Assert.Equal(0.0, ContingencyTableStatistics.PolychoricCorrelation(table), 1e-15);
        }

        Assert.Equal(0.0, ContingencyTableStatistics.Phi(Matrix.Create<int>(tables[0], 2, 2)));
    }

    [Fact]
    public void WeakAssociation_KeepsItsDigits()
    {
        // The counts are above 2^53 in total, and differ by one.
        const long Count = 5_000_000_000_000_000;
        long[] counts = [Count, Count, Count, Count + 1];
        var table = Matrix.Create<long>(counts, 2, 2);
        var phi = ExactPhi(counts);

        Assert.Equal(phi, ContingencyTableStatistics.Phi(table), Tolerance * phi);
        Assert.Equal(phi, ContingencyTableStatistics.CramersV(table), Tolerance * phi);

        // For a weak association the information is half the square of phi, and the next term is far smaller.
        var information = 0.5 * phi * phi;
        Assert.Equal(information, ContingencyTableStatistics.MutualInformation(table), 1e-13 * information);
    }

    [Fact]
    public void Phi_OfRandomCounts_MatchesWholeNumberArithmetic()
    {
        var random = new Philox(20);

        for (var i = 0; i < 500; i++)
        {
            var limit = 1L << random.NextInt32(2, 62);
            var counts = Enumerable.Range(0, 4).Select(_ => random.NextInt64(1, limit)).ToArray();
            var expected = ExactPhi(counts);
            var table = Matrix.Create<long>(counts, 2, 2);

            Assert.Equal(expected, ContingencyTableStatistics.Phi(table), 1e-15 * Math.Abs(expected));
            Assert.Equal(Math.Abs(expected), ContingencyTableStatistics.CramersV(table), 1e-15 * Math.Abs(expected));
        }
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e-10)]
    [InlineData(1e300)]
    public void Scale_DoesNotMatter(double scale)
    {
        double[] counts = [20, 10, 4, 10, 20, 9];
        var table = Matrix.Create<double>(counts, 2, 3);
        var scaled = Matrix.Create<double>([.. counts.Select(count => count * scale)], 2, 3);

        Assert.Equal(
            ContingencyTableStatistics.CramersV(table), ContingencyTableStatistics.CramersV(scaled), Tolerance);
        Assert.Equal(
            ContingencyTableStatistics.MutualInformation(table),
            ContingencyTableStatistics.MutualInformation(scaled),
            Tolerance);
        Assert.Equal(
            ContingencyTableStatistics.PolychoricCorrelation(table),
            ContingencyTableStatistics.PolychoricCorrelation(scaled),
            Tolerance);
    }

    [Theory]
    [InlineData(1e-20)]
    [InlineData(1e-300)]
    [InlineData(double.Epsilon)]
    public void Polychoric_WithTinyWeights_Ends(double tiny)
    {
        // The correlation is cos(2πp), where p is the tiny share, and that rounds to one.
        Assert.Equal(
            1.0, ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<double>([1, tiny, tiny, 1], 2, 2)));
        Assert.Equal(
            -1.0, ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<double>([tiny, 1, 1, tiny], 2, 2)));
    }

    [Fact]
    public void Polychoric_WithWeightsThatDifferByThirtyDigits_Ends()
    {
        double[] counts = [1, 1e30, 0, 0, 2.5e18, 0, 0, 1, 1, 0, 1, 1, 1e30, 1, 0, 0];

        Assert.InRange(ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<double>(counts, 4, 4)), -1.0, 0.0);
    }

    [Theory]
    [InlineData(3e10, 3e19)]
    [InlineData(3e19, 3e10)]
    public void Tetrachoric_WhereTheSearchTriesATinyCorrelation_IsExact(double upperRight, double lowerLeft)
    {
        // The slope of the likelihood is far steeper at 0.46, the first correlation above zero to be tried, than at
        // zero. The search then tries one of about 1e-9. The expected value is from mpmath.
        var table = Matrix.Create<double>([1e30, upperRight, lowerLeft, 1], 2, 2);

        Assert.Equal(0.0017053135092988807, ContingencyTableStatistics.TetrachoricCorrelation(table), Tolerance);
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(1_000_000_000)]
    [InlineData(1_000_000_000_000_000)]
    public void Polychoric_AfterReversingBothOrders_IsTheSame(long k)
    {
        // The middle cell has a tiny probability. For a large k the correlation is about 0.0582 / k.
        var table = Matrix.Create<long>([k, 0, 2 * k, 0, 1, 0, 2 * k, 0, 4 * k], 3, 3);
        var reversed = Matrix.Create<long>([4 * k, 0, 2 * k, 0, 1, 0, 2 * k, 0, k], 3, 3);
        var correlation = ContingencyTableStatistics.PolychoricCorrelation(table);

        Assert.Equal(correlation, ContingencyTableStatistics.PolychoricCorrelation(reversed), Tolerance);
        Assert.InRange(correlation, 0.0, 0.1 / k);
    }

    [Theory]
    [InlineData(1e3)]
    [InlineData(1e9)]
    [InlineData(1e18)]
    public void Polychoric_OfRandomWeights_DoesNotDependOnTheOrientation(double largest)
    {
        var random = new Philox(1979);

        for (var i = 0; i < 30; i++)
        {
            var (rows, columns) = (random.NextInt32(2, 6), random.NextInt32(2, 6));
            var counts = new double[rows * columns];
            var transposed = new double[counts.Length];

            for (var j = 0; j < counts.Length; j++)
            {
                counts[j] = Math.Pow(largest, random.NextInt32(3) == 0 ? random.NextDouble() : random.NextInt32(2));
                transposed[(j % columns * rows) + (j / columns)] = counts[j];
            }

            var expected = ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<double>(counts, rows, columns));
            Assert.Equal(
                expected,
                ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<double>(transposed, columns, rows)),
                1e-12);

            Array.Reverse(counts);
            Assert.Equal(
                expected,
                ContingencyTableStatistics.PolychoricCorrelation(Matrix.Create<double>(counts, rows, columns)),
                1e-12);
        }
    }

    [Fact]
    public void MutualInformation_KeepsATermWhoseShareIsTooSmallForADouble()
    {
        // The row determines the column, so this is the entropy of the row.
        var diagonal = Matrix.Create<double>([1e200, 0, 0, 0, 1e200, 0, 0, 0, 1e-200], 3, 3);
        Assert.Equal(Math.Log(2.0), ContingencyTableStatistics.MutualInformation(diagonal), Tolerance);

        // The expected share of the first cell is 1e-48, and its own share of 1e-324 is next to nothing.
        var corner = Matrix.Create<double>([1e-300, 1, 1, 1e24], 2, 2);
        Assert.Equal(1e-48, ContingencyTableStatistics.MutualInformation(corner), 1e-61);
    }

    [Fact]
    public void MutualInformation_KeepsTheEntropyOfARareCategory()
    {
        // The row determines the column. For the smaller share p ≈ 2⁻¹⁰⁷⁵ the entropy is p(1 − ln p)
        // to first order, or (1 + 1075 ln 2) / 2 ≈ 373.07 times the smallest positive double.
        var table = Matrix.Create<BigInteger>([BigInteger.One << 1075, 0, 0, 1], 2, 2);
        Assert.Equal(373 * double.Epsilon, ContingencyTableStatistics.MutualInformation(table));
    }

    [Fact]
    public void MutualInformation_OfALargeTable_AddsUpWithoutRounding()
    {
        var counts = new int[10_000];

        for (var i = 0; i < 100; i++)
        {
            counts[101 * i] = 1;
        }

        Assert.Equal(
            Math.Log(100.0), ContingencyTableStatistics.MutualInformation(Matrix.Create<int>(counts, 100, 100)), 2e-15);
    }

    [Fact]
    public void CramersV_DoesNotLoseASmallAssociation()
    {
        // The first two columns have the same proportions, so merging them does not change V, which is t / (1 + t).
        const double T = 1e-200;
        var split = Matrix.Create<double>([1, 1, 2 * T, T, T, 0], 2, 3);
        var merged = Matrix.Create<double>([2, 2 * T, 2 * T, 0], 2, 2);

        Assert.Equal(T, ContingencyTableStatistics.CramersV(split), Tolerance * T);
        Assert.Equal(T, ContingencyTableStatistics.CramersV(merged), Tolerance * T);
    }

    [Fact]
    public void Polychoric_HandlesACellWithAlmostNoProbability()
    {
        // The model gives the single count at the top right a probability of about 1e-1264, far below the smallest
        // double. mpmath finds that the slope of the likelihood changes sign within 1e-14 of this value.
        var table = Matrix.Create<int>([100_000, 300, 1, 400, 500_000, 200, 0, 350, 90_000], 3, 3);

        Assert.Equal(0.9995889037334722, ContingencyTableStatistics.PolychoricCorrelation(table), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Statistics))]
    public void ExchangingRowsWithColumns_ChangesNothing(string name)
    {
        var table = Matrix.Create<double>([31, 7, 12, 18], 2, 2);
        var transposed = Matrix.Create<double>([31, 12, 7, 18], 2, 2);

        Assert.Equal(s_statistics[name](table), s_statistics[name](transposed), Tolerance);
    }

    [Fact]
    public void Polychoric_DependsOnTheOrder_AndVDoesNot()
    {
        var table = Matrix.Create<int>([20, 5, 2, 6, 18, 7, 1, 6, 22], 3, 3);
        var shuffled = Matrix.Create<int>([5, 20, 2, 18, 6, 7, 6, 1, 22], 3, 3);

        Assert.Equal(
            ContingencyTableStatistics.CramersV(table), ContingencyTableStatistics.CramersV(shuffled), Tolerance);
        Assert.True(
            ContingencyTableStatistics.PolychoricCorrelation(table)
                > ContingencyTableStatistics.PolychoricCorrelation(shuffled) + 0.1);
    }

    [Fact]
    public void EveryOverloadAndNumberType_GivesTheSameResult()
    {
        AssertSame<int>([20, 10, 11, 25]);
        AssertSame<byte>([20, 10, 11, 25]);
        AssertSame<float>([20, 10, 11, 25]);
        AssertSame<decimal>([20, 10, 11, 25]);
        AssertSame<BigInteger>([20, 10, 11, 25]);
        AssertSame<Half>([(Half)20, (Half)10, (Half)11, (Half)25]);

        static void AssertSame<T>(T[] counts)
            where T : struct, INumber<T>
        {
            var expected = Matrix.Create<double>([20, 10, 11, 25], 2, 2);
            var matrix = Matrix.Create<T>(counts, 2, 2);
            ReadOnlyNumericMatrix<T> readOnly = matrix;

            // The table sits in every second place of a larger block.
            var block = new T[8];

            for (var i = 0; i < 4; i++)
            {
                block[2 * i] = counts[i];
                block[(2 * i) + 1] = T.CreateChecked(99);
            }

            var span = new TensorSpan<T>(block, [2, 2], [4, 2]);
            var readOnlySpan = span.AsReadOnlyTensorSpan();

            var phi = ContingencyTableStatistics.Phi(expected);
            Assert.Equal(phi, ContingencyTableStatistics.Phi(matrix));
            Assert.Equal(phi, ContingencyTableStatistics.Phi(readOnly));
            Assert.Equal(phi, ContingencyTableStatistics.Phi(span));
            Assert.Equal(phi, ContingencyTableStatistics.Phi(readOnlySpan));

            var v = ContingencyTableStatistics.CramersV(expected);
            Assert.Equal(v, ContingencyTableStatistics.CramersV(matrix));
            Assert.Equal(v, ContingencyTableStatistics.CramersV(readOnly));
            Assert.Equal(v, ContingencyTableStatistics.CramersV(span));
            Assert.Equal(v, ContingencyTableStatistics.CramersV(readOnlySpan));

            var information = ContingencyTableStatistics.MutualInformation(expected);
            Assert.Equal(information, ContingencyTableStatistics.MutualInformation(matrix));
            Assert.Equal(information, ContingencyTableStatistics.MutualInformation(readOnly));
            Assert.Equal(information, ContingencyTableStatistics.MutualInformation(span));
            Assert.Equal(information, ContingencyTableStatistics.MutualInformation(readOnlySpan));

            var tetrachoric = ContingencyTableStatistics.TetrachoricCorrelation(expected);
            Assert.Equal(tetrachoric, ContingencyTableStatistics.TetrachoricCorrelation(matrix));
            Assert.Equal(tetrachoric, ContingencyTableStatistics.TetrachoricCorrelation(readOnly));
            Assert.Equal(tetrachoric, ContingencyTableStatistics.TetrachoricCorrelation(span));
            Assert.Equal(tetrachoric, ContingencyTableStatistics.TetrachoricCorrelation(readOnlySpan));

            Assert.Equal(tetrachoric, ContingencyTableStatistics.PolychoricCorrelation(matrix));
            Assert.Equal(tetrachoric, ContingencyTableStatistics.PolychoricCorrelation(readOnly));
            Assert.Equal(tetrachoric, ContingencyTableStatistics.PolychoricCorrelation(span));
            Assert.Equal(tetrachoric, ContingencyTableStatistics.PolychoricCorrelation(readOnlySpan));
        }
    }

    private static double ExactPhi(long[] counts)
    {
        BigInteger a = counts[0], b = counts[1], c = counts[2], d = counts[3];
        var difference = (a * d) - (b * c);
        var square = new ExactFraction(difference * difference, (a + b) * (c + d) * (a + c) * (b + d));
        return difference.Sign * ExactFraction.Sqrt(square).ToDouble();
    }
}
