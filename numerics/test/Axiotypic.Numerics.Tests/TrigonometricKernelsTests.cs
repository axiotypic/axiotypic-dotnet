// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// TensorPrimitives chooses a method for a whole hardware vector from its largest element, and the address of the data
/// decides which elements share a vector.
/// </summary>
public sealed class TrigonometricKernelsTests
{
    // Zero stands for no planted value. The others are on each side of the limits of TensorPrimitives, which the remarks
    // of the kernels list.
    private static readonly double[] s_planted =
        [0, 1e-9, 1e-5, 1e6, 2e6, -6e6, 9e6, 1e20, double.NaN, double.NegativeInfinity];

    // Vectors hold up to 8 values of double, and the kernels take 512 of them at a time.
    private static readonly int[] s_lengths = [1, 2, 5, 65, 256, 513, 1100];

    [Theory]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    public void AResultInDoubleDoesNotDependOnTheAddress(string function)
    {
        AssertSameAtEveryOffset<double>(function);
    }

    [Theory]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    public void AResultInSingleDoesNotDependOnTheAddress(string function)
    {
        AssertSameAtEveryOffset<float>(function);
    }

    // Rounding to Half hides the difference between the methods for every sine and cosine.
    [Fact]
    public void ATangentInHalfDoesNotDependOnTheAddress()
    {
        AssertSameAtEveryOffset<Half>("Tan");
    }

    [Theory]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    public void ASeriesHasTheBitsOfTheKernel(string function)
    {
        AssertSeriesMatchesKernel<double>(function);
        AssertSeriesMatchesKernel<float>(function);
    }

    [Theory]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    public void EachValueIsCloseToTheScalarFunction(string function)
    {
        // Without fused multiply-add, TensorPrimitives loses several digits of a tangent near a multiple of π/2.
        AssertCloseToScalar<double>(function, 1e-12);
        AssertCloseToScalar<float>(function, 1e-4);
    }

    [Theory]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    public void TheDestinationMayBeTheInput(string function)
    {
        // More than one buffer of 512 values.
        var x = Values<double>(new Philox(13), 1100, double.NaN);
        AssertSame(() =>
        {
            var expected = new double[x.Length];
            Kernel<double>(function)(x, expected);
            double[] inPlace = [.. x];
            Kernel<double>(function)(inPlace, inPlace);
            return (expected, inPlace);
        });
    }

    [Theory]
    [InlineData("Sin")]
    [InlineData("Cos")]
    [InlineData("Tan")]
    public void OnlyTheResultsAreWritten(string function)
    {
        // More than one buffer of 512 values.
        var x = new double[600];
        var longer = new double[610];
        Array.Fill(longer, 7);
        Kernel<double>(function)(x, longer);
        Assert.DoesNotContain(7, longer[..600]);
        Assert.All(longer[600..], value => Assert.Equal(7, value));

        var shorter = new double[599];
        Array.Fill(shorter, 7);
        Assert.ThrowsAny<ArgumentException>(() => Kernel<double>(function)(x, shorter));
        Assert.All(shorter, value => Assert.Equal(7, value));
    }

    private static void AssertSameAtEveryOffset<T>(string function)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new Philox(10);
        foreach (var length in s_lengths)
        {
            foreach (var planted in s_planted)
            {
                MemoryOffsets.AssertSameBits(Kernel<T>(function), Values<T>(random, length, planted), $"with {planted}");
            }
        }
    }

    // The address of a series is not under the test's control, so one array may have the same bits by chance.
    private static void AssertSeriesMatchesKernel<T>(string function)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new Philox(11);
        for (var length = 200; length < 260; length++)
        {
            var x = Values<T>(random, length, double.NaN);
            var series = Series.Create(x);
            AssertSame(() =>
            {
                var expected = new T[x.Length];
                Kernel<T>(function)(x, expected);
                var actual = function switch
                {
                    "Sin" => series.Sin(),
                    "Cos" => series.Cos(),
                    _ => series.Tan(),
                };
                return (expected, actual.ToArray());
            });
        }
    }

    // .NET can recompile the kernel between the two results, so only a second difference counts.
    private static void AssertSame<T>(Func<(T[] Expected, T[] Actual)> evaluate)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (expected, actual) = evaluate();
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            (expected, actual) = evaluate();
            Assert.Equal(expected, actual);
        }
    }

    private static void AssertCloseToScalar<T>(string function, double tolerance)
        where T : struct, IFloatingPointIeee754<T>
    {
        Func<T, T> scalar = function switch
        {
            "Sin" => T.Sin,
            "Cos" => T.Cos,
            _ => T.Tan,
        };
        var random = new Philox(12);
        foreach (var length in s_lengths)
        {
            foreach (var planted in s_planted)
            {
                var x = Values<T>(random, length, planted);
                var actual = new T[length];
                Kernel<T>(function)(x, actual);
                for (var i = 0; i < length; i++)
                {
                    var expected = double.CreateChecked(scalar(x[i]));
                    if (double.IsNaN(expected))
                    {
                        Assert.True(T.IsNaN(actual[i]));
                        continue;
                    }

                    var error = Math.Abs(double.CreateChecked(actual[i]) - expected);
                    Assert.True(
                        error <= tolerance * Math.Abs(expected),
                        $"{typeof(T).Name} {function}({x[i]}) is {actual[i]} and not {expected}.");
                }
            }
        }
    }

    // Values within 5 of zero, in runs that are sometimes all below π/4. One value for Half has a tangent that differs
    // between the methods.
    private static T[] Values<T>(Philox random, int length, double planted)
        where T : struct, IFloatingPointIeee754<T>
    {
        var x = new T[length];
        for (var i = 0; i < length; i++)
        {
            var scale = i / 9 % 2 == 0 ? 5 : 0.75;
            x[i] = typeof(T) == typeof(Half)
                ? T.CreateChecked(29860)
                : T.CreateChecked(scale * ((2 * random.NextDouble()) - 1));
        }

        if (planted != 0)
        {
            x[random.NextInt32(0, length)] = T.CreateSaturating(planted);
        }

        return x;
    }

    private static Action<ReadOnlySpan<T>, Span<T>> Kernel<T>(string function)
        where T : struct, IFloatingPointIeee754<T> =>
        function switch
        {
            "Sin" => TrigonometricKernels.Sin,
            "Cos" => TrigonometricKernels.Cos,
            "Tan" => TrigonometricKernels.Tan,
            _ => throw new ArgumentException("Unknown function.", nameof(function)),
        };
}
