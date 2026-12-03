// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;


/// <summary>
/// A value that may be missing or unknown. Unlike <see cref="INaValue"/> or <see cref="Nullable{T}"/>,
/// with <see cref="ITriNullable"/>, 'unknown' == 'unknown' is <see langword="false"/>.
/// </summary>
public interface ITriNullable
{
    /// <summary>
    /// Indicates if the current value has been set.
    /// </summary>
    bool HasValue { get; }

    /// <summary>Gets <see langword="true"/> when the value is missing, the inverse of <see cref="HasValue"/>.</summary>
    bool IsMissing => !HasValue;

    /// <summary>
    /// If the value is set (<see cref="HasValue"/>), then returns that value, otherwise throws
    /// a <see cref="NaValueException"/>.
    /// </summary>
    /// <exception cref="NaValueException">Thrown if no value is available
    /// (<see cref="HasValue"/> is false).</exception>
    object Value { get; }
}

/// <summary>
/// A value that may be missing or unknown. Unlike <see cref="INaValue"/> or <see cref="Nullable{T}"/>,
/// with <see cref="ITriNullable"/>, 'unknown' == 'unknown' is <see langword="false"/>.
/// </summary>
/// <remarks>
/// Implementors should implement <see cref="IEquatable{T}.Equals"/> to return <see langword="true"/>
/// if neither value has a value (<c>missing1.Equals(missing2) == true</c>). This is for consistency
/// with the <see cref="IEquatable{T}"/> implementation requirements. (See also:
/// <see href="https://learn.microsoft.com/en-us/dotnet/core/compatibility/core-libraries/7.0/equals-nan">
/// Equals method behavior change for NaN</see>). However, implementors must implement the equality
/// operators to return <see langword="false"/> if either value is missing
/// (<c>(missing1 == missing2) == false</c>, as with <c>(float.NaN == float.NaN) == false</c>).
/// </remarks>
public interface IMissingNullable<TSelf, T>
    : ITriNullable,
      IEquatable<TSelf>,
      IEqualityOperators<TSelf, TSelf, bool>
    where T : IEquatable<T>
    where TSelf : IMissingNullable<TSelf, T>
{
    /// <summary>
    /// Gets a value that represents the 'null' or 'no value' state.
    /// </summary>
    static virtual TSelf Null => default!;

    /// <summary>
    /// If the value is set (<see cref="ITriNullable.HasValue"/>), then returns that value, otherwise
    /// throws a <see cref="NaValueException"/>.
    /// </summary>
    /// <exception cref="NaValueException">Thrown if no value is available
    /// (<see cref="ITriNullable.HasValue"/> is false).</exception>
    new T Value { get; }

    object ITriNullable.Value => Value;

    /// <summary>Returns <see langword="true"/> only when both values are present and equal.</summary>
    static virtual bool Equals(TSelf v1, TSelf v2)
    {
        return v1.HasValue && v2.HasValue && v1.Value.Equals(v2.Value);
    }

    /// <summary>Returns <see langword="true"/> when both values are missing, or both are present and equal.</summary>
    static virtual bool EqualOrMissing(TSelf v1, TSelf v2)
    {
        return v1.HasValue
            ? v2.HasValue && v1.Value.Equals(v2.Value)
            : !v2.HasValue;
    }

    /// <summary>Equality operator; delegates to <see cref="Equals(TSelf, TSelf)"/>.</summary>
    static virtual bool operator ==(TSelf left, TSelf right)
    {
        return TSelf.Equals(left, right);
    }

    /// <summary>Inequality operator.</summary>
    static virtual bool operator !=(TSelf left, TSelf right)
    {
        return !TSelf.Equals(left, right);
    }
}
