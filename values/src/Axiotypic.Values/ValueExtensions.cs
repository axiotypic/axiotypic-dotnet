// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// Extension methods for converting between primitive values and <see cref="IValue{TValue, T}"/> instances.
/// </summary>
public static class ValueExtensions
{
    // FromValue always names its own parameter, "value". Constructors must name the caller's argument.
    internal static TValue Create<TValue, T>(T value, string paramName)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TValue.TryFromValue(value, out var result)
            ? result
            : throw new ArgumentOutOfRangeException(paramName, $"Invalid {typeof(TValue).Name} value.");
    }

    /// <summary>
    /// Casts a primitive <typeparamref name="T"/> to a <typeparamref name="TValue"/>,
    /// throwing <see cref="InvalidCastException"/> if the primitive is not a valid value.
    /// </summary>
    /// <exception cref="InvalidCastException">The supplied value is not a valid <typeparamref name="TValue"/>.</exception>
    public static TValue CastToValue<TValue, T>(this T value)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TValue.TryFromValue(value, out var result)
           ? result
           : throw new InvalidCastException($"Cannot convert {typeof(T).Name} to {typeof(TValue).Name}.");
    }
}
