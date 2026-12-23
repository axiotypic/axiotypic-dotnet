// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Defines a value type that wraps an underlying <see cref="IFormattable"/> value
/// of type <typeparamref name="T"/> and can be formatted using a format string
/// and format provider.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type being wrapped.</typeparam>
/// <remarks>
/// The method here hides the one of <see cref="IFormattable"/> and does not implement it, so a type must supply
/// its own. The value generator supplies this method when the struct has a value attribute and implements the
/// interface that the attribute needs, such as <see cref="EquatableValueAttribute"/> and
/// <see cref="IEquatableValue{TSelf, T}"/>.
/// </remarks>
public interface IFormattableValue<TSelf, T> : IValue<TSelf, T>, IFormattable
    where T : IEquatable<T>, IFormattable
    where TSelf : struct, IFormattableValue<TSelf, T>
{
    /// <inheritdoc/>
    new virtual string ToString(string? format, IFormatProvider? formatProvider)
    {
        return TSelf.ConvertTo((TSelf)this).ToString(format, formatProvider);
    }
}
