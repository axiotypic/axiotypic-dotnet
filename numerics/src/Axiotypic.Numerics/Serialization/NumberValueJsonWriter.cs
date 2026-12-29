// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Writes the supported numeric primitives as JSON.
/// </summary>
internal static class NumberValueJsonWriter
{
    // The converters of 128-bit integers need options but read nothing from them.
    private static readonly JsonSerializerOptions s_options = new();

    /// <summary>
    /// Writes the specified <typeparamref name="T"/> value as a JSON number, dispatching to the
    /// appropriate <see cref="Utf8JsonWriter"/> overload for the underlying numeric type.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="allowNamedFloatingPointLiterals">
    /// When <see langword="true"/>, NaN and infinity values for floating-point types are written as JSON
    /// strings using their named representations.
    /// </param>
    public static void WriteNumberValue<T>(
        Utf8JsonWriter writer,
        T value,
        bool allowNamedFloatingPointLiterals = false)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value is ulong uint64)
        {
            writer.WriteNumberValue(uint64);
        }
        else if (value is long int64)
        {
            writer.WriteNumberValue(int64);
        }
        else if (value is uint uint32)
        {
            writer.WriteNumberValue(uint32);
        }
        else if (value is int int32)
        {
            writer.WriteNumberValue(int32);
        }
        else if (value is ushort uint16)
        {
            writer.WriteNumberValue(uint16);
        }
        else if (value is short int16)
        {
            writer.WriteNumberValue(int16);
        }
        else if (value is byte uint8)
        {
            writer.WriteNumberValue(uint8);
        }
        else if (value is sbyte int8)
        {
            writer.WriteNumberValue(int8);
        }
        else if (value is float single)
        {
            if (allowNamedFloatingPointLiterals
                && (float.IsNaN(single)
                    || float.PositiveInfinity.Equals(single)
                    || float.NegativeInfinity.Equals(single)))
            {
                writer.WriteStringValue(single.ToString("G", CultureInfo.InvariantCulture));
            }
            else
            {
                writer.WriteNumberValue(single);
            }
        }
        else if (value is double doubleVal)
        {
            if (allowNamedFloatingPointLiterals
                && (double.IsNaN(doubleVal)
                    || double.PositiveInfinity.Equals(doubleVal)
                    || double.NegativeInfinity.Equals(doubleVal)))
            {
                writer.WriteStringValue(doubleVal.ToString("G", CultureInfo.InvariantCulture));
            }
            else
            {
                writer.WriteNumberValue(doubleVal);
            }
        }
        else if (value is Half halfVal)
        {
            if (allowNamedFloatingPointLiterals
                && (Half.IsNaN(halfVal)
                    || Half.PositiveInfinity.Equals(halfVal)
                    || Half.NegativeInfinity.Equals(halfVal)))
            {
                writer.WriteStringValue(halfVal.ToString("G", CultureInfo.InvariantCulture));
            }
            else
            {
                // Utf8JsonWriter has no Half overload. Every finite Half is represented
                // exactly as float.
                writer.WriteNumberValue((float)halfVal);
            }
        }
        else if (value is decimal decimalVal)
        {
            writer.WriteNumberValue(decimalVal);
        }
        // A finite floating-point coordinate can be integral without fitting in 128 bits.
        // Write the underlying type to preserve its shortest spelling and the sign of zero.
        else if (value is BFloat16 brainVal)
        {
            writer.WriteNumberValue((float)brainVal);
        }
        else if (value is NFloat nativeVal)
        {
            writer.WriteNumberValue((double)nativeVal);
        }
        else if (value is NaFloat<double> naDouble)
        {
            writer.WriteNumberValue((double)naDouble);
        }
        else if (value is NaFloat<float> naSingle)
        {
            writer.WriteNumberValue((float)naSingle);
        }
        else if (value is NaFloat<Half> naHalf)
        {
            writer.WriteNumberValue((float)(Half)naHalf);
        }
        else if (value is NaFloat<BFloat16> naBrain)
        {
            writer.WriteNumberValue((float)(BFloat16)naBrain);
        }
        else if (value is NaFloat<NFloat> naNative)
        {
            writer.WriteNumberValue((double)(NFloat)naNative);
        }
        else if (NumericsNumberHelper.IsDecimalFloatingPoint<T>())
        {
            // Even an integral value can exceed UInt128, and double can lose digits or the entire exponent.
            // A finite Decimal128 needs at most 34 digits, a sign, a point and a signed four-digit exponent.
            Span<byte> text = stackalloc byte[48];
            if (!value.TryFormat(text, out var length, "G", CultureInfo.InvariantCulture))
            {
                throw new JsonException("Cannot format the decimal floating-point number.");
            }

            writer.WriteRawValue(text[..length]);
        }
        else if (T.IsInteger(value))
        {
            // Match the range of the exact integer reader, including unsigned coordinates.
            try
            {
                if (T.IsNegative(value))
                {
                    JsonMetadataServices.Int128Converter.Write(
                        writer, Int128.CreateChecked(value), s_options);
                }
                else
                {
                    JsonMetadataServices.UInt128Converter.Write(
                        writer, UInt128.CreateChecked(value), s_options);
                }
            }
            catch (OverflowException error)
            {
                throw new JsonException("A whole number that needs more than 128 bits cannot be written.", error);
            }
        }
        else
        {
            writer.WriteNumberValue(double.CreateChecked(value));
        }
    }
}
