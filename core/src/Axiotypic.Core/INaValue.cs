// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic;

/// <summary>
/// A value that can be missing. Each implementation defines which values count as missing.
/// </summary>
public interface INaValue
{
    /// <summary>
    /// Gets whether a value is available.
    /// </summary>
    bool HasValue { get; }

    /// <summary>
    /// Gets whether the value is missing.
    /// </summary>
    bool IsNa { get; }

    /// <summary>
    /// Gets the available value.
    /// </summary>
    /// <exception cref="NaValueException">The value is missing.</exception>
    object Value { get; }
}

/// <summary>
/// A value type that wraps a possibly missing value. The wrapped type can be a value or reference type.
/// </summary>
/// <typeparam name="TSelf">The wrapper type.</typeparam>
/// <typeparam name="T">The underlying type.</typeparam>
public interface INaValue<TSelf, T>
    : INaValue,
      IEquatable<TSelf>,
      IEqualityOperators<TSelf, TSelf, bool>,
      ITernaryEquatable<TSelf>
    where T : notnull, IEquatable<T>
    where TSelf : struct, INaValue<TSelf, T>
{
    /// <summary>
    /// Gets the missing value.
    /// </summary>
    static abstract TSelf Na { get; }

    /// <summary>
    /// Gets the underlying value.
    /// </summary>
    /// <exception cref="NaValueException">The value is missing.</exception>
    new T Value { get; }

    object INaValue.Value => Value;
}
