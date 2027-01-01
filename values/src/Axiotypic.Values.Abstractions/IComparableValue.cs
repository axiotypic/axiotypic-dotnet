// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Values;

/// <summary>
/// Defines a value type that wraps a comparable value and supports comparison operators.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type being wrapped.</typeparam>
/// <remarks>
/// A struct with <see cref="ComparableValueAttribute"/> must implement this interface. To order values in generic code,
/// require <see cref="IComparable{T}"/>.
/// </remarks>
public interface IComparableValue<TSelf, T>
    : IEquatableValue<TSelf, T>,
      IComparable<TSelf>,
      IComparisonOperators<TSelf, TSelf, bool>
    where T
    : IEquatable<T>,
      IComparable<T>,
      IEqualityOperators<T, T, bool>,
      ISpanFormattable,
      ISpanParsable<T>
    where TSelf : struct, IComparableValue<TSelf, T>;
