// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Primitives;

/// <summary>
/// Represents a type that can be converted to another type.
/// </summary>
/// <typeparam name="TFrom">The type that can be converted.</typeparam>
/// <typeparam name="TTo">The type that <typeparamref name="TFrom"/> can be converted to.</typeparam>
[SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "Cannot name from type parameter")]
public interface IConvertibleTo<TFrom, TTo>
    where TFrom : IConvertibleTo<TFrom, TTo>
{
    /// <summary>
    /// Gets a value of type <typeparamref name="TTo"/> from a <typeparamref name="TFrom"/> value.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    static virtual implicit operator TTo(TFrom value)
    {
        return TFrom.ConvertTo(value);
    }

    /// <summary>
    /// Converts a <typeparamref name="TFrom"/> value to a <typeparamref name="TTo"/> value.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    static abstract TTo ConvertTo(TFrom value);
}
