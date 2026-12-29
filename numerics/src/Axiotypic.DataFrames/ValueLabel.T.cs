// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames;

/// <summary>
/// Specifies a label for a data value.
/// </summary>
public readonly record struct ValueLabel<T> : IValueLabel<T>
    where T : IEquatable<T>
{
    /// <summary>Creates a value-label pair.</summary>
    [JsonConstructor]
    public ValueLabel(T value, string label)
    {
        Value = value;
        Label = label;
    }

    /// <summary>Gets the data value.</summary>
    [JsonPropertyName("value")]
    public T Value { get; }

    /// <summary>Gets the label associated with the value.</summary>
    [JsonPropertyName("label")]
    public string Label { get; }

    object? IValueLabel.Value => Value;

    /// <summary>
    /// Deconstructs the <see cref="ValueLabel{T}"/> into its components.
    /// </summary>
    /// <param name="value">The value component.</param>
    /// <param name="label">The label component.</param>
    public void Deconstruct(out T value, out string label)
    {
        value = Value;
        label = Label;
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>Implicitly creates a <see cref="ValueLabel{T}"/> from a <c>(value, label)</c> tuple.</summary>
    public static implicit operator ValueLabel<T>((T value, string label) tuple)
    {
        return new(tuple.value, tuple.label);
    }

    /// <summary>Implicitly converts a <see cref="ValueLabel{T}"/> to a <c>(value, label)</c> tuple.</summary>
    public static implicit operator (T value, string label)(ValueLabel<T> valueLabel)
    {
        return (valueLabel.Value, valueLabel.Label);
    }
}
