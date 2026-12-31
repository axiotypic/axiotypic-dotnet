// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>
/// The Philox4x64-10 counter-based generator, with NumPy Philox seeding and output order.
/// </summary>
/// <remarks>
/// Assign each replicate its own child stream to make parallel runs independent of scheduling.
/// Use each instance on one thread at a time. This generator is unsuitable for secrets.
/// <para>
/// The generator is Philox-4×64-10 in section 4.3 of
/// <see href="https://doi.org/10.1145/2063384.2063405">Salmon, Moraes, Dror and Shaw (2011)</see>. The key comes from the
/// seed and the child index by the method of
/// <see href="https://www.pcg-random.org/posts/developing-a-seed_seq-alternative.html">O'Neill (2015)</see>.
/// </para>
/// </remarks>
public sealed class Philox : RandomSource
{
    private readonly ulong _key0;
    private readonly ulong _key1;
    private UInt128 _counterLow;
    private UInt128 _counterHigh;
    private ulong _second;
    private ulong _third;
    private ulong _fourth;
    private int _remaining;

    /// <summary>Creates a generator with a fresh 128-bit seed. Read <see cref="Seed"/> to replay it.</summary>
    public Philox() : this(SeedSequence.NewSeed())
    {
    }

    /// <summary>Creates a generator from a non-negative seed and an optional child stream index.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="seed"/> is negative.</exception>
#pragma warning disable RS0026 // The type of the seed tells the two overloads apart.
    public Philox(int seed, uint? stream = null) : this(SeedSequence.FromInt32(seed), stream)
#pragma warning restore RS0026
    {
    }

    /// <summary>Creates a generator from a seed and an optional NumPy SeedSequence child index.</summary>
#pragma warning disable RS0026 // The type of the seed tells the two overloads apart.
    public Philox(UInt128 seed, uint? stream = null)
#pragma warning restore RS0026
    {
        Seed = seed;
        Stream = stream;
        Span<ulong> key = stackalloc ulong[2];
        SeedSequence.Expand(seed, stream, key);
        _key0 = key[0];
        _key1 = key[1];
    }

    /// <summary>Gets the original seed, including when it was chosen automatically.</summary>
    public UInt128 Seed { get; }

    /// <summary>Gets the child index, or null for the root stream. Child zero differs from the root.</summary>
    public uint? Stream { get; }

    /// <inheritdoc/>
    public override ulong NextUInt64()
    {
        if (_remaining != 0)
        {
            return --_remaining switch
            {
                2 => _second,
                1 => _third,
                _ => _fourth,
            };
        }

        return GenerateBlock();
    }

    /// <summary>
    /// Discards any remaining words and saved 32-bit half, then skips whole four-word blocks.
    /// The 256-bit block count is <paramref name="blocks"/> plus <paramref name="high"/> times 2¹²⁸.
    /// </summary>
    public void AdvanceBlocks(UInt128 blocks, UInt128 high = default)
    {
        DiscardBufferedBits();
        _remaining = 0;
        unchecked
        {
            _counterLow += blocks;
            _counterHigh += high;
            if (_counterLow < blocks)
            {
                _counterHigh++;
            }
        }
    }

    // Philox4x64-10 (Salmon et al., https://doi.org/10.1145/2063384.2063405). NumPy increments the counter
    // before each block and emits its four words from least to most significant.
    private ulong GenerateBlock()
    {
        unchecked
        {
            if (++_counterLow == 0)
            {
                _counterHigh++;
            }

            var x0 = (ulong)_counterLow;
            var x1 = (ulong)(_counterLow >> 64);
            var x2 = (ulong)_counterHigh;
            var x3 = (ulong)(_counterHigh >> 64);
            var k0 = _key0;
            var k1 = _key1;
            for (var round = 0; round < 10; round++)
            {
                var left = (UInt128)x0 * 0xd2e7470ee14c6c93;
                var right = (UInt128)x2 * 0xca5a826395121157;
                x0 = (ulong)(right >> 64) ^ x1 ^ k0;
                x2 = (ulong)(left >> 64) ^ x3 ^ k1;
                x1 = (ulong)right;
                x3 = (ulong)left;
                k0 += 0x9e3779b97f4a7c15;
                k1 += 0xbb67ae8584caa73b;
            }

            _remaining = 3;
            _second = x1;
            _third = x2;
            _fourth = x3;
            return x0;
        }
    }
}
