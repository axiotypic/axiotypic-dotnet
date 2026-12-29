// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>
/// A random source that supplies 32-bit words from pairs in its 64-bit stream.
/// Instances are mutable. Use each on one thread at a time, and a separate one for each independent stream.
/// </summary>
public abstract class RandomSource : IRandomSource
{
    private uint? _spare;

    /// <inheritdoc/>
    public abstract ulong NextUInt64();

    /// <summary>
    /// Returns the low half of a new word, then its high half on the next 32-bit call.
    /// Intervening 64-bit calls leave the saved half untouched, as in NumPy.
    /// </summary>
    public uint NextUInt32()
    {
        if (_spare is { } value)
        {
            _spare = null;
            return value;
        }

        var word = NextUInt64();
        _spare = (uint)(word >> 32);
        return unchecked((uint)word);
    }

    /// <summary>Gets whether the next 32-bit call returns a saved half word.</summary>
    private protected bool HasBufferedBits => _spare.HasValue;

    /// <summary>Discards any saved half word when repositioning the generator.</summary>
    protected void DiscardBufferedBits() => _spare = null;

    /// <summary>Uses an existing <see cref="Random"/> as the source of random bytes.</summary>
    /// <remarks>
    /// Each 64-bit word consumes eight bytes in little-endian order from the supplied instance.
    /// Reuse the adapter to keep any saved 32-bit half. Replay depends on the generator and .NET version.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is null.</exception>
    public static RandomSource FromRandom(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        return new Adapter(random);
    }

    private sealed class Adapter(Random random) : RandomSource
    {
        public override ulong NextUInt64()
        {
            Span<byte> bytes = stackalloc byte[sizeof(ulong)];
#pragma warning disable CA5394 // Simulation adapter must consume the caller's System.Random stream.
            random.NextBytes(bytes);
#pragma warning restore CA5394
            return BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        }
    }
}
