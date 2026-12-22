// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;

namespace Axiotypic.Values;

/// <summary>
/// A <see cref="TypeConverter"/> that converts between an <see cref="IValue{TValue, T}"/>
/// and its underlying primitive value of type <typeparamref name="T"/>.
/// </summary>
/// <remarks>String conversions use the value's display format, including when the underlying type is a string.</remarks>
public class ValueTypeConverter<TValue, T> : TypeConverter
    where T : IEquatable<T>
    where TValue : struct, IValue<TValue, T>
{
    /// <inheritdoc/>
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
    {
        return sourceType == typeof(TValue) || sourceType == typeof(T) || base.CanConvertFrom(context, sourceType);
    }

    /// <inheritdoc/>
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is TValue)
        {
            return value;
        }

        return value is T input && TValue.TryFromValue(input, out var result)
            ? result
            : base.ConvertFrom(context, culture, value);
    }

    /// <inheritdoc/>
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
    {
        return destinationType == typeof(T) || base.CanConvertTo(context, destinationType);
    }

    /// <inheritdoc/>
    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        return destinationType != typeof(string) && destinationType == typeof(T) && value is TValue wrapped
            ? TValue.ConvertTo(wrapped)
            : base.ConvertTo(context, culture, value, destinationType);
    }
}
