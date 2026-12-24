// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// TensorPrimitives calculates a whole hardware vector with <see cref="Math.Exp"/> if one element is extreme, and the
/// address of the data decides which elements share a vector.
/// </summary>
public sealed class ExponentialKernelsTests
{
    private const double Infinity = double.PositiveInfinity;

    // 700 and 708 are the limits of the kernels and of TensorPrimitives.
    private static readonly double[] s_extremes =
        [-1000, 1000, -700.5, 700.5, -709, 709, -740, -Infinity, Infinity, double.NaN];

    // Vectors hold up to 8 values, TensorPrimitives aligns the data beyond 8 vectors, and the kernels take 256 values
    // at a time.
    private static readonly int[] s_lengths = [2, 5, 65, 256, 257, 600];

    [Theory]
    [InlineData("Exp")]
    [InlineData("Exp in place")]
    [InlineData("Sigmoid")]
    public void AnExtremeValueDoesNotMakeTheResultDependOnTheAddress(string kernel)
    {
        AssertSameAtEveryOffset<double>(kernel);
        AssertSameAtEveryOffset<float>(kernel);
    }

    [Fact]
    public void Sigmoid_GivesAnOrdinaryValueTheSameBitsBesideAnExtremeOne()
    {
        AssertOthersKeepTheirBits<double>(x => x.Sigmoid(), 0, s_extremes);
        AssertOthersKeepTheirBits<float>(x => x.Sigmoid(), 0, s_extremes);
    }

    [Fact]
    public void SoftMax_GivesAnOrdinaryValueTheSameBitsBesideAnExtremeOne()
    {
        // The share of each of these values is too small to change the total.
        double[] extremes = [-1000, -720, -740, -Infinity];
        AssertOthersKeepTheirBits<double>(x => x.SoftMax(), -600, extremes);
        AssertOthersKeepTheirBits<float>(x => x.SoftMax(), -600, extremes);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(300)]
    public void AnExtremeValueHasTheResultOfMathExp(int length)
    {
        foreach (var extreme in s_extremes)
        {
            var x = new double[length];
            x[^1] = extreme;
            Assert.Equal(1 / (1 + Math.Exp(-extreme)), Series.Create(x).Sigmoid()[^1]);

            if (extreme < 0 && length > 1)
            {
                // The others are zeros, so each has an exponential of one.
                Assert.Equal(Math.Exp(extreme) / (length - 1), Series.Create(x).SoftMax()[^1]);
            }
        }
    }

    [Fact]
    public void EachOfSeveralExtremeValuesIsCorrected()
    {
        Assert.Equal([0, 0, 0.5], Series.Create([-1000.0, -1000, 0]).Sigmoid());
        Assert.Equal([0, 0, 1], Series.Create([-1000.0, -1000, 0]).SoftMax());

        // Extreme values that share a vector, that do not, and that are in different blocks of 256 values.
        int[] extremes = [0, 1, 7, 40, 41, 255, 256, 299];
        var x = new double[300];
        foreach (var i in extremes)
        {
            x[i] = -1000;
        }

        Assert.Equal(x.Select(value => value == 0 ? 0.5 : 0), Series.Create(x).Sigmoid());
        Assert.Equal(x.Select(value => value == 0 ? 1.0 / (300 - extremes.Length) : 0), Series.Create(x).SoftMax());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1000)]
    public void OnlyTheResultsAreWritten(double first)
    {
        // More than one block of 256 values.
        var x = new double[300];
        x[0] = first;
        AssertWrites(ExponentialKernels.Exp);
        AssertWrites(ExponentialKernels.Sigmoid);

        void AssertWrites(Action<ReadOnlySpan<double>, Span<double>> kernel)
        {
            var longer = new double[310];
            Array.Fill(longer, 7);
            kernel(x, longer);
            Assert.DoesNotContain(7, longer[..300]);
            Assert.All(longer[300..], value => Assert.Equal(7, value));

            var shorter = new double[299];
            Array.Fill(shorter, 7);
            Assert.ThrowsAny<ArgumentException>(() => kernel(x, shorter));
            Assert.All(shorter, value => Assert.Equal(7, value));
        }
    }

    private static void AssertSameAtEveryOffset<T>(string kernel)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new Philox(8);
        foreach (var length in s_lengths)
        {
            foreach (var extreme in s_extremes)
            {
                var x = OrdinaryValues<T>(random, length);
                x[random.NextInt32(0, length)] = T.CreateSaturating(extreme);
                var expected = Evaluate(kernel, x, 0);
                for (var offset = 1; offset < 64 / Marshal.SizeOf<T>(); offset++)
                {
                    Assert.True(
                        expected.AsSpan().SequenceEqual(Evaluate(kernel, x, offset)),
                        $"{typeof(T).Name}, length {length}, extreme value {extreme}, offset {offset}.");
                }
            }
        }
    }

    // Compares series that differ only in the first value, which is replaceable in one and extreme in the other.
    private static void AssertOthersKeepTheirBits<T>(
        Func<Series<T>, Series<T>> function, double replaceable, double[] extremes)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new Philox(9);
        foreach (var length in s_lengths)
        {
            // One short series may have the same bits by chance.
            for (var repeat = 0; repeat < 20; repeat++)
            {
                var x = OrdinaryValues<T>(random, length);
                x[0] = T.CreateChecked(replaceable);
                var expected = function(Series.Create(x)).ToArray();
                foreach (var extreme in extremes)
                {
                    var mixed = (T[])x.Clone();
                    mixed[0] = T.CreateSaturating(extreme);
                    Assert.Equal(expected[1..], function(Series.Create(mixed)).ToArray()[1..]);
                }
            }
        }
    }

    private static T[] OrdinaryValues<T>(Philox random, int length)
        where T : struct, IFloatingPointIeee754<T>
    {
        var x = new T[length];
        for (var i = 0; i < length; i++)
        {
            x[i] = T.CreateChecked(5 * ((2 * random.NextDouble()) - 1));
        }

        return x;
    }

    // Returns the bits of the results, because NaN and the sign of zero count too. The offset of the arguments and
    // results from a 64-byte boundary is in values.
    private static long[] Evaluate<T>(string kernel, T[] x, int offset)
        where T : struct, IFloatingPointIeee754<T>
    {
        // A pinned array keeps its address.
        var perVector = 64 / Marshal.SizeOf<T>();
        var stride = (x.Length + perVector) / perVector * perVector;
        var memory = GC.AllocateArray<T>(2 * (stride + perVector), pinned: true);
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(memory, 0);
        var first = (int)((64 - (address % 64)) % 64 / Marshal.SizeOf<T>()) + offset;
        var input = memory.AsSpan(first, x.Length);
        var output = memory.AsSpan(first + stride, x.Length);
        x.CopyTo(input);
        switch (kernel)
        {
            case "Exp":
                ExponentialKernels.Exp<T>(input, output);
                break;
            case "Exp in place":
                input.CopyTo(output);
                ExponentialKernels.Exp<T>(output, output);
                break;
            case "Sigmoid":
                ExponentialKernels.Sigmoid<T>(input, output);
                break;
            default:
                throw new ArgumentException("Unknown kernel.", nameof(kernel));
        }

        return Array.ConvertAll(output.ToArray(), v => BitConverter.DoubleToInt64Bits(double.CreateTruncating(v)));
    }
}
