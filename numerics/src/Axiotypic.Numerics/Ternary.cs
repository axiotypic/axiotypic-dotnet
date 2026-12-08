// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Helpers for three-valued logic.
/// </summary>
public static class Ternary
{
    /// <summary>
    /// Compares two <see cref="INaValue{TSelf, T}"/> values for equality and returns a <see cref="Trilean"/>
    /// value indicating the result.
    /// </summary>
    /// <typeparam name="TSelf">The type that wraps the possibly missing value.</typeparam>
    /// <typeparam name="T">The underlying data type of the Na values.</typeparam>
    /// <param name="left">The first value to compare.</param>
    /// <param name="right">The second value to compare.</param>
    /// <returns>A <see cref="Trilean"/> indicating the result of the comparison:
    /// <see cref="Trilean.Na"/> if either value is Na, <see cref="Trilean.True"/>
    /// if the values are not Na and equal, or <see cref="Trilean.False"/> if the
    /// values are not Na and not equal.</returns>
    public static Trilean Equals<TSelf, T>(TSelf left, TSelf right)
        where T : notnull, IEquatable<T>
        where TSelf : struct, INaValue<TSelf, T>
    {
        if (left.IsNa || right.IsNa)
        {
            return Trilean.Na;
        }

        if (left.Value.Equals(right.Value))
        {
            return Trilean.True;
        }

        return Trilean.False;
    }

    /// <summary>
    /// Compares two nullable value types for equality and returns a <see cref="Trilean"/>
    /// value indicating the result.
    /// </summary>
    /// <typeparam name="T">The type of the values to compare. Must be a value type that
    /// implements <see cref="IEquatable{T}"/>.</typeparam>
    /// <param name="left">The first value to compare. Can be <see langword="null"/>.</param>
    /// <param name="right">The second value to compare. Can be <see langword="null"/>.</param>
    /// <returns>A <see cref="Trilean"/> indicating the result of the comparison:
    /// <see cref="Trilean.Na"/> if either value is <see langword="null"/>, <see cref="Trilean.True"/>
    /// if the values are not null and equal, or  <see cref="Trilean.False"/> if the
    /// values are not null and not equal.</returns>
    public static Trilean Equals<T>(T? left, T? right)
        where T : struct, IEquatable<T>
    {
        if (left is null || right is null)
        {
            return Trilean.Na;
        }

        if (left.Value.Equals(right.Value))
        {
            return Trilean.True;
        }

        return Trilean.False;
    }

    /// <summary>
    /// Compares two values for equality using three-valued logic and returning a <see cref="Trilean"/> result.
    /// </summary>
    /// <param name="left">The first value to compare.</param>
    /// <param name="right">The second value to compare.</param>
    /// <returns>A <see cref="Trilean"/> value indicating the result of the comparison:
    /// <see cref="Trilean.True"/> if the values are equal, <see cref="Trilean.False"/> if they are not equal,
    /// or <see cref="Trilean.Na"/> if either value is unknown.</returns>
    public static Trilean Equals<T>(T left, T right)
        where T : struct, INaValue, IEquatable<T>
    {
        if (!(left.HasValue && right.HasValue))
        {
            return Trilean.Na;
        }

        return left.Equals(right);
    }

    /// <summary>
    /// Returns <see langword="true"/> when both values have a value and are equal.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if neither value is Na and the two values are equal,
    /// otherwise <see langword="false"/>.
    /// </returns>
    public static bool EqualAndNeitherNa<T>(T left, T right)
        where T : struct, INaValue, IEquatable<T>
    {
        return Equals(left, right).IsTrue;
    }

    /// <summary>
    /// Returns <see langword="true"/> when both nullable values have a value and are equal.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if neither value is <see langword="null"/> and the two values are equal,
    /// otherwise <see langword="false"/>.
    /// </returns>
    public static bool EqualAndNeitherNa<T>(T? left, T? right)
        where T : struct, IEquatable<T>
    {
        return Equals(left, right).IsTrue;
    }

    /// <summary>
    /// Compares two values for equality, considering two missing values equal.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if both values are equal or both values are unknown, otherwise <see langword="false"/>.
    /// </returns>
    /// <remarks>
    /// This matches <see cref="Nullable{T}.Equals"/> for two missing values.
    /// </remarks>
    public static bool EqualOrBothNa<T>(T left, T right)
        where T : struct, INaValue, IEquatable<T>
    {
        if (left.IsNa)
        {
            return right.IsNa;
        }

        return left.Equals(right);
    }

    /// <summary>
    /// Compares two nullable value types for equality, treating <see langword="null"/>
    /// as the unknown/Na signal.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if both values are equal or both values are <see langword="null"/>,
    /// otherwise <see langword="false"/>.
    /// </returns>
    /// <remarks>
    /// Only outer <see cref="Nullable{T}"/> nullability is inspected. If
    /// <typeparamref name="T"/> itself implements <see cref="INaValue"/>, an inner Na
    /// value is not detected. Use the
    /// <see cref="EqualOrBothNa{T}(T, T)"/> overload for Na-aware comparison.
    /// </remarks>
    public static bool EqualOrBothNa<T>(T? left, T? right)
        where T : struct, IEquatable<T>
    {
        if (left is null)
        {
            return right is null;
        }

        if (right is null)
        {
            return false;
        }

        return left.Value.Equals(right.Value);
    }

    /// <summary>
    /// Compares two values for equality, considering either missing value a match.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if both values are equal or either value is unknown, otherwise <see langword="false"/>.
    /// </returns>
    public static bool EqualOrEitherNa<T>(T left, T right)
        where T : struct, INaValue, IEquatable<T>
    {
        if (left.IsNa || right.IsNa)
        {
            return true;
        }

        return left.Equals(right);
    }

    /// <summary>
    /// Compares two nullable value types for equality, treating <see langword="null"/>
    /// as the unknown/Na signal.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if both values are equal or either value is <see langword="null"/>,
    /// otherwise <see langword="false"/>.
    /// </returns>
    /// <remarks>
    /// Only outer <see cref="Nullable{T}"/> nullability is inspected. If
    /// <typeparamref name="T"/> itself implements <see cref="INaValue"/>, an inner Na
    /// value is not detected. Use the
    /// <see cref="EqualOrEitherNa{T}(T, T)"/> overload for Na-aware comparison.
    /// </remarks>
    public static bool EqualOrEitherNa<T>(T? left, T? right)
        where T : struct, IEquatable<T>
    {
        if (left is null || right is null)
        {
            return true;
        }

        return left.Value.Equals(right.Value);
    }
}
