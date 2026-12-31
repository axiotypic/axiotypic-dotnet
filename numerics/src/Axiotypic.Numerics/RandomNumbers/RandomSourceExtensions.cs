// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Uniform and count draws, bulk generation and shuffling from a caller-supplied random source.</summary>
/// <remarks>
/// Each method requires a non-null source. If the source throws during a fill or shuffle, earlier writes remain.
/// </remarks>
public static partial class RandomSourceExtensions
{
    // For fewer 32-bit values than this, a call for each one is as fast as a loop inside the generator.
    private const int ShortestHalfWordFill = 8;

    /// <summary>Returns a uniform value in [0, 1) using 53 random bits.</summary>
    public static double NextDouble(this IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        return ToDouble(rng.NextUInt64());
    }

    internal static double ToDouble(ulong word) => (word >> 11) * (1.0 / (1UL << 53));

    /// <summary>Returns a uniform value in (0, 1) by redrawing zero.</summary>
    internal static double NextOpenDouble(this IRandomSource rng)
    {
        double value;
        do
        {
            value = rng.NextDouble();
        }
        while (value == 0);

        return value;
    }

    /// <summary>Fills the destination with the values that calls to <see cref="NextOpenDouble"/> would return.</summary>
    internal static void FillOpen(this IRandomSource rng, Span<double> destination)
    {
        rng.Fill(destination);
        while (destination.Contains(0.0))
        {
            // Later draws take the places of the zeros, and new ones fill the end.
            var kept = 0;
            foreach (var value in destination)
            {
                if (value != 0.0)
                {
                    destination[kept++] = value;
                }
            }

            destination = destination[kept..];
            rng.Fill(destination);
        }
    }

    /// <summary>Returns a uniform value in [0, 1) using 24 random bits.</summary>
    public static float NextSingle(this IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        return ToSingle(rng.NextUInt32());
    }

    private static float ToSingle(uint word) => (word >> 8) * (1.0f / (1U << 24));

    /// <summary>Returns a uniform integer in [0, <paramref name="maxExclusive"/>).</summary>
    /// <remarks>
    /// See <see href="https://doi.org/10.1145/3230636">Lemire (2019)</see>, Algorithm 5. Every result is equally likely, and
    /// some draws use more than one word.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is zero.</exception>
    public static uint NextUInt32(this IRandomSource rng, uint maxExclusive)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfZero(maxExclusive);
        if (maxExclusive == 1)
        {
            return 0;
        }

        // Lemire's multiply-and-reject method (https://doi.org/10.1145/3230636). Reject the incomplete interval at
        // the bottom of the product, leaving equally many words for each result.
        // proofs/Axiotypic/Numerics/BoundedRandom.lean proves this. Change its model with this code.
        var product = (ulong)rng.NextUInt32() * maxExclusive;
        if (unchecked((uint)product) < maxExclusive)
        {
            var threshold = unchecked(0u - maxExclusive) % maxExclusive;
            while (unchecked((uint)product) < threshold)
            {
                product = (ulong)rng.NextUInt32() * maxExclusive;
            }
        }

