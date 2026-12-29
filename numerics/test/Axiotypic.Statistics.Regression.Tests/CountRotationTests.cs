// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Regression;

/// <summary>
/// The compensated product that gives a count model its orthonormal basis. Vectors of eight, four or two columns must
/// give the bits of the scalar loop, which also takes the columns that do not fill a vector.
/// </summary>
public sealed class CountRotationTests
{
    // Counts too small for vectors, then every remainder after a vector of eight.
    public static TheoryData<int> Counts => new([.. Enumerable.Range(1, 17), 51]);

    [Theory]
    [MemberData(nameof(Counts))]
    public void TheProductHasTheBitsOfTheScalarLoop(int count)
    {
        const int Rows = 60;
        var random = new Pcg64Dxsm((ulong)count);
        var rotation = new double[count * count];
        var design = new double[Rows * count];
        for (var j = 0; j < count; j++)
        {
            for (var m = 0; m < count; m++)
            {
                // Each odd row of the rotation nearly repeats the one before it.
                rotation[j * count + m] = j % 2 == 0 ? Value(random, 20)
                    : rotation[(j - 1) * count + m] * (1 + random.NextInt32(-2, 3) * DoubleConstants.MachineEpsilon);
            }
        }

        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < count; j++)
            {
                design[i * count + j] = (i % 4) switch
                {
                    0 => Value(random, 3),
                    // Pairs of terms that nearly cancel.
                    1 => j % 2 == 0 ? Value(random, 3) : -design[i * count + j - 1],
                    // Mostly zeros of both signs, as for a category.
                    2 => random.NextInt32(5) == 0 ? Value(random, 3) : random.NextInt32(2) == 0 ? 0.0 : -0.0,
                    // Products that round to zero or to a subnormal number.
                    _ => Value(random, 3) * Math.ScaleB(1, -1055),
                };
            }
        }

        // A row of zeros alone.
        design.AsSpan(0, count).Clear();
        var expected = (double[])design.Clone();
        MultiplyRowsOneByOne(expected, rotation, count);
        CountSolver.MultiplyRows(design, rotation, count);
        for (var i = 0; i < design.Length; i++)
        {
            Assert.True(BitConverter.DoubleToInt64Bits(expected[i]) == BitConverter.DoubleToInt64Bits(design[i]),
                $"Row {i / count}, column {i % count} of {count}: expected {expected[i]:R}, found {design[i]:R}");
        }
    }

    [Fact]
    public void LargeTermsCancelWithoutLosingDigits()
    {
        var near = 1 + Math.ScaleB(1, -30);
        for (var count = 3; count <= 19; count++)
        {
            // 2⁶⁰ + (m + 1) − 2⁶⁰ = m + 1, but 2⁶⁰ + (m + 1) rounds to 2⁶⁰.
            var row = new double[count];
            var rotation = new double[count * count];
            (row[0], row[1], row[2]) = (1, 1, -1);
            for (var m = 0; m < count; m++)
            {
                rotation[m] = rotation[2 * count + m] = Math.ScaleB(1, 60);
                rotation[count + m] = m + 1;
            }

            CountSolver.MultiplyRows(row, rotation, count);
            Assert.Equal(Enumerable.Range(1, count).Select(value => (double)value), row);

            // (1 + 2⁻³⁰)² − (1 + 2⁻²⁹) = 2⁻⁶⁰, but the square rounds to 1 + 2⁻²⁹.
            Array.Clear(row);
            Array.Clear(rotation);
            (row[0], row[1]) = (near, -1);
            rotation.AsSpan(0, count).Fill(near);
            rotation.AsSpan(count, count).Fill(1 + Math.ScaleB(1, -29));
            CountSolver.MultiplyRows(row, rotation, count);
            Assert.All(row, value => Assert.Equal(Math.ScaleB(1, -60), value));
        }
    }

    [Fact]
    public void ProductsAtTheSmallestNumberRoundToEven()
    {
        // Multiplying double.Epsilon by 0.5 gives a tie that rounds to zero. The next double above 0.5
        // puts the product just above the tie, so it rounds to double.Epsilon.
        for (var count = 1; count <= 19; count++)
        {
            var row = new double[count];
            var rotation = new double[count * count];
            row[0] = double.Epsilon;
            for (var m = 0; m < count; m++)
            {
                rotation[m] = m % 2 == 0 ? 0.5 : Math.BitIncrement(0.5);
            }

            CountSolver.MultiplyRows(row, rotation, count);
            Assert.Equal(Enumerable.Range(0, count).Select(m => (long)(m % 2)), row.Select(BitConverter.DoubleToInt64Bits));
        }
    }

    private static double Value(Pcg64Dxsm random, int spread) =>
        Math.ScaleB(2 * random.NextDouble() - 1, random.NextInt32(-spread, spread + 1));

    // The loop without vectors and without a special case for zeros.
    private static void MultiplyRowsOneByOne(double[] rows, double[] rotation, int count)
    {
        for (var start = 0; start < rows.Length; start += count)
        {
            var sums = new double[count];
            var errors = new double[count];
            for (var j = 0; j < count; j++)
            {
                var x = rows[start + j];
                for (var m = 0; m < count; m++)
                {
                    var weight = rotation[j * count + m];
                    var product = x * weight;
                    var sum = sums[m];
                    var next = sum + product;
                    var added = next - sum;
                    errors[m] += Math.FusedMultiplyAdd(x, weight, -product) + (sum - (next - added)) + (product - added);
                    sums[m] = next;
                }
            }

            for (var m = 0; m < count; m++)
            {
                rows[start + m] = sums[m] + errors[m];
            }
        }
    }
}
