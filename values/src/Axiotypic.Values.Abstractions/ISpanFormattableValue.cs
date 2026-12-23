// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Indicates that an <see cref="IValue{TSelf, T}"/> type can be written to a span of characters.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
/// <remarks>
/// The method here hides the one of <see cref="ISpanFormattable"/> and does not implement it, so a type must supply
/// its own. The value generator writes it.
/// </remarks>
public interface ISpanFormattableValue<TSelf, T> : IFormattableValue<TSelf, T>, ISpanFormattable
    where T : IEquatable<T>, ISpanFormattable
    where TSelf : struct, ISpanFormattableValue<TSelf, T>
{
    /// <inheritdoc/>
    new bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return TSelf.ConvertTo((TSelf)this).TryFormat(destination, out charsWritten, format, provider);
    }
}
