// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Intrinsics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// The lane kernels must give the bits of the scalar code they replace for every element they keep, on every
/// vector width, and leave the elements they cannot reproduce to that code.
/// </summary>
public sealed class CompensatedLanesTests
{
    private static readonly int[] Widths = [1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 33];

    [Theory]
    [InlineData(0)] // Ordinary values
    [InlineData(1)] // Zeros of both signs and subnormal entries
    [InlineData(2)] // Products that underflow
    [InlineData(3)] // Products and sums that overflow
    [InlineData(4)] // Sums that cancel
    public void CombineKeepsOnlyTheBitsOfSpectralProductCombine(int style)
    {
        var rng = new Pcg64Dxsm((ulong)style);
        var kept = 0;
        foreach (var width in Widths)
        {
            foreach (var rank in new[] { 0, 1, 2, 3, 6 })
            {
                var stride = width + 1;
                var rows = new double[rank * stride];
                var scalars = new double[rank];
                for (var k = 0; k < rank; k++)
                {
                    scalars[k] = Value(rng, style, scale: style == 2 ? -540 : style == 3 ? 530 : 0);
                    for (var j = 0; j < stride; j++)
                    {
                        rows[k * stride + j] = Value(rng, style, scale: style == 2 ? -540 : style == 3 ? 530 : 0);
                    }

                    if (style == 4 && k % 2 == 1)
                    {
                        // Undo most of the previous term.
                        scalars[k] = -scalars[k - 1];
                        for (var j = 0; j < width; j++)
                        {
                            rows[k * stride + j] = rows[(k - 1) * stride + j] * (1 + (j % 3) * Math.ScaleB(1, -52));
                        }
                    }
                }

                kept += CheckCombine(rows, stride, scalars, width);
            }
        }

        // Ordinary values must use the vector path wherever a full vector fits.
        if (style == 0 && CompensatedLanes.IsHardwareAccelerated)
        {
            Assert.True(kept > 0);
        }
    }

    [Fact]
    public void CombineLeavesAResultThatCancelsToASubnormalValue()
    {
        // From NormalProductsCanCancelToASubnormalCoefficient: normal products, a subnormal sum.
        const int Width = 9;
        var rows = new double[2 * Width];
        rows.AsSpan(0, Width).Fill(0.7071067811865475);
        rows.AsSpan(Width).Fill(-0.7071067811865475);
        double[] scalars = [1e-307, 1.0000000000000027e-307];
        var destination = new double[Width];
        var recompute = new bool[Width];
        CompensatedLanes.Combine(rows, Width, scalars, [0.7071067811865475, 0.7071067811865475], destination,
            recompute);
        Assert.All(recompute, Assert.True);
        CheckCombine(rows, Width, scalars, Width);
    }

    [Fact]
    public void DivideAgreesWithTheScaledQuotientEverywhere()
    {
        var rng = new Pcg64Dxsm(7);
        double[] significands = [1, 1.5, 0.75, 1.9999999999999998, 3];
        int[] exponents = [-1100, -1074, -1030, -1022, -1021, -600, -1, 0, 1, 600, 1022, 1023, 1030, 1100];
        foreach (var significand in significands)
        {
            foreach (var exponent in exponents)
            {
                var norm = new Scaled(significand, exponent);
                var divisor = Math.ScaleB(significand, exponent);
                foreach (var length in new[] { 1, 3, 4, 8, 17, 40 })
                {
                    var projections = new double[length];
                    for (var j = 0; j < length; j++)
                    {
                        projections[j] = (j % 6) switch
                        {
                            0 => Math.CopySign(Math.ScaleB(1 + rng.NextDouble(), rng.NextInt32(-1074, 1024)), rng.NextInt32(2) - 0.5),
                            1 => (rng.NextInt32(3) - 1) * 0.0 * (rng.NextInt32(2) == 0 ? -1 : 1),
                            2 => rng.NextInt32(1, 5) * double.Epsilon,
                            // Quotients at the edges of the normal range.
                            3 => double.BitIncrement(Math.ScaleB(1, -1021)) * divisor * (1 + rng.NextInt32(-2, 3) * Math.ScaleB(1, -52)),
                            4 => Math.ScaleB(1, -1022) * divisor * (1 + rng.NextInt32(-2, 3) * Math.ScaleB(1, -52)),
                            _ => double.MaxValue * Math.Min(divisor, 1) * (1 - rng.NextInt32(0, 3) * Math.ScaleB(1, -53)),
                        };
                        if (!double.IsFinite(projections[j]))
                        {
                            projections[j] = double.MaxValue;
                        }
                    }

                    var quotients = new double[length];
                    var scaled = new bool[length];
                    SvdFactorization.Divide(projections, norm, quotients, scaled);
                    for (var j = 0; j < length; j++)
                    {
                        var expected = SvdFactorization.Divide(new Scaled(projections[j], 0), norm);
                        AssertBits(expected.Value, quotients[j], $"{projections[j]:R} / ({significand}, {exponent})");
                        Assert.Equal(expected.Exponent != 0, scaled[j]);
                    }
                }
            }
        }
    }

