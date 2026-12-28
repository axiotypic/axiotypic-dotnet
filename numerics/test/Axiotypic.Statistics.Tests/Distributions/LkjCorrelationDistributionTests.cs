// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Numerics.CorrelationCholeskyTests;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Compares the densities with values that <c>ReferenceValues/lkj.py</c> derives from the published density of a
/// correlation matrix with at least 80 digits, and the draws with known moments and distributions.
/// </summary>
public sealed class LkjCorrelationDistributionTests
{
    private const double Step = 1.0 / (1L << 53);

    private static readonly JsonElement s_reference = ReferenceFile.Load("lkj.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Fact]
    public void LogBetaHalf_MatchesTheReference()
    {
        foreach (var entry in s_reference.GetProperty("log_beta_half").EnumerateArray())
        {
            // Each of about eight terms is no larger than 1.2 + |ln(shape)|, and takes at most two roundings.
            var shape = entry.GetProperty("shape").GetDouble();
            var limit = 16 * Step * (1.2 + Math.Abs(Math.Log(shape)));
            AssertWithin(entry.GetProperty("value").GetDouble(), LkjCorrelationDistribution.LogBetaHalf(shape), limit);
        }
    }

    // Each density is a sum of n products of a shape and a logarithm, and of n constants. The reference gives the sum of
    // their sizes. A logarithm has a relative error of at most 10 roundings, a constant at most 16 on the scale above,
    // and n additions give n more. A limit in proportion to that sum is known before either density is.
    [Theory]
    [MemberData(nameof(Names))]
    public void LogDensityOfCoordinates_MatchesTheReference(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var t = ReferenceFile.Doubles(reference.GetProperty("coordinates"));
        var limit = (32 + (2 * t.Length)) * Step * reference.GetProperty("coordinates_scale").GetDouble();
        AssertWithin(reference.GetProperty("log_density_of_coordinates").GetDouble(),
            Create(reference).LogDensityOfCoordinates(t), limit);
    }

    // The factor is itself rounded. Rounding the q entries of a row moves the logarithm of its diagonal by at most
    // 2 q + 16 roundings, relative to that logarithm, because the entries below the diagonal carry its digits when it is
    // near one. The sums over rows and columns add 2 q.
    [Theory]
    [MemberData(nameof(Names))]
    public void LogDensityOfFactor_MatchesTheReference(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var distribution = Create(reference);
        var factor = ReferenceFile.Doubles(reference.GetProperty("factor"));
        var limit = (32 + (4 * distribution.Order)) * Step * reference.GetProperty("factor_scale").GetDouble();
        AssertWithin(reference.GetProperty("log_density_of_factor").GetDouble(),
            distribution.LogDensityOfFactor(Matrix(factor, distribution.Order)), limit);
    }

    /// <summary>
    /// A sampler compares two log densities. With a huge η their shared constant is so large that adding it more than
    /// once would round away the terms that differ.
    /// </summary>
    [Fact]
    public void ALargeConstantDoesNotHideAChangeInLogDensity()
    {
        var reference = s_reference.GetProperty("log_density_changes");
        var distribution = Create(reference);
        var order = distribution.Order;
        var t = new double[order * (order - 1) / 2];
        var independent = distribution.LogDensityOfCoordinates(t);
        Array.Fill(t, reference.GetProperty("coordinate").GetDouble());
        var coordinates = distribution.LogDensityOfCoordinates(t);

        var factor = Jacobi.Identity(order);
        var independentFactor = distribution.LogDensityOfFactor(Matrix(factor, order));
        for (var i = 1; i < order; i++)
        {
            factor[i * order] = reference.GetProperty("entry").GetDouble();
        }

        var changedFactor = distribution.LogDensityOfFactor(Matrix(factor, order));

        // Adding the constant rounds each of the two densities by at most half a unit in its last place. The changes are
        // about one, so their own rounding is far smaller.
        AssertWithin(reference.GetProperty("change_of_coordinates").GetDouble(), coordinates - independent,
            Math.BitIncrement(independent) - independent);
        AssertWithin(reference.GetProperty("change_of_factor").GetDouble(), changedFactor - independentFactor,
            Math.BitIncrement(independentFactor) - independentFactor);

        // The constant has one log beta function per coordinate, with the limit in LogBetaHalf_MatchesTheReference.
        var limit = t.Length * 16 * Step * (1.2 + Math.Log(distribution.Eta));
        AssertWithin(reference.GetProperty("log_density_of_independent_coordinates").GetDouble(), independent, limit);
        AssertWithin(reference.GetProperty("log_density_of_independent_factor").GetDouble(), independentFactor, limit);
    }

    [Theory]
    [InlineData(2, 1.0)]
    [InlineData(3, 0.5)]
    public void ANearlyZeroPowerKeepsTheChangeInFactorDensity(int order, double zeroAt)
    {
        // Only the second row changes. Its diagonal has exponent 2(η − 1) at order 2 and 2η − 1 at order 3.
        var eta = Math.BitIncrement(zeroAt);
        var distribution = new LkjCorrelationDistribution(order, eta);
        var factor = Jacobi.Identity(order);
        var independent = distribution.LogDensityOfFactor(Matrix(factor, order));
        factor[order] = 1;
        factor[order + 1] = Math.Exp(-700);
        var change = distribution.LogDensityOfFactor(Matrix(factor, order)) - independent;

        // The two log densities differ only in their last few digits. Allow one rounding of each.
        AssertWithin(-1400 * (eta - zeroAt), change, 2 * (Math.BitIncrement(independent) - independent));
    }

    [Fact]
    public void ThreeCoefficients_GiveTheKnownLogDensity()
    {
        // docs/multiple-varying-slopes.md prints twelve decimal places, so it is within 5e-13 of the exact value.
        var density = new LkjCorrelationDistribution(3, 2)
            .LogDensityOfCoordinates([Math.Log(4), -Math.Log(9), Math.Log(4)]);
        AssertWithin(-7.257344960465, density, 6e-13);
    }

    /// <summary>
    /// Checks every term of the change of variables, also with η = 1, where the density of the correlations is constant.
    /// The determinant comes from differences of the transform, not from a formula for its derivative.
    /// </summary>
    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 0.5)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 0.5)]
    [InlineData(4, 1)]
    [InlineData(4, 3)]
    public void TheTwoDensitiesDifferByTheJacobianOfTheTransform(int order, double eta)
    {
        // A central difference has an error of at most h^2 / 6 from truncation, because no third derivative exceeds
        // one, and 15 roundings over 2 h. With h = 2^-16 these are 4e-11 and 1.1e-10. The Jacobian is triangular with a
        // diagonal of at least 0.13 for these coordinates, so its inverse has entries well under 100. The log
        // determinant then moves by at most 6 * 6 * 100 * 1.5e-10, or 6e-7.
        const double Difference = 1.0 / (1 << 16);
        var t = Coordinates(order);
        var jacobian = new double[t.Length * t.Length];
        for (var column = 0; column < t.Length; column++)
        {
            var above = StrictFactor(t, column, Difference, order);
            var below = StrictFactor(t, column, -Difference, order);
            for (var row = 0; row < t.Length; row++)
            {
                jacobian[(row * t.Length) + column] = (above[row] - below[row]) / (2 * Difference);
            }
        }

        var distribution = new LkjCorrelationDistribution(order, eta);
        var factor = Matrix(Constrain(t, order), order);
        var logDeterminant = Math.Log(Math.Abs(Determinant(jacobian, t.Length)));
        AssertWithin(distribution.LogDensityOfFactor(factor) + logDeterminant,
            distribution.LogDensityOfCoordinates(t), 6e-7);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(20)]
    public void BothDensitiesIntegrateToOneAtOrderTwo(double eta)
    {
        // The quadrature is asked for 1e-10. Its estimate is conservative, so allow ten times that.
        var distribution = new LkjCorrelationDistribution(2, eta);
        var coordinates = Integrate.GaussKronrod(
            t => Math.Exp(distribution.LogDensityOfCoordinates([t])), -200, 200,
            new IntegrationOptions { AbsoluteTolerance = 1e-10, RelativeTolerance = 0 });
        Assert.True(coordinates.Converged);
        AssertWithin(1, coordinates.Value, 1e-9);

        // The angle whose sine is the correlation removes the infinite density at the ends when η is under one.
        var factor = Integrate.GaussKronrod(
            angle => Math.Exp(distribution.LogDensityOfFactor(
                Matrix([1, 0, Math.Sin(angle), Math.Cos(angle)], 2))) * Math.Cos(angle),
            -Math.PI / 2, Math.PI / 2,
            new IntegrationOptions { AbsoluteTolerance = 1e-10, RelativeTolerance = 0 });
        Assert.True(factor.Converged);
        AssertWithin(1, factor.Value, 1e-9);
    }

    [Fact]
    public void ExtremeInputsGiveFiniteDensitiesOrNegativeInfinity()
    {
        // ln sech(t / 2) is ln 2 - |t| / 2 far out, so with η = 1 the density at order 2 is -|t|, less constants that
        // cancel. A multiple of |t| below the range of a double is negative infinity.
        var uniform = new LkjCorrelationDistribution(2, 1);
        Assert.Equal(-double.MaxValue, uniform.LogDensityOfCoordinates([double.MaxValue]));
        Assert.Equal(-1e6, uniform.LogDensityOfCoordinates([-1e6]), 1e-9);
        Assert.Equal(double.NegativeInfinity,
            new LkjCorrelationDistribution(2, 4).LogDensityOfCoordinates([double.MaxValue]));

        // Twice the largest shape overflows, but the logarithms at the identity are all zero.
        foreach (var eta in new[] { double.Epsilon, 1e-300, 1e300, double.MaxValue })
        {
            var distribution = new LkjCorrelationDistribution(3, eta);
            Assert.True(double.IsFinite(distribution.LogDensityOfCoordinates([0, 0, 0])));
            Assert.True(double.IsFinite(distribution.LogDensityOfFactor(Matrix([1, 0, 0, 0, 1, 0, 0, 0, 1], 3))));
        }

        Assert.Equal(double.NegativeInfinity, new LkjCorrelationDistribution(2, double.MaxValue)
            .LogDensityOfFactor(Matrix(Constrain([10], 2), 2)));
    }

    /// <summary>
    /// The factor and correlations are for order 3 with η = 2, where each correlation has mean 0, second moment 1/6 and
    /// fourth moment 1/16. The limits are four standard errors.
    /// </summary>
    [Fact]
    public void TenThousandDrawsHaveTheKnownMoments()
    {
        AssertMoments(order: 3, eta: 2);
    }

    // The same limits for other orders and shapes. With a = η + (q - 2) / 2, a correlation has second moment
    // 1 / (2 a + 1) and fourth moment 3 / ((2 a + 1) (2 a + 3)).
    [Theory]
    [InlineData(2, 0.3)]
    [InlineData(4, 1)]
    [InlineData(5, 0.5)]
    public void EveryCorrelationHasTheSameMoments(int order, double eta)
    {
        AssertMoments(order, eta);
    }

    /// <summary>
    /// Checks the whole distribution of each coordinate. With the shape a of its column, sqrt(2 a) sinh(t / 2) has
    /// Student's t distribution with 2 a degrees of freedom.
    /// </summary>
    [Theory]
    [InlineData(2, 0.05)]
    [InlineData(2, 0.999)]
    [InlineData(2, 1e10)]
    [InlineData(4, 0.5)]
    [InlineData(4, 2)]
    public void EachDrawnCoordinateHasTheDistributionOfItsColumn(int order, double eta)
    {
        const int Count = 10_000;
        var distribution = new LkjCorrelationDistribution(order, eta);
        var rng = new Pcg64Dxsm(20_090_408);
        var size = order * (order - 1) / 2;
        var draws = new double[size][];
        for (var k = 0; k < size; k++)
        {
            draws[k] = new double[Count];
        }

        var factor = new double[order * order];
        var t = new double[size];
        for (var n = 0; n < Count; n++)
        {
            distribution.SampleFactor(rng, new TensorSpan<double>(factor, [order, order]));
            CorrelationCholesky.Unconstrain(Matrix(factor, order), t);
            for (var k = 0; k < size; k++)
            {
                draws[k][n] = t[k];
            }
        }

        // The largest gap between the two cumulative distributions exceeds x / sqrt(n) with a probability of about
        // 2 exp(-2 x^2) (Kolmogorov). For x = 2.5 that is 7e-6.
        for (int i = 1, k = 0; i < order; i++)
        {
            for (var j = 0; j < i; j++, k++)
            {
                var degreesOfFreedom = (2 * eta) + (order - 2 - j);
                var student = new StudentTDistribution(degreesOfFreedom);
                Array.Sort(draws[k]);
                var gap = 0.0;
                for (var n = 0; n < Count; n++)
                {
                    var probability = student.CumulativeProbability(
                        Math.Sqrt(degreesOfFreedom) * Math.Sinh(0.5 * draws[k][n]));
                    gap = Math.Max(gap, Math.Max(probability - ((double)n / Count), ((n + 1.0) / Count) - probability));
                }

                Assert.True(gap * Math.Sqrt(Count) <= 2.5, $"Coordinate {k}: {gap * Math.Sqrt(Count):F3}");
            }
        }
    }

    [Fact]
    public void ADrawKeepsItsPositiveDiagonalWhenACorrelationRoundsToOne()
    {
        // A coordinate beyond 38 rounds its correlation to one. The chance is about exp(-38 / 20), or 15%, so 1,000
        // draws have many. The chance of one beyond the range, at 1,416, is below exp(-70).
        var distribution = new LkjCorrelationDistribution(2, 0.05);
        var rng = new Pcg64Dxsm(1);
        var factor = new double[4];
        var t = new double[1];
        var rounded = 0;
        for (var n = 0; n < 1000; n++)
        {
            distribution.SampleFactor(rng, new TensorSpan<double>(factor, [2, 2]));
            Assert.True(factor[3] > 0);
            CorrelationCholesky.Unconstrain(Matrix(factor, 2), t);
            Assert.True(double.IsFinite(distribution.LogDensityOfCoordinates(t)));
            rounded += Math.Abs(factor[2]) == 1.0 ? 1 : 0;
        }

        Assert.True(rounded >= 50);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(17)]
    public void ASeedGivesTheSameDrawInEveryLayout(int order)
    {
        // Order 17 has 136 coordinates, which is more than the sampler keeps on the stack.
        var distribution = new LkjCorrelationDistribution(order, 0.7);
        var dense = new double[order * order];
        Array.Fill(dense, double.NaN);
        var rng = new Pcg64Dxsm(5);
        distribution.SampleFactor(rng, new TensorSpan<double>(dense, [order, order]));
        var next = rng.NextUInt64();
        foreach (var (row, column) in Layouts(order))
        {
            var storage = new double[(row * order) + (column * order)];
            Array.Fill(storage, double.NaN);
            rng = new Pcg64Dxsm(5);
            distribution.SampleFactor(rng, new TensorSpan<double>(storage, [order, order], [row, column]));
            Assert.Equal(next, rng.NextUInt64());

            var expected = new double[storage.Length];
            Array.Fill(expected, double.NaN);
            for (var i = 0; i < order; i++)
            {
                for (var j = 0; j < order; j++)
                {
                    expected[(i * row) + (j * column)] = dense[(i * order) + j];
                }
            }

            AssertBits(expected, storage);

            var view = new ReadOnlyTensorSpan<double>(storage, [order, order], [row, column]);
            Assert.Equal(distribution.LogDensityOfFactor(Matrix(dense, order)), distribution.LogDensityOfFactor(view));
        }
    }

    [Fact]
    public void ADrawBelowTheRangeOfADoubleThrowsAndWritesNothing()
    {
        // The chance that a coordinate is within the range is about 1,416 times the shape.
        foreach (var eta in new[] { 1e-10, double.Epsilon })
        {
            double[] factor = [7, 7, 7, 7];
            Assert.Throws<ArithmeticException>(() => new LkjCorrelationDistribution(2, eta)
                .SampleFactor(new Pcg64Dxsm(1), new TensorSpan<double>(factor, [2, 2])));
            Assert.Equal([7.0, 7, 7, 7], factor);
        }
    }

    [Fact]
    public void ArgumentsAreCheckedBeforeARandomValueIsTaken()
    {
        var distribution = new LkjCorrelationDistribution(3, 2);
        Assert.Equal((3, 2.0), (distribution.Order, distribution.Eta));
        var rng = new Pcg64Dxsm(9);
        Assert.Throws<NumericsArgumentException>(
            () => distribution.SampleFactor(rng, new TensorSpan<double>(new double[4], [2, 2])));
        Assert.Throws<NumericsArgumentException>(
            () => distribution.SampleFactor(rng, new TensorSpan<double>(new double[12], [3, 4])));
        Assert.Throws<NumericsArgumentException>(
            () => distribution.SampleFactor(rng, new TensorSpan<double>(new double[9])));
        Assert.Throws<ArgumentNullException>(
            () => distribution.SampleFactor(null!, new TensorSpan<double>(new double[9], [3, 3])));
        Assert.Equal(new Pcg64Dxsm(9).NextUInt64(), rng.NextUInt64());

        Assert.Throws<NumericsArgumentException>(() => distribution.LogDensityOfFactor(Matrix([1, 0, 0, 1], 2)));
        Assert.Throws<NumericsArgumentException>(() => distribution.LogDensityOfFactor(new double[9]));
        Assert.Throws<NumericsArgumentException>(() => distribution.LogDensityOfCoordinates([0, 0]));
        Assert.Throws<NumericsArgumentException>(() => distribution.LogDensityOfCoordinates([0, 0, 0, 0]));
        Assert.Throws<NumericsArgumentException>(() => distribution.LogDensityOfCoordinates([0, double.NaN, 0]));
        Assert.Throws<NumericsArgumentException>(
            () => distribution.LogDensityOfCoordinates([0, 0, double.PositiveInfinity]));

        foreach (var eta in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LkjCorrelationDistribution(3, eta));
        }

        foreach (var order in new[] { -1, 0, 1, 46_341 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LkjCorrelationDistribution(order, 1));
        }
    }

    private static void AssertMoments(int order, double eta)
    {
        const int Count = 10_000;
        var distribution = new LkjCorrelationDistribution(order, eta);
        var rng = new Pcg64Dxsm(12_345);
        var factor = new double[order * order];
        var size = order * (order - 1) / 2;
        var means = new double[size];
        var squares = new double[size];
        for (var n = 0; n < Count; n++)
        {
            distribution.SampleFactor(rng, new TensorSpan<double>(factor, [order, order]));
            for (int i = 1, k = 0; i < order; i++)
            {
                for (var j = 0; j < i; j++, k++)
                {
                    var correlation = Correlation(factor, order, i, j);
                    means[k] += correlation / Count;
                    squares[k] += correlation * correlation / Count;
                }
            }
        }

        var twice = (2 * eta) + order - 2;
        var second = 1 / (twice + 1);
        var fourth = 3 / ((twice + 1) * (twice + 3));
        for (var k = 0; k < size; k++)
        {
            AssertWithin(0, means[k], 4 * Math.Sqrt(second / Count));
            AssertWithin(second, squares[k], 4 * Math.Sqrt((fourth - (second * second)) / Count));
        }
    }

    private static LkjCorrelationDistribution Create(JsonElement reference)
    {
        return new(reference.GetProperty("order").GetInt32(), reference.GetProperty("eta").GetDouble());
    }

    /// <summary>Gets the entries below the diagonal of the factor after one coordinate has moved.</summary>
    private static double[] StrictFactor(double[] t, int coordinate, double change, int order)
    {
        var moved = (double[])t.Clone();
        moved[coordinate] += change;
        var factor = Constrain(moved, order);
        return
        [
            .. from i in Enumerable.Range(0, order)
               from j in Enumerable.Range(0, i)
               select factor[(i * order) + j],
        ];
    }

    private static double Determinant(double[] matrix, int order)
    {
        var a = (double[])matrix.Clone();
        var determinant = 1.0;
        for (var k = 0; k < order; k++)
        {
            var pivot = Enumerable.Range(k, order - k).MaxBy(i => Math.Abs(a[(i * order) + k]));
            for (var j = 0; j < order; j++)
            {
                (a[(k * order) + j], a[(pivot * order) + j]) = (a[(pivot * order) + j], a[(k * order) + j]);
            }

            determinant *= (pivot == k ? 1 : -1) * a[(k * order) + k];
            for (var i = k + 1; i < order; i++)
            {
                var ratio = a[(i * order) + k] / a[(k * order) + k];
                for (var j = k; j < order; j++)
                {
                    a[(i * order) + j] -= ratio * a[(k * order) + j];
                }
            }
        }

        return determinant;
    }
}
