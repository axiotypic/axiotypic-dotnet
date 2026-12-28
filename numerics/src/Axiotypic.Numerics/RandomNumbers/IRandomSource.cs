// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Supplies uniformly distributed random words to samplers.</summary>
/// <remarks>
/// Pass the same instance through a sequence of calls to continue its stream. To replay it,
/// start a fresh instance with the same algorithm, seed and stream and repeat the calls in order.
/// </remarks>
public interface IRandomSource
{
    /// <summary>Returns a word drawn from the full range of <see cref="ulong"/>.</summary>
    ulong NextUInt64();

    /// <summary>Returns a word drawn from the full range of <see cref="uint"/>.</summary>
    uint NextUInt32();
}
