// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The kinds of sample that <see cref="GeneratedSamples"/> makes.</summary>
#pragma warning disable CA1515 // Theories take it as a parameter, and xUnit needs them to be public.
public enum SampleKind
#pragma warning restore CA1515
{
    /// <summary>Values of ordinary size, of both signs.</summary>
    Ordinary,

    /// <summary>A few small whole numbers, so that many are equal.</summary>
    Tied,

    /// <summary>Values scaled by powers of two from 2⁻⁴⁰ to 2⁴⁰.</summary>
    Wide,

    /// <summary>Magnitudes from anywhere in the range of a <see cref="double"/>.</summary>
    FullRange,

    /// <summary>Values near the largest <see cref="double"/>, of both signs, whose sum can overflow.</summary>
    Huge,

    /// <summary>Subnormal values and zero.</summary>
    Tiny,

    /// <summary>Ordinary values a long way from zero, by a different power of two each time.</summary>
    Offset,

    /// <summary>Values a few representable steps apart at a common scale.</summary>
    Neighbors,

    /// <summary>Pairs that nearly cancel.</summary>
    Canceling,

    /// <summary>Values close together, and one far away.</summary>
    Outlier,
}

/// <summary>
/// Makes samples that look random and are the same in every run. A seed and a kind identify a sample, so a failure
/// can be repeated.
/// </summary>
internal sealed class GeneratedSamples
{
    private ulong _state;

    private GeneratedSamples(int seed)
    {
        _state = (ulong)seed;
    }

    /// <summary>Makes a sample of 4 to 40 values.</summary>
    public static double[] Create(SampleKind kind, int seed)
    {
        // Kinds must not share a sequence, or their samples would be related.
        var source = new GeneratedSamples((seed * 100) + (int)kind);
        var values = new double[source.Next(4, 41)];
        var power = source.Next(1, 52);
        var center = double.ScaleB(source.NextFraction() + 1.0, source.Next(-900, 900));

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = kind switch
            {
                SampleKind.Ordinary => source.NextSigned() * 100.0,
                SampleKind.Tied => source.Next(-3, 4),
                SampleKind.Wide => double.ScaleB(source.NextSigned(), source.Next(-40, 41)),
                SampleKind.FullRange => double.ScaleB(source.NextSigned(), source.Next(-1074, 1025)),
                SampleKind.Huge => source.NextSigned() * double.MaxValue,
                SampleKind.Tiny => source.Next(-1_000, 1_001) * double.Epsilon,
                SampleKind.Offset => double.ScaleB(1.0, power) + source.NextSigned(),
                SampleKind.Neighbors => BitConverter.Int64BitsToDouble(
                    BitConverter.DoubleToInt64Bits(center) + source.Next(0, 20)),
                SampleKind.Canceling => i % 2 == 0
                    ? source.NextSigned() * 1e6
                    : -values[i - 1] * (1.0 + (source.NextSigned() * 1e-12)),
                SampleKind.Outlier => i == 0 ? 1e9 : source.NextSigned(),
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
        }

        return values;
    }

    /// <summary>
    /// Makes whole numbers that are ordinary, spread over the whole range, large and close, or large with a spread
    /// somewhere in between.
    /// </summary>
    public static long[] CreateIntegers(int seed)
    {
        var source = new GeneratedSamples(~seed);
        var values = new long[source.Next(4, 41)];
        var origin = (long)source.Next();
        var spread = source.Next(16, 55);

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (seed % 4) switch
            {
                0 => source.Next(-1_000, 1_001),
                1 => (long)source.Next(),
                2 => origin - (origin % 100) + (source.Next(0, 100) * Math.Sign(origin)),
                _ => (1L << 62) + (long)(source.Next() >> (64 - spread)),
            };
        }

        return values;
    }

    /// <summary>Makes <paramref name="count"/> whole numbers from zero up to <paramref name="limit"/>.</summary>
    public static int[] CreateChoices(int seed, int count, int limit)
    {
        // Not a seed that the other samples use.
        var source = new GeneratedSamples(int.MinValue + seed);
        var values = new int[count];

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = source.Next(0, limit);
        }

        return values;
    }

    // SplitMix64, by Sebastiano Vigna, which he placed in the public domain.
    private ulong Next()
    {
        _state += 0x9E3779B97F4A7C15;
        var mixed = _state;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
        return mixed ^ (mixed >> 31);
    }

    private int Next(int minimum, int limit)
    {
        return minimum + (int)(Next() % (ulong)(limit - minimum));
    }

    /// <summary>Gets a value from 0 up to 1.</summary>
    private double NextFraction()
    {
        return (Next() >> 11) * double.ScaleB(1.0, -53);
    }

    private double NextSigned()
    {
        return (2.0 * NextFraction()) - 1.0;
    }
}
