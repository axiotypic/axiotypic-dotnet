// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Indicates that an <see cref="IValue{TSelf, T}"/> type can be written to a span of UTF-8 bytes.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
public interface IUtf8SpanFormattableValue<TSelf, T> : IValue<TSelf, T>, IUtf8SpanFormattable
    where T : IEquatable<T>, IUtf8SpanFormattable
    where TSelf : struct, IUtf8SpanFormattableValue<TSelf, T>
{
    /// <inheritdoc/>
    new bool TryFormat(Span<byte> utf8Destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return TSelf.ConvertTo((TSelf)this).TryFormat(utf8Destination, out charsWritten, format, provider);
    }
}