    // Returns the number of elements whose vector result was kept.
    private static int CheckCombine(double[] rows, int stride, double[] scalars, int width)
    {
        var smallest = new double[scalars.Length];
        for (var k = 0; k < scalars.Length; k++)
        {
            var least = double.PositiveInfinity;
            foreach (var value in rows.AsSpan(k * stride, stride))
            {
                least = value == 0 ? least : Math.Min(least, Math.Abs(value));
            }

            smallest[k] = double.IsPositiveInfinity(least) ? 0 : least;
        }

        var destination = new double[width];
        var recompute = new bool[width];
        CompensatedLanes.Combine(rows, stride, scalars, smallest, destination, recompute);
        var weights = Array.ConvertAll(scalars, static s => new Scaled(s, 0));
        var kept = 0;
        for (var j = 0; j < width; j++)
        {
            if (!recompute[j])
            {
                AssertBits(SpectralProduct.Combine(rows, j, stride, weights), destination[j], $"element {j} of {width}");
                kept++;
            }
        }

        // Elements after the last full vector are always left to the scalar code, and so is every
        // element without the vector operations that the kernel needs.
        var count = !CompensatedLanes.IsHardwareAccelerated ? int.MaxValue
            : Vector256.IsHardwareAccelerated ? Vector256<double>.Count : Vector128<double>.Count;
        for (var j = width / count * count; j < width; j++)
        {
            Assert.True(recompute[j]);
        }

        return kept;
    }

    [Theory]
    [InlineData(0)] // The same value in each row
    [InlineData(1)] // Values of both signs
    [InlineData(2)] // Large terms that cancel
    public void TheErrorOfADotProductDoesNotGrowWithItsLength(int style)
    {
        var rng = new Pcg64Dxsm((ulong)style);
        foreach (var length in new[] { 0, 1, 2, 3, 4, 7, 8, 9, 15, 16, 31, 33, 63, 64, 65, 127, 129, 1000, 100_003 })
        {
            var x = new double[length];
            var y = new double[length];
            for (var i = 0; i < length; i++)
            {
                x[i] = style == 0 ? 1.0 / 3 : 2 * rng.NextDouble() - 1;
                y[i] = style == 0 ? 0.7 : 2 * rng.NextDouble() - 1;
                if (style == 2 && i % 2 == 1)
                {
                    (x[i], y[i]) = (1e8 * x[i - 1], -1e-8 * y[i - 1] * (1 + 1e-9 * y[i]));
                }
            }

            // The most roundings are for a product in the last vectors: one for the product, five until it reaches the total,
            // three for the lanes, and one for the correction.
            var expected = SpectralProduct.ExactDot(x, y).Restore();
            var size = x.Zip(y, (left, right) => Math.Abs(left * right)).Sum();
            Assert.Equal(expected, CompensatedLanes.Dot(x, y), 10 * Math.ScaleB(size, -53));
        }
    }

    private static double Value(Pcg64Dxsm rng, int style, int scale)
    {
        var value = Math.ScaleB(2 * rng.NextDouble() - 1, scale + rng.NextInt32(-3, 4));
        return style == 1 && rng.NextInt32(4) == 0 ? (rng.NextInt32(3) - 1) * (rng.NextInt32(2) == 0 ? 0.0 : double.Epsilon)
            : value;
    }

    private static void AssertBits(double expected, double actual, string context)
        => Assert.True(BitConverter.DoubleToInt64Bits(expected) == BitConverter.DoubleToInt64Bits(actual),
            $"{context}: expected {expected:R}, actual {actual:R}.");
}
