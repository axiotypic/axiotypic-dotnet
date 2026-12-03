// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Extension methods for <see cref="Utf8JsonWriter"/> that write the element types of this library.
/// </summary>
internal static class NumericsUtf8JsonWriterExtensions
{
    /// <summary>
    /// Writes the specified <typeparamref name="T"/> value as a JSON number. A <see cref="DateTime64"/>
    /// is written as its total milliseconds.
    /// </summary>
    /// <remarks>
    /// It writes <see cref="DateTime64"/> itself and passes every other type to
    /// <see cref="NumberValueJsonWriter.WriteNumberValue{T}(Utf8JsonWriter, T, bool)"/>.
    /// </remarks>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="allowNamedFloatingPointLiterals">
    /// When <see langword="true"/>, NaN and infinity values for floating-point types are written as JSON
    /// strings using their named representations.
    /// </param>
    public static void WriteNumberValue<T>(
        this Utf8JsonWriter writer,
        T value,
        bool allowNamedFloatingPointLiterals = false)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value is DateTime64 dateTime64)
        {
            writer.WriteNumberValue(dateTime64.TotalMilliseconds);
        }
        else
        {
            NumberValueJsonWriter.WriteNumberValue(writer, value, allowNamedFloatingPointLiterals);
        }
    }

    /// <summary>
    /// Writes the specified <see cref="INaValue{TSelf, T}"/> value, emitting a JSON null when the
    /// value represents N/A and otherwise dispatching to the appropriate JSON token for the
    /// underlying value type.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="allowNamedFloatingPointLiterals">
    /// When <see langword="true"/>, NaN and infinity values for floating-point types are written as JSON
    /// strings using their named representations.
    /// </param>
    public static void WriteNullableValue<TSelf, T>(
        this Utf8JsonWriter writer,
        TSelf value,
        bool allowNamedFloatingPointLiterals = false)
        where T : IEquatable<T>
        where TSelf : struct, INaValue<TSelf, T>
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.IsNa || value.Value is null)
        {
            writer.WriteNullValue();
        }
        else if (value.Value is string stringValue)
        {
            writer.WriteStringValue(stringValue);
        }
        else if (value.Value is char charValue)
        {
            writer.WriteCharValue(charValue);
        }
        else if (value.Value is Guid guidValue)
        {
            writer.WriteStringValue(guidValue);
        }
        else if (value.Value is DateTimeOffset dateTimeOffsetValue)
        {
            writer.WriteStringValue(dateTimeOffsetValue);
        }
        else if (value.Value is DateTime dateTimeValue)
        {
            writer.WriteStringValue(dateTimeValue);
        }
        else if (value.Value is bool boolValue)
        {
            writer.WriteBooleanValue(boolValue);
        }
        else if (value.Value is ulong uint64)
        {
            writer.WriteNumberValue(uint64);
        }
        else if (value.Value is long int64)
        {
            writer.WriteNumberValue(int64);
        }
        else if (value.Value is uint uint32)
        {
            writer.WriteNumberValue(uint32);
        }
        else if (value.Value is int int32)
        {
            writer.WriteNumberValue(int32);
        }
        else if (value.Value is ushort uint16)
        {
            writer.WriteNumberValue(uint16);
        }
        else if (value.Value is short int16)
        {
            writer.WriteNumberValue(int16);
        }
        else if (value.Value is byte uint8)
        {
            writer.WriteNumberValue(uint8);
        }
        else if (value.Value is sbyte int8)
        {
            writer.WriteNumberValue(int8);
        }
        else if (value.Value is float single)
        {
            writer.WriteNumberValue(single, allowNamedFloatingPointLiterals);
        }
        else if (value.Value is double doubleVal)
        {
            writer.WriteNumberValue(doubleVal, allowNamedFloatingPointLiterals);
        }
        else if (value.Value is Half halfVal)
        {
            writer.WriteNumberValue(halfVal, allowNamedFloatingPointLiterals);
        }
        else if (value.Value is decimal decimalVal)
        {
            writer.WriteNumberValue(decimalVal);
        }
        else if (value.Value is DateTime64 dateTime64)
        {
            writer.WriteNumberValue(dateTime64.TotalMilliseconds);
        }
        else
        {
            ThrowHelper.ThrowNotSupportedException($"Writing JSON values of type '{typeof(T)}' is not supported.");
        }
    }

    /// <summary>
    /// Writes the specified <see cref="INaValue{TSelf, T}"/> numeric value, emitting a JSON null when
    /// the value represents N/A and otherwise dispatching to the appropriate numeric writer overload.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="allowNamedFloatingPointLiterals">
    /// When <see langword="true"/>, NaN and infinity values for floating-point types are written as JSON
    /// strings using their named representations.
    /// </param>
    public static void WriteNullableNumberValue<TSelf, T>(
        this Utf8JsonWriter writer,
        TSelf value,
        bool allowNamedFloatingPointLiterals = false)
        where T : struct, INumber<T>
        where TSelf : struct, INaValue<TSelf, T>
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.IsNa)
        {
            writer.WriteNullValue();
        }
        else if (value.Value is ulong uint64)
        {
            writer.WriteNumberValue(uint64);
        }
        else if (value.Value is long int64)
        {
            writer.WriteNumberValue(int64);
        }
        else if (value.Value is uint uint32)
        {
            writer.WriteNumberValue(uint32);
        }
        else if (value.Value is int int32)
        {
            writer.WriteNumberValue(int32);
        }
        else if (value.Value is ushort uint16)
        {
            writer.WriteNumberValue(uint16);
        }
        else if (value.Value is short int16)
        {
            writer.WriteNumberValue(int16);
        }
        else if (value.Value is byte uint8)
        {
            writer.WriteNumberValue(uint8);
        }
        else if (value.Value is sbyte int8)
        {
            writer.WriteNumberValue(int8);
        }
        else if (value.Value is float single)
        {
            writer.WriteNumberValue(single, allowNamedFloatingPointLiterals);
        }
        else if (value.Value is double doubleVal)
        {
            writer.WriteNumberValue(doubleVal, allowNamedFloatingPointLiterals);
        }
        else if (value.Value is Half halfVal)
        {
            writer.WriteNumberValue(halfVal, allowNamedFloatingPointLiterals);
        }
        else if (value.Value is decimal decimalVal)
        {
            writer.WriteNumberValue(decimalVal);
        }
        else if (value.Value is DateTime64 dateTime64)
        {
            writer.WriteNumberValue(dateTime64.TotalMilliseconds);
        }
        else if (T.IsInteger(value.Value))
        {
            writer.WriteNumberValue(long.CreateChecked(value.Value));
        }
        else
        {
            writer.WriteNumberValue(double.CreateChecked(value.Value));
        }
    }

    /// <summary>Writes <paramref name="value"/> as a JSON string of one character.</summary>
    /// <exception cref="JsonException">
    /// <paramref name="value"/> is half of a surrogate pair. A JSON string cannot carry it alone, and
    /// writing it would silently replace it with U+FFFD.
    /// </exception>
    public static void WriteCharValue(this Utf8JsonWriter writer, char value)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (char.IsSurrogate(value))
        {
            throw new JsonException("A lone surrogate character cannot be written as a JSON string.");
        }

        writer.WriteStringValue(new ReadOnlySpan<char>(in value));
    }
}
