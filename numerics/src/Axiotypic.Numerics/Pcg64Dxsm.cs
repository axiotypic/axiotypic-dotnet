// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The PCG CM DXSM 128/64 generator, with NumPy PCG64DXSM seeding and output order.
/// </summary>
/// <remarks>
/// Use each instance on one thread at a time. This generator is unsuitable for secrets.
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
    public Pcg64Dxsm(int seed, uint? stream = null) : this(SeedSequence.FromInt32(seed), stream)
    {
    }

    /// <summary>Creates a generator from a seed and an optional NumPy SeedSequence child index.</summary>
    public Pcg64Dxsm(UInt128 seed, uint? stream = null)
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
    public override ulong NextUInt64()
    {
        // DXSM permutes the state before the linear congruential step.
        unchecked
        {
            var high = (ulong)(_state >> 64);
            var low = (ulong)_state;
            _state = (_state * Multiplier) + _increment;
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
