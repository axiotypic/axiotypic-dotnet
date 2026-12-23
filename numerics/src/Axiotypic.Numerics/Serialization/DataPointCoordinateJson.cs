// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Reads and writes a coordinate of a data point, or an NA-aware number. One that is NaN or infinite follows
/// <see cref="JsonNumberHandling.AllowNamedFloatingPointLiterals"/> on the serializer options, as
/// System.Text.Json does for a number of its own.
/// </summary>
/// <remarks>
/// The type is asked what it holds, through <see cref="INumberBase{TSelf}"/>, so a type
/// such as <see cref="NaFloat{T}"/> is read and written like the type it wraps.
/// </remarks>
internal static class DataPointCoordinateJson
{
    public static bool TryRead<T>(ref Utf8JsonReader reader, JsonSerializerOptions options, out T value)
        where T : struct, INumber<T>
    {
        if (reader.TryGetNumber(out value))
        {
            return true;
        }

        return AllowsNamedLiterals(options) && TryReadNamedLiteral(ref reader, out value);
    }

    public static void Write<T>(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        where T : struct, INumber<T>
    {
        var allowNamedLiterals = AllowsNamedLiterals(options);

        if (T.IsFinite(value))
        {
            writer.WriteNumberValue(value, false);
            return;
        }

        if (!allowNamedLiterals)
        {
            throw new JsonException(
                "A value that is NA, NaN or infinite can be written only when the serializer options allow "
                + "named floating-point literals.");
        }

        writer.WriteStringValue(
            T.IsNaN(value) ? "NaN"u8 : T.IsNegative(value) ? "-Infinity"u8 : "Infinity"u8);
    }

    // The three literals, spelled as System.Text.Json spells them. The series reader is more
    // lenient, because the series format also carries "NA".
    private static bool TryReadNamedLiteral<T>(ref Utf8JsonReader reader, out T value)
        where T : struct, INumber<T>
    {
        value = default;

        if (reader.TokenType != JsonTokenType.String)
        {
            return false;
        }

        // Each of the nine characters in "-Infinity" can occupy a six-byte Unicode escape.
        Span<char> buffer = stackalloc char[9 * 6];
        double literal;

        switch (buffer[..reader.CopyShortText(buffer)])
        {
            case "NaN":
                literal = double.NaN;
                break;
            case "Infinity":
                literal = double.PositiveInfinity;
                break;
            case "-Infinity":
                literal = double.NegativeInfinity;
                break;
            default:
                return false;
        }

        // A type with no such value, such as an integer, refuses the conversion.
        try
        {
            value = T.CreateChecked(literal);
        }
        catch (Exception exception) when (exception is OverflowException or NotSupportedException)
        {
            return false;
        }

        return double.IsNaN(literal)
            ? T.IsNaN(value)
            : T.IsInfinity(value) && T.IsNegative(value) == double.IsNegative(literal);
    }

    private static bool AllowsNamedLiterals(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return (options.NumberHandling & JsonNumberHandling.AllowNamedFloatingPointLiterals) != 0;
    }
}
