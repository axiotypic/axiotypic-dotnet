// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Supplies uniformly distributed random words to samplers.</summary>
/// <remarks>
/// Reuse an instance to continue its stream. For a seeded generator, replay the same calls in order
/// with the same algorithm, seed and stream. Implementations must supply fresh uniform words even
/// when callers mix the two widths. Rejection samplers can retry indefinitely if a source repeats
/// a rejected value.
/// </remarks>
public interface IRandomSource
{
    /// <summary>Returns a word drawn from the full range of <see cref="ulong"/>.</summary>
    ulong NextUInt64();

    /// <summary>Returns a word drawn from the full range of <see cref="uint"/>.</summary>
    uint NextUInt32();
}
