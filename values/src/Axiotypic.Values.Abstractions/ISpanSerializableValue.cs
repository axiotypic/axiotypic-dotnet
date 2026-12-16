// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Indicates that an <see cref="IValue{TSelf, T}"/> type can be written to and read from a span of characters.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
public interface ISpanSerializableValue<TSelf, T>
    : IValue<TSelf, T>,
      ISpanParsableValue<TSelf, T>,
      ISpanFormattableValue<TSelf, T>
    where T
    : IEquatable<T>,
      ISpanParsable<T>,
      ISpanFormattable
    where TSelf : struct, ISpanSerializableValue<TSelf, T>;
