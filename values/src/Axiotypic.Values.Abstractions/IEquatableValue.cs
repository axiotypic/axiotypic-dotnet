// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Values;

/// <summary>
/// Defines a value type that wraps an underlying equatable value of type <typeparamref name="T"/>
/// and supports equality comparison, span-based formatting and parsing.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type being wrapped.</typeparam>
/// <remarks>
/// A struct with <see cref="EquatableValueAttribute"/> must implement this interface. It adds no members to
/// <see cref="IValue{TSelf, T}"/>. It only limits <typeparamref name="T"/>, so generic code can require
/// <see cref="IValue{TSelf, T}"/> and accept more types.
/// </remarks>
public interface IEquatableValue<TSelf, T>
    : IValue<TSelf, T>
    where T
    : IEquatable<T>,
      IEqualityOperators<T, T, bool>,
      ISpanFormattable,
      ISpanParsable<T>
    where TSelf : struct, IEquatableValue<TSelf, T>;
