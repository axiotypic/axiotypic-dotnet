// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>
/// The PCG CM DXSM 128/64 generator, with NumPy PCG64DXSM seeding and output order.
/// </summary>
/// <remarks>
/// Use each instance on one thread at a time. This generator is unsuitable for secrets.
/// <para>
/// See <see href="https://www.pcg-random.org/pdf/hmc-cs-2014-0905.pdf">O'Neill (2014)</see>, sections 4 and 5, for this
/// family of generators. The scrambling function DXSM is newer than that report. It comes from
/// <see href="https://github.com/imneme/pcg-cpp">the author's library</see>.
/// </para>
/// </remarks>
public sealed class Pcg64Dxsm : RandomSource
{
    private const ulong Multiplier = 0xda942042e4dd58b5;
    private readonly UInt128 _increment;
    private UInt128 _state;

    /// <summary>Creates a generator with a fresh 128-bit seed. Read <see cref="Seed"/> to replay it.</summary>
    public Pcg64Dxsm() : this(SeedSequence.NewSeed())
    {
    }

    /// <summary>Creates a generator from a non-negative seed and an optional child stream index.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="seed"/> is negative.</exception>
#pragma warning disable RS0026 // The type of the seed tells the two overloads apart.
    public Pcg64Dxsm(int seed, uint? stream = null) : this(SeedSequence.FromInt32(seed), stream)
#pragma warning restore RS0026
    {
    }

    /// <summary>Creates a generator from a seed and an optional NumPy SeedSequence child index.</summary>
#pragma warning disable RS0026 // The type of the seed tells the two overloads apart.
    public Pcg64Dxsm(UInt128 seed, uint? stream = null)
#pragma warning restore RS0026
    {
        Seed = seed;
        Stream = stream;
        Span<ulong> words = stackalloc ulong[4];
        SeedSequence.Expand(seed, stream, words);

        // PCG places the first word of each pair in the high half. NumPy seeds with the
        // original PCG multiplier, then switches to the cheap multiplier for all draws.
        var initial = ((UInt128)words[0] << 64) | words[1];
        var sequence = ((UInt128)words[2] << 64) | words[3];
        _increment = (sequence << 1) | 1;
        var seedMultiplier = ((UInt128)0x2360ed051fc65da4 << 64) | 0x4385df649fccf645;
        _state = unchecked(((initial + _increment) * seedMultiplier) + _increment);
    }

    /// <summary>Gets the original seed, including when it was chosen automatically.</summary>
    public UInt128 Seed { get; }

    /// <summary>Gets the child index, or null for the root stream. Child zero differs from the root.</summary>
    public uint? Stream { get; }

    /// <inheritdoc/>
    public override ulong NextUInt64() => NextWord(ref _state, _increment);

    /// <summary>Fills the destination with the words that calls to <see cref="NextUInt64"/> would return.</summary>
    internal void FillWords(Span<ulong> destination)
    {
        // A local holds the state, because each step would otherwise wait for a store and a load.
        var state = _state;
        var increment = _increment;
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = NextWord(ref state, increment);
        }

        _state = state;
    }

    /// <summary>Fills the destination with the values that calls to <c>NextDouble</c> would return.</summary>
    internal void FillDoubles(Span<double> destination)
    {
        var state = _state;
        var increment = _increment;
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = RandomSourceExtensions.ToDouble(NextWord(ref state, increment));
        }

        _state = state;
    }

    /// <summary>
    /// Fills the destination with the values that calls to <see cref="RandomSource.NextUInt32"/> would return.
    /// </summary>
    internal void FillHalfWords(Span<uint> destination)
    {
        if (HasBufferedBits && !destination.IsEmpty)
        {
            destination[0] = NextUInt32();
            destination = destination[1..];
        }

        var state = _state;
        var increment = _increment;
        while (destination.Length >= 2)
        {
            var word = NextWord(ref state, increment);
            destination[1] = (uint)(word >> 32);
            destination[0] = unchecked((uint)word);
            destination = destination[2..];
        }

        _state = state;
        if (!destination.IsEmpty)
        {
            // This saves the other half of the word for the next draw.
            destination[0] = NextUInt32();
        }
    }

    private static ulong NextWord(ref UInt128 state, UInt128 increment)
    {
        unchecked
        {
            // DXSM uses the state before the linear congruential step.
            var high = (ulong)(state >> 64);
            var low = (ulong)state;
            state = (state * Multiplier) + increment;
            high = (high ^ (high >> 32)) * Multiplier;
            return (high ^ (high >> 48)) * (low | 1);
        }
    }

    /// <summary>
    /// Skips <paramref name="words"/> 64-bit draws in logarithmic time, discarding any saved 32-bit half.
    /// </summary>
    public void Advance(UInt128 words)
    {
        DiscardBufferedBits();

        // Square the affine map x -> ax + b and apply each selected power directly.
        unchecked
        {
            UInt128 a = Multiplier;
            var b = _increment;
            while (words != 0)
            {
                if ((words & 1) != 0)
                {
                    _state = (a * _state) + b;
                }

                b *= a + 1;
                a *= a;
                words >>= 1;
            }
        }
    }
}
