// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

/// <summary>
/// Compares values for equality when either value can be unknown.
/// </summary>
/// <typeparam name="T">The type of the other value.</typeparam>
public interface ITernaryEquatable<T>
{
    /// <summary>
    /// Returns <see cref="Trilean.Na"/> if either value is unknown. Otherwise returns
    /// <see cref="Trilean.True"/> for equal values and <see cref="Trilean.False"/> for unequal values.
    /// </summary>
    Trilean TernaryEquals(T other);

    /// <summary>
    /// Returns <see langword="true"/> if the two values are known to be equal and neither is
    /// unknown.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    virtual bool EqualAndNotNa(T other)
    {
        return TernaryEquals(other).IsTrue;
    }

    /// <summary>
    /// Returns <see langword="true"/> if the two values are known to be equal or both are
    /// unknown.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    bool EqualOrBothNa(T other);

    /// <summary>
    /// Returns <see langword="true"/> if the two values are known to be equal or either is
    /// unknown.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    bool EqualOrEitherNa(T other);
}
