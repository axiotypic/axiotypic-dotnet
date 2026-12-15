// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Values;

/// <summary>
/// Defines a value type that wraps an underlying value of type <typeparamref name="T"/>
/// and supports arithmetic addition, subtraction, increment and decrement operations.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type being wrapped.</typeparam>
public interface IAddableValue<TSelf, T>
    : IComparableValue<TSelf, T>,
      IAdditionOperators<TSelf, TSelf, TSelf>,
      IDecrementOperators<TSelf>,
      IIncrementOperators<TSelf>,
      ISubtractionOperators<TSelf, TSelf, TSelf>,
      IUnaryPlusOperators<TSelf, TSelf>,
      IUnaryNegationOperators<TSelf, TSelf>
    where T
    : IAdditionOperators<T, T, T>,
      IDecrementOperators<T>,
      IComparable<T>,
      IComparisonOperators<T, T, bool>,
      IEqualityOperators<T, T, bool>,
      IEquatable<T>,
      IIncrementOperators<T>,
      ISpanFormattable,
      ISpanParsable<T>,
      ISubtractionOperators<T, T, T>,
      IUnaryPlusOperators<T, T>,
      IUnaryNegationOperators<T, T>
    where TSelf : struct, IAddableValue<TSelf, T>;
