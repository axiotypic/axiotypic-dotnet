// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares the transform with factors that <c>ReferenceValues/lkj.py</c> calculates with at least 80 digits, and checks
/// its inverse, layouts and arguments.
/// </summary>
/// <remarks>
/// The tolerances count roundings, each at most <see cref="Step"/> relative to its result. They allow the hyperbolic
/// functions of the platform four roundings each.
/// </remarks>
public sealed class CorrelationCholeskyTests
{
    private const double Step = 1.0 / (1L << 53);
    private const double Untouched = -77.0;

    private static readonly JsonElement s_cases = ReferenceFile.Load("lkj.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Names))]
    public void Constrain_MatchesTheReference(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var order = reference.GetProperty("order").GetInt32();
        var expected = ReferenceFile.Doubles(reference.GetProperty("factor"));
        var actual = Constrain(ReferenceFile.Doubles(reference.GetProperty("coordinates")), order);

        // Column j is a product of j hyperbolic secants and a tangent. A secant costs five roundings with its division,
        // and a tangent costs five with its product. The reference itself is rounded once.
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                var entry = (i * order) + j;
                AssertWithin(expected[entry], actual[entry], ((5 * (j + 1)) + 1) * Step * Math.Abs(expected[entry]));
            }
        }
    }

    [Fact]
    public void ThreeCoefficients_GiveTheKnownFactorCorrelationsAndDeterminant()
    {
        // docs/multiple-varying-slopes.md works this example out by hand.
        var factor = Constrain([Math.Log(4), -Math.Log(9), Math.Log(4)], 3);

        // An entry takes up to 15 roundings, as above. The logarithms add their own error, of at most two steps in the
        // partial correlation, for each of the two coordinates that an entry depends on.
        const double Limit = 20 * Step;
        double[] expected = [1, 0, 0, 0.6, 0.8, 0, -0.8, 0.36, 0.48];
        for (var i = 0; i < expected.Length; i++)
        {
            AssertWithin(expected[i], factor[i], Limit);
        }

        // Each correlation adds at most two products of two entries that are at most one.
        AssertWithin(0.6, Correlation(factor, 3, 1, 0), 5 * Limit);
        AssertWithin(-0.8, Correlation(factor, 3, 2, 0), 5 * Limit);
        AssertWithin(-0.192, Correlation(factor, 3, 2, 1), 5 * Limit);

        // The determinant is the square of the product of the diagonal.
        var root = factor[0] * factor[4] * factor[8];
        AssertWithin(0.147456, root * root, 5 * Limit);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Unconstrain_ReturnsTheCoordinates(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var order = reference.GetProperty("order").GetInt32();
        AssertRoundTrip(ReferenceFile.Doubles(reference.GetProperty("coordinates")), order);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(60)]
    public void Unconstrain_ReturnsManySeededCoordinates(int order)
    {
        var rng = new Pcg64Dxsm(64);
        for (var repeat = 0; repeat < (order < 10 ? 200 : 5); repeat++)
        {
            // The scales run from close to independent to close to singular. Half the sum of 59 coordinates of scale 6
            // is about 140 at most, and the diagonal goes out of range at 708.
            var scale = 0.6 * Math.Pow(10, (repeat % 5) - 3);
            var t = NormalDistribution.Standard.Sample(order * (order - 1) / 2, rng);
            for (var k = 0; k < t.Length; k++)
            {
                t[k] *= scale;
            }

            AssertRoundTrip(t, order);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void EveryLayoutGivesTheSameBitsAndLeavesItsPaddingAlone(int order)
    {
        var t = Coordinates(order);
        var dense = Constrain(t, order);
        foreach (var (row, column) in Layouts(order))
        {
            var storage = new double[3 + (row * order) + (column * order)];
            Array.Fill(storage, Untouched);
            var view = new TensorSpan<double>(storage, 3, [order, order], [row, column]);
            CorrelationCholesky.Constrain(t, view);

            var expected = new double[storage.Length];
            Array.Fill(expected, Untouched);
            for (var i = 0; i < order; i++)
            {
                for (var j = 0; j < order; j++)
                {
                    expected[3 + (i * row) + (j * column)] = dense[(i * order) + j];
                }
            }

            AssertBits(expected, storage);

            // The inverse must not read the padding either.
            var fromDense = new double[t.Length];
            var fromView = new double[t.Length];
            storage.AsSpan().Replace(Untouched, double.NaN);
            CorrelationCholesky.Unconstrain(Matrix(dense, order), fromDense);
            CorrelationCholesky.Unconstrain(view, fromView);
            AssertBits(fromDense, fromView);
        }
    }

    [Fact]
    public void AMatrixOfOrderOneHasNoCoordinates()
    {
        double[] factor = [Untouched];
        CorrelationCholesky.Constrain([], new TensorSpan<double>(factor, [1, 1]));
        Assert.Equal(1.0, factor[0]);
        CorrelationCholesky.Unconstrain(Matrix(factor, 1), []);
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 2, 0)]
    [InlineData(2, 2, 2)]
    [InlineData(3, 3, 2)]
    [InlineData(3, 3, 4)]
    [InlineData(3, 2, 3)]
    [InlineData(2, 3, 3)]
    [InlineData(0, 0, 0)]
    public void WrongShapesAreRejectedBeforeAnythingIsWritten(int rows, int columns, int count)
    {
        var matrix = new double[rows * columns];
        var t = new double[count];
        Array.Fill(matrix, Untouched);
        Assert.Throws<NumericsArgumentException>(
            () => CorrelationCholesky.Constrain(t, new TensorSpan<double>(matrix, [rows, columns])));
        Assert.All(matrix, v => Assert.Equal(Untouched, v));

        Array.Clear(matrix);
        for (var i = 0; i < Math.Min(rows, columns); i++)
        {
            matrix[(i * columns) + i] = 1.0;
        }

        Array.Fill(t, Untouched);
        Assert.Throws<NumericsArgumentException>(
            () => CorrelationCholesky.Unconstrain(new ReadOnlyTensorSpan<double>(matrix, [rows, columns]), t));
        Assert.All(t, v => Assert.Equal(Untouched, v));
    }

    [Fact]
    public void AVectorIsNotAFactor()
    {
        Assert.Throws<NumericsArgumentException>(
            () => CorrelationCholesky.Constrain([0.5], new TensorSpan<double>(new double[4])));
        Assert.Throws<NumericsArgumentException>(
            () => CorrelationCholesky.Unconstrain(new ReadOnlyTensorSpan<double>([1.0, 0, 0, 1]), new double[1]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ACoordinateThatIsNotFiniteIsRejected(double value)
    {
        var factor = new double[9];
        Array.Fill(factor, Untouched);
        Assert.Throws<NumericsArgumentException>(
            () => CorrelationCholesky.Constrain([0.1, 0.2, value], new TensorSpan<double>(factor, [3, 3])));
        Assert.All(factor, v => Assert.Equal(Untouched, v));
    }

    [Fact]
    public void ADiagonalBelowTheRangeOfADoubleThrowsBeforeAnythingIsWritten()
    {
        // The last diagonal entry is close to 4 exp(-(700 + 800) / 2), but each secant alone is in range.
        var factor = new double[9];
        Array.Fill(factor, Untouched);
        Assert.Throws<ArithmeticException>(
            () => CorrelationCholesky.Constrain([0.1, 700, -800], new TensorSpan<double>(factor, [3, 3])));
        Assert.Throws<ArithmeticException>(
            () => CorrelationCholesky.Constrain([double.MaxValue, 0, 0], new TensorSpan<double>(factor, [3, 3])));
        Assert.All(factor, v => Assert.Equal(Untouched, v));
    }

    [Fact]
    public void ADiagonalMustBeANormalDouble()
    {
        // The diagonal entry is close to 2 exp(-t / 2). That is 2.4e-308 for the first coordinate, and 9e-309 for the
        // second, which a double can hold only with fewer digits.
        var factor = Constrain([1418], 2);
        Assert.True(double.IsNormal(factor[3]));

        Array.Fill(factor, Untouched);
        Assert.Throws<ArithmeticException>(
            () => CorrelationCholesky.Constrain([1420], new TensorSpan<double>(factor, [2, 2])));
        Assert.All(factor, v => Assert.Equal(Untouched, v));
    }

    [Theory]
    [InlineData(2, 9e-13, true)]
    [InlineData(2, -9e-13, true)]
    [InlineData(2, 1.1e-12, false)]
    [InlineData(2, -1.1e-12, false)]
    [InlineData(3000, 1.3e-12, true)] // The limit is 3000 x 2^-51, which is 1.33e-12.
    [InlineData(3000, -1.4e-12, false)]
    public void ARowCanMissUnitLengthByRounding(int order, double error, bool isAccepted)
    {
        var factor = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            factor[(i * order) + i] = 1.0;
        }

        factor[0] += error;
        var t = new double[order * (order - 1) / 2];
        var thrown = Record.Exception(() => CorrelationCholesky.Unconstrain(Matrix(factor, order), t));
        if (isAccepted)
        {
            Assert.Null(thrown);
        }
        else
        {
            Assert.IsType<NumericsArgumentException>(thrown);
        }
    }

    [Fact]
    public void ADiagonalTooSmallToDivideByStillHasAnInverse()
    {
        // The diagonal is the smallest double, 2^-1074. The coordinate is 2 asinh(2^1074), which is 2150 ln 2.
        // The logarithm and the product take four roundings.
        var t = new double[1];
        CorrelationCholesky.Unconstrain(Matrix([1, 0, -1, double.Epsilon], 2), t);
        AssertWithin(-2150 * Math.Log(2), t[0], 4 * Step * 1500);
    }

    [Theory]
    [InlineData("above the diagonal", new[] { 1, 0.1, 0, 1 })]
    [InlineData("NaN above the diagonal", new[] { 1, double.NaN, 0, 1 })]
    [InlineData("zero diagonal", new[] { 1.0, 0, 1, 0 })]
    [InlineData("negative diagonal", new[] { 1, 0, 0.6, -0.8 })]
    [InlineData("negative first entry", new[] { -1, 0, 0.6, 0.8 })]
    [InlineData("NaN diagonal", new[] { 1, 0, 0.6, double.NaN })]
    [InlineData("infinite diagonal", new[] { 1, 0, 0.6, double.PositiveInfinity })]
    [InlineData("NaN below the diagonal", new[] { 1, 0, double.NaN, 1 })]
    [InlineData("infinite entry below the diagonal", new[] { 1, 0, double.NegativeInfinity, 1 })]
    [InlineData("long row", new[] { 1, 0, 0.6, 0.8 + 1e-11 })]
    [InlineData("short row", new[] { 1, 0, 0.6, 0.8 - 1e-11 })]
    [InlineData("long first row", new[] { 1 + 1e-11, 0, 0.6, 0.8 })]
    [InlineData("covariance factor", new[] { 2, 0, 1.2, 1.6 })]
    public void AMalformedFactorIsRejectedBeforeAnythingIsWritten(string fault, double[] factor)
    {
        double[] t = [Untouched];
        Assert.Throws<NumericsArgumentException>(() => CorrelationCholesky.Unconstrain(Matrix(factor, 2), t));
        Assert.True(t[0] == Untouched, fault);
        Assert.Throws<NumericsArgumentException>(
            () => new LkjCorrelationDistribution(2, 1).LogDensityOfFactor(Matrix(factor, 2)));
    }

    [Fact]
    public void AFactorFromACholeskyFactorizationIsAccepted()
    {
        // Its rows have unit length only to within rounding.
        const int Order = 40;
        var factor = Constrain(Coordinates(Order), Order);
        var matrix = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            matrix[(i * Order) + i] = 1.0;
            for (var j = 0; j < i; j++)
            {
                matrix[(i * Order) + j] = matrix[(j * Order) + i] = Correlation(factor, Order, i, j);
            }
        }

        var lower = CholeskyFactorization.Create(Matrix(matrix, Order)).GetL().ToRowMajor();
        CorrelationCholesky.Unconstrain(Matrix(lower, Order), new double[Order * (Order - 1) / 2]);
    }

    [Fact]
    public void OverlapIsRejectedBeforeAnythingIsWritten()
    {
        // The view has order 2 and a stride of 3, so elements 2 and 5 are padding.
        double[] original = [1, 0, 0.3, 0.6, 0.8, 0.4];
        for (var at = 0; at < original.Length; at++)
        {
            var storage = (double[])original.Clone();
            var isPadding = at is 2 or 5;
            var forward = Record.Exception(() => CorrelationCholesky.Constrain(
                storage.AsSpan(at, 1), new TensorSpan<double>(storage, [2, 2], [3, 1])));
            if (isPadding)
            {
                Assert.Null(forward);
                AssertWithin(Math.Tanh(0.5 * original[at]), storage[3], 5 * Step);
            }
            else
            {
                Assert.Equal("lower", Assert.IsType<NumericsArgumentException>(forward).ParamName);
                AssertBits(original, storage);
            }

            storage = (double[])original.Clone();
            var inverse = Record.Exception(() => CorrelationCholesky.Unconstrain(
                new ReadOnlyTensorSpan<double>(storage, [2, 2], [3, 1]), storage.AsSpan(at, 1)));
            if (isPadding)
            {
                Assert.Null(inverse);
                AssertWithin(Math.Log(4), storage[at], 64 * Step);
            }
            else
            {
                Assert.Equal("t", Assert.IsType<NumericsArgumentException>(inverse).ParamName);
                AssertBits(original, storage);
            }
        }
    }

    [Fact]
    public void ADestinationThatRepeatsItsElementsIsRejected()
    {
        double[] storage = [Untouched, Untouched];
        Assert.Throws<NumericsArgumentException>(
            () => CorrelationCholesky.Constrain([0.5], new TensorSpan<double>(storage, [2, 2], [0, 1])));
        Assert.Throws<NumericsArgumentException>(
            () => new LkjCorrelationDistribution(2, 1)
                .SampleFactor(new Pcg64Dxsm(1), new TensorSpan<double>(storage, [2, 2], [0, 1])));
        Assert.Equal([Untouched, Untouched], storage);
    }

    /// <summary>
    /// Gets row and column strides for a square matrix: dense, padded, transposed, and both together.
    /// </summary>
    internal static IEnumerable<(int Row, int Column)> Layouts(int order)
    {
        return [(order, 1), (order + 2, 1), (1, order), (1, order + 3), (2 * order, 2), (3, 3 * order)];
    }

    internal static double[] Constrain(double[] t, int order)
    {
        var factor = new double[order * order];
        Array.Fill(factor, double.NaN);
        CorrelationCholesky.Constrain(t, new TensorSpan<double>(factor, [order, order]));
        return factor;
    }

    internal static ReadOnlyTensorSpan<double> Matrix(double[] values, int order) => new(values, [order, order]);

    internal static double[] Coordinates(int order)
    {
        return [.. Enumerable.Range(0, order * (order - 1) / 2).Select(k => 1.5 * Math.Sin(k + 0.4))];
    }

    internal static void AssertBits(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));
    }

    internal static void AssertWithin(double expected, double actual, double limit)
    {
        var error = Math.Abs(actual - expected);
        Assert.True(error <= limit, $"Expected {expected:R}, got {actual:R}. The error is {error:E2}, not {limit:E2}.");
    }

    internal static double Correlation(double[] factor, int order, int i, int j)
    {
        var sum = 0.0;
        for (var k = 0; k <= j; k++)
        {
            sum += factor[(i * order) + k] * factor[(j * order) + k];
        }

        return sum;
    }

    private static void AssertRoundTrip(double[] t, int order)
    {
        var actual = new double[t.Length];
        CorrelationCholesky.Unconstrain(Matrix(Constrain(t, order), order), actual);

        // An entry has a relative error of at most 5 q roundings, and so has the length of the rest of its row. The
        // square roots that build that length add 2 q, and the ratio one more. An error e in x moves 2 asinh(x) by at
        // most 2 e x / sqrt(1 + x^2), so by 2 e. The function itself and the product add five relative to t.
        for (var k = 0; k < t.Length; k++)
        {
            AssertWithin(t[k], actual[k], ((2 * ((12 * order) + 1)) + (5 * Math.Abs(t[k]))) * Step);
        }
    }
}
