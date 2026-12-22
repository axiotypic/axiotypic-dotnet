// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes a <see cref="NaValue{T}"/> as <typeparamref name="T"/> itself.
/// NA is <c>null</c>.
/// </summary>
/// <typeparam name="T">The underlying value type.</typeparam>
public sealed class NaValueJsonConverter<T> : JsonConverter<NaValue<T>>
    where T : IEquatable<T>, IComparable<T>, ISpanParsable<T>
{
    /// <inheritdoc/>
    public override bool HandleNull => true;

    /// <inheritdoc/>
    public override NaValue<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.Null
            ? NaValue<T>.Na
            : JsonSerializer.Deserialize(ref reader, GetTypeInfo(options));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, NaValue<T> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.IsNa)
        {
            writer.WriteNullValue();
        }
        else
        {
            JsonSerializer.Serialize(writer, value.Value, GetTypeInfo(options));
        }
    }

    private static JsonTypeInfo<T> GetTypeInfo(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // A source-generated context does not look inside this converter, so it can lack T. This library's own context
        // has the types that a series holds as NaValue<T>. For any other type, the options say what is missing.
        return options.TryGetTypeInfo<T>(out var typeInfo)
            ? typeInfo
            : (JsonTypeInfo<T>?)NumericsJsonSerializationContext.Default.GetTypeInfo(typeof(T)) ?? options.GetTypeInfo<T>();
    }
}
