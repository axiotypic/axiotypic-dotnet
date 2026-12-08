// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// A common interface for types that can be compared using a ternary comparison (<see cref="TernaryEquals(T)"/>),
/// returning a <see cref="Trilean"/> result indicating <see langword="true"/>,  <see langword="false"/>
/// or <c>NA</c> (unknown, missing, <see langword="null"/> or NaN).
/// </summary>
/// <typeparam name="T">The type of the other value to compare with.</typeparam>
/// <remarks>
/// <see cref="ITernaryEquatable{T}"/> does not extend <see cref="IEquatable{T}"/>. However, implementors
/// should consider implementing <see cref="IEquatable{T}"/> to disambiguate equality comparisons.
/// <para>Implementors should avoid implementing default equality operators returning <see cref="Trilean"/>
/// in preference to <see langword="bool"/> (<see cref="IEqualityOperators{TSelf, TOther, Trilean}"/>)
/// as this may be unexpected for many .NET users. If essential, implement
/// <see cref="IEqualityOperators{TSelf, TOther, Trilean}"/> explicitly and rely on users wanting that
/// behaviour from operators to cast appropriately.</para>
/// </remarks>
public interface ITernaryEquatable<T>
{
    /// <summary>
    /// Returns a ternary comparison of the two values.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns>
    /// A <see cref="Trilean"/> giving the result of the comparison: if the two values are
    /// <b>known to be equal</b>, returns <see cref="Trilean.True"/>, if the two values are
    /// <b>known to be not equal</b>, returns <see cref="Trilean.False"/>, <b>otherwise</b>
    /// returns <see cref="Trilean.Na"/> (either or both values are 'unknown').
    /// </returns>
    Trilean TernaryEquals(T other);

    /// <summary>
    /// Returns <see langword="true"/> if the two values are known to be equal and neither is
    /// <c>NA</c> (such as <see langword="null"/> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>).
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    virtual bool EqualAndNotNa(T other)
    {
        return TernaryEquals(other).IsTrue;
    }

    /// <summary>
    /// Returns <see langword="true"/> if the two values are known to be equal or <b>both</b> are
    /// <c>NA</c> (such as <see langword="null"/> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>).
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    bool EqualOrBothNa(T other);

    /// <summary>
    /// Returns <see langword="true"/> if the two values are known to be equal or <b>either</b> is
    /// <c>NA</c> (such as <see langword="null"/> or <see cref="IFloatingPointIeee754{TSelf}.NaN"/>).
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    bool EqualOrEitherNa(T other);
}
