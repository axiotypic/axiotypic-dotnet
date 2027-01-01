// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

/// <summary>
/// The JSON form for which the value generator attaches a converter to a value type.
/// </summary>
public enum ValueJson
{
    /// <summary>
    /// The generator attaches no JSON converter.
    /// </summary>
    None = 0,

    /// <summary>
    /// A JSON number, for a type that wraps <see cref="sbyte"/>, <see cref="byte"/>, <see cref="short"/>,
    /// <see cref="ushort"/>, <see cref="int"/>, <see cref="uint"/>, <see cref="long"/>, <see cref="ulong"/>,
    /// <see cref="float"/>, <see cref="double"/> or <see cref="decimal"/>. The generator names the matching
    /// converter, such as <c>JsonInt32ValueConverter&lt;TSelf&gt;</c>. A floating-point number
    /// that overflows to infinity is rejected. As a property name, the value is the same number in quotes.
    /// </summary>
    Number = 1,

    /// <summary>
    /// A JSON string of the formatted value. The generator names
    /// <c>JsonUtf8SpanSerializableValueConverter&lt;TSelf, T&gt;</c> when the type implements
    /// <see cref="IUtf8SpanSerializable{TSelf}"/> and the underlying type formats and parses UTF-8, and
    /// <c>JsonSpanSerializableValueConverter&lt;TSelf, T&gt;</c> otherwise. Both converters
    /// also read and write the value as a property name.
    /// </summary>
    String = 2,
}