        return (uint)(product >> 32);
    }

    /// <summary>Returns a uniform integer in [0, <paramref name="maxExclusive"/>).</summary>
    /// <remarks>
    /// See <see href="https://doi.org/10.1145/3230636">Lemire (2019)</see>, Algorithm 5. Every result is equally likely, and
    /// some draws use more than one word.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is zero.</exception>
    public static ulong NextUInt64(this IRandomSource rng, ulong maxExclusive)
    {
        ArgumentNullException.ThrowIfNull(rng);
        // NumPy draws from the 32-bit stream whenever the range fits.
        if (maxExclusive <= uint.MaxValue)
        {
            return rng.NextUInt32((uint)maxExclusive);
        }

        if (maxExclusive == 1UL << 32)
        {
            return rng.NextUInt32();
        }

        var product = (UInt128)rng.NextUInt64() * maxExclusive;
        if (unchecked((ulong)product) < maxExclusive)
        {
            var threshold = unchecked(0UL - maxExclusive) % maxExclusive;
            while (unchecked((ulong)product) < threshold)
            {
                product = (UInt128)rng.NextUInt64() * maxExclusive;
            }
        }

        return (ulong)(product >> 64);
    }

    /// <summary>Returns a uniform integer in [0, <paramref name="maxExclusive"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is not positive.</exception>
    public static int NextInt32(this IRandomSource rng, int maxExclusive) => rng.NextInt32(0, maxExclusive);

    /// <summary>Returns a uniform integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is not above <paramref name="minInclusive"/>.</exception>
    public static int NextInt32(this IRandomSource rng, int minInclusive, int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxExclusive, minInclusive);
        var width = unchecked((uint)(maxExclusive - minInclusive));
        return unchecked(minInclusive + (int)rng.NextUInt32(width));
    }

    /// <summary>Returns a uniform integer in [0, <paramref name="maxExclusive"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is not positive.</exception>
    public static long NextInt64(this IRandomSource rng, long maxExclusive) => rng.NextInt64(0, maxExclusive);

    /// <summary>Returns a uniform integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxExclusive"/> is not above <paramref name="minInclusive"/>.</exception>
    public static long NextInt64(this IRandomSource rng, long minInclusive, long maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxExclusive, minInclusive);
        var width = unchecked((ulong)(maxExclusive - minInclusive));
        return unchecked(minInclusive + (long)rng.NextUInt64(width));
    }

    /// <summary>Fills the destination in the same order as consecutive 64-bit draws.</summary>
    public static void Fill(this IRandomSource rng, Span<ulong> destination)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (rng is Pcg64Dxsm pcg)
        {
            pcg.FillWords(destination);
            return;
        }

        FillEach(rng, destination);
    }

    /// <summary>Fills the destination in the same order as consecutive 32-bit draws.</summary>
    public static void Fill(this IRandomSource rng, Span<uint> destination)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (rng is Pcg64Dxsm pcg && destination.Length >= ShortestHalfWordFill)
        {
            pcg.FillHalfWords(destination);
            return;
        }

        FillEach(rng, destination);
    }

    /// <summary>Fills the destination with uniform doubles in [0, 1).</summary>
    public static void Fill(this IRandomSource rng, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (rng is Pcg64Dxsm pcg)
        {
            pcg.FillDoubles(destination);
            return;
        }

        FillEach(rng, destination);
    }

    /// <summary>Fills the destination with uniform singles in [0, 1).</summary>
    public static void Fill(this IRandomSource rng, Span<float> destination)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (rng is Pcg64Dxsm pcg && destination.Length >= ShortestHalfWordFill)
        {
            FillFromHalfWords(pcg, destination);
            return;
        }

        FillEach(rng, destination);
    }

    // Not inside Fill, where the memory on the stack would slow every short span down.
    private static void FillFromHalfWords(Pcg64Dxsm rng, Span<float> destination)
    {
        Span<uint> words = stackalloc uint[Math.Min(destination.Length, 128)];
        while (!destination.IsEmpty)
        {
            words = words[..Math.Min(words.Length, destination.Length)];
            rng.FillHalfWords(words);
            for (var i = 0; i < words.Length; i++)
            {
                destination[i] = ToSingle(words[i]);
            }

            destination = destination[words.Length..];
        }
    }

    // These loops are apart from the methods above because the runtime compiles each method for the calls that it has
    // seen. A program that starts with Pcg64Dxsm alone would otherwise be slow with any later source.
    private static void FillEach(IRandomSource rng, Span<ulong> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = rng.NextUInt64();
        }
    }

    private static void FillEach(IRandomSource rng, Span<uint> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = rng.NextUInt32();
        }
    }

    private static void FillEach(IRandomSource rng, Span<double> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = rng.NextDouble();
        }
    }

    private static void FillEach(IRandomSource rng, Span<float> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = rng.NextSingle();
        }
    }

    /// <summary>Fills a tensor in logical row-major order with consecutive <c>NextUInt64</c> draws.</summary>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Fill(this IRandomSource rng, TensorSpan<ulong> destination)
    {
        if (TryGetDenseDestination(rng, destination, out var span))
        {
            rng.Fill(span);
            return;
        }

        foreach (ref var value in destination)
        {
            value = rng.NextUInt64();
        }
    }

    /// <summary>Fills a tensor in logical row-major order with consecutive <c>NextUInt32</c> draws.</summary>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Fill(this IRandomSource rng, TensorSpan<uint> destination)
    {
        if (TryGetDenseDestination(rng, destination, out var span))
        {
            rng.Fill(span);
            return;
        }

        foreach (ref var value in destination)
        {
            value = rng.NextUInt32();
        }
    }

    /// <summary>Fills a tensor in logical row-major order with consecutive <c>NextDouble</c> draws.</summary>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Fill(this IRandomSource rng, TensorSpan<double> destination)
    {
        if (TryGetDenseDestination(rng, destination, out var span))
        {
            rng.Fill(span);
            return;
        }

        foreach (ref var value in destination)
        {
            value = rng.NextDouble();
        }
    }

    /// <summary>Fills a tensor in logical row-major order with consecutive <c>NextSingle</c> draws.</summary>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Fill(this IRandomSource rng, TensorSpan<float> destination)
    {
        if (TryGetDenseDestination(rng, destination, out var span))
        {
            rng.Fill(span);
            return;
        }

        foreach (ref var value in destination)
        {
            value = rng.NextSingle();
        }
    }

    private static bool TryGetDenseDestination<T>(IRandomSource rng, TensorSpan<T> destination, out Span<T> span)
    {
        ArgumentNullException.ThrowIfNull(rng);
        TensorViews.ValidateDestination(destination);

        // Bound the stack space for the origin. Larger ranks and strided views use logical iteration.
        if (!destination.IsEmpty && destination.IsDense && destination.FlattenedLength <= int.MaxValue
            && destination.Rank <= 32)
        {
            Span<nint> origin = stackalloc nint[destination.Rank];
            origin.Clear();
            return destination.TryGetSpan(origin, (int)destination.FlattenedLength, out span);
        }

        span = default;
        return false;
    }

    /// <summary>Uniformly shuffles a span in place using the supplied generator.</summary>
    /// <remarks>
    /// This is the Fisher–Yates shuffle, as in Algorithm 1 of
    /// <see href="https://doi.org/10.1145/3230636">Lemire (2019)</see>. It draws each position as NumPy does.
    /// </remarks>
    public static void Shuffle<T>(this IRandomSource rng, Span<T> values)
    {
        ArgumentNullException.ThrowIfNull(rng);
        for (var i = values.Length - 1; i > 0; --i)
        {
            // NumPy's one-dimensional Fisher-Yates shuffle uses masked rejection.
            var mask = uint.MaxValue >> BitOperations.LeadingZeroCount((uint)i);
            uint index;
            do
            {
                index = rng.NextUInt32() & mask;
            }
            while (index > i);

            (values[i], values[(int)index]) = (values[(int)index], values[i]);
        }
    }
}
