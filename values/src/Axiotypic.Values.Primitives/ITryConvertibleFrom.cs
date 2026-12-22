// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Primitives;

/// <summary>
/// Represents a type that may be converted from another type.
/// </summary>
/// <typeparam name="TSelf">The type produced by the conversion.</typeparam>
/// <typeparam name="TFrom">The source type.</typeparam>
[SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "Cannot name from type parameter")]
public interface ITryConvertibleFrom<TSelf, TFrom>
    where TSelf : ITryConvertibleFrom<TSelf, TFrom>
{
    /// <summary>
    /// Attempts to convert a value of type <typeparamref name="TFrom"/> to a value of type <typeparamref name="TSelf"/>.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <param name="result">The converted value when the conversion succeeds.</param>
    /// <returns><see langword="true"/> if <paramref name="value"/> was converted to a
    /// valid <typeparamref name="TSelf"/> value contained in <paramref name="result"/>, otherwise
    /// <see langword="false"/>.</returns>
    static abstract bool TryFromValue(TFrom value, out TSelf result);

    /// <summary>
    /// Converts a value of type <typeparamref name="TFrom"/> to a value of type <typeparamref name="TSelf"/>.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    static abstract explicit operator TSelf(TFrom value);

    /// <summary>
    /// Converts a value of type <typeparamref name="TFrom"/> to a value of type <typeparamref name="TSelf"/>,
    /// throwing an exception if the conversion fails.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The converted value.</returns>
    /// <exception cref="InvalidCastException">Thrown by the default implementation when <paramref name="value"/>
    /// cannot be converted to a valid <typeparamref name="TSelf"/>. An implementation may throw another exception:
    /// generated value types throw <see cref="ArgumentOutOfRangeException"/>.</exception>
    static virtual TSelf FromValue(TFrom value)
    {
        return !TSelf.TryFromValue(value, out var result)
            ? throw new InvalidCastException($"Cannot convert {typeof(TFrom)} to {typeof(TSelf)}.")
            : result;
    }
}
