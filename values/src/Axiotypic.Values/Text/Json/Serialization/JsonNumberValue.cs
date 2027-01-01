// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values.Text.Json.Serialization;

internal static class JsonNumberValue
{
    // The length of long.MinValue. A JSON integer has no leading zeros, so no longer name can fit an integer type.
    public const int MaxIntegerLength = 20;

    public delegate bool TryGetNumber<T>(ref Utf8JsonReader reader, out T number);

    // Creates the value, or throws a JsonException that does not repeat the rejected number.
    public static TValue Create<TValue, T>(T number)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        // A floating-point reader can return infinity on overflow. WriteNumberValue cannot write it back.
        return T.IsFinite(number) && TValue.TryFromValue(number, out var result)
            ? result
            : throw new JsonException($"Invalid {typeof(TValue).Name} value.");
    }

    // Reads a property name whose text, once unescaped, is a JSON number that the type's value converter accepts. The
    // serializer's own converters also accept spellings such as 007, +7 and .5, which would give one key several names.
    // A number with a fraction has no longest spelling, so its converters pass int.MaxValue as the longest name.
    public static TValue ReadPropertyName<TValue, T>(
        ref Utf8JsonReader reader, int maxLength, TryGetNumber<T> tryGetNumber)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        if (reader.TokenType != JsonTokenType.PropertyName)
        {
            throw new JsonException($"Expected a property name for {typeof(TValue).Name}.");
        }

        if (!reader.HasValueSequence && !reader.ValueIsEscaped)
        {
            return ParsePropertyName<TValue, T>(reader.ValueSpan, tryGetNumber);
        }

        var length = JsonEscapedValue.GetBufferLength<TValue>(ref reader, maxLength, utf8: true);
        var rented = SpanOwner<byte>.Empty;
        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            return ParsePropertyName<TValue, T>(buffer[..JsonEscapedValue.CopyUtf8(ref reader, buffer)], tryGetNumber);
        }
    }

    // Writes the text that the serializer writes for a key of type T, which is also the text of the JSON number. Like a
    // value, a key that could not be read back is refused.
    public static void WritePropertyName<TValue, T>(
        Utf8JsonWriter writer, TValue value, JsonConverter<T> converter, JsonSerializerOptions options)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        var number = GetNumber<TValue, T>(value);

        // The serializer's converter for float would write NaN and infinity, which cannot be read back.
        if (!T.IsFinite(number))
        {
            throw new ArgumentException("A number that is not finite cannot be a JSON property name.", nameof(value));
        }

        converter.WriteAsPropertyName(writer, number, options);
    }

    private static TValue ParsePropertyName<TValue, T>(ReadOnlySpan<byte> name, TryGetNumber<T> tryGetNumber)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        var number = new Utf8JsonReader(name);
        try
        {
            // The reader skips white space, so check that the number is the whole name.
            if (number.Read()
                && number.TokenType == JsonTokenType.Number
                && number.ValueSpan.Length == name.Length
                && tryGetNumber(ref number, out var value)
                && T.IsFinite(value)
                && TValue.TryFromValue(value, out var result))
            {
                return result;
            }
        }
        catch (JsonException)
        {
            // The reader's message can repeat part of the name, and gives a position within the name.
        }

        throw new JsonException($"Invalid property name for {typeof(TValue).Name}.");
    }

    // Gets the number to write, or throws if the value is a zero that Create would reject.
    public static T GetNumber<TValue, T>(TValue value)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        var number = TValue.ConvertTo(value);
        if (T.IsZero(number) && !TValue.TryFromValue(number, out _))
        {
            UninitializedValue.ThrowCannotWrite<TValue>();
        }

        return number;
    }
}
