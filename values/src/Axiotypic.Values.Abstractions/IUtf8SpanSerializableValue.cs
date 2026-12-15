// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Indicates that an <see cref="IValue{TSelf, T}"/> type can be written to and read from a span of bytes.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
public interface IUtf8SpanSerializableValue<TSelf, T> : IValue<TSelf, T>, IUtf8SpanParsableValue<TSelf, T>, IUtf8SpanFormattableValue<TSelf, T>
    where T : IEquatable<T>, IUtf8SpanParsable<T>, IUtf8SpanFormattable
    where TSelf : struct, IUtf8SpanSerializableValue<TSelf, T>;
