// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Extension methods for <see cref="Utf8JsonWriter"/> that write the number types of this library.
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
    /// Writes the specified <see cref="INaValue{TSelf, T}"/> numeric value: a JSON null when it is NA,
    /// and otherwise as <see cref="WriteNumberValue{T}(Utf8JsonWriter, T, bool)"/> writes it.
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
        else
        {
            writer.WriteNumberValue(value.Value, allowNamedFloatingPointLiterals);
        }
    }
}
