// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Measurements;

/// <summary>
/// Treats category codes as equal when the default comparer does, but gives them hash codes that the author of a catalog
/// cannot predict.
/// </summary>
/// <remarks>
/// The default hash of a number is public. A catalog can therefore list many distinct codes that share one, and every
/// lookup would search them all.
/// </remarks>
internal sealed class CodeComparer<T> : IEqualityComparer<T> where T : notnull
{
    // The most codes that a lookup may have to compare because their default hashes were chosen to be the same.
    private const int MaxDefaultHashes = 100;

    private CodeComparer()
    {
    }

    /// <summary>Gets the comparer for a codebook, or null if the default hash is safe. That one is faster.</summary>
    /// <remarks>
    /// The numeric types listed are those of a catalog file. Its other types are safe, because text has a seeded hash
    /// already, and a byte or a Boolean has at most 256 values.
    /// </remarks>
    public static IEqualityComparer<T>? ForCount(int count) => count > MaxDefaultHashes &&
        (typeof(T) == typeof(int) || typeof(T) == typeof(ulong) || typeof(T) == typeof(decimal))
            ? new CodeComparer<T>() : null;

    public bool Equals(T? x, T? y) => EqualityComparer<T>.Default.Equals(x, y);

    public int GetHashCode(T code) => SeededHash.Compute(code switch
    {
        ulong number => number,
        decimal number => SeededHash.GetBits(number),
        _ => (uint)code.GetHashCode(),
    });
}
