// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// A label and its value, for code that does not know the type of the value.
/// </summary>
public interface IValueLabel
{
    /// <summary>Gets the boxed value.</summary>
    object? Value { get; }

    /// <summary>Gets the label.</summary>
    string Label { get; }
}

/// <summary>
/// A label-and-value pair where the value is strongly typed.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public interface IValueLabel<T> : IValueLabel
    where T : IEquatable<T>
{
    /// <summary>Gets the value.</summary>
    new T Value { get; }
}
