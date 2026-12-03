// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// A <see cref="JsonConverterFactory"/> that supplies <see cref="JsonStringRangeConverter{T}"/>
/// instances for <see cref="Range{T}"/> values.
/// </summary>
/// <remarks>
/// Applied to <see cref="Range{T}"/> via a type-level <see cref="JsonConverterAttribute"/> so that
/// ranges serialize as JSON strings (for example <c>"2026:2026"</c>) consistently under both
/// reflection-based serialization and the System.Text.Json source generator. Without the
/// type-level attribute the source generator emits a structural object (<c>{"start":…,"end":…}</c>)
/// while the framework's runtime options register the string converter, so the two wire formats
/// diverge and cross-context round-trips fail.
/// </remarks>
public sealed class JsonStringRangeConverterFactory : JsonConverterFactory
{
    /// <inheritdoc/>
    public override bool CanConvert(Type typeToConvert)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        return typeToConvert.IsGenericType
            && typeToConvert.GetGenericTypeDefinition() == typeof(Range<>);
    }

    /// <inheritdoc/>
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        var elementType = typeToConvert.GetGenericArguments()[0];

        // Return the cached singletons for the supported element types so the factory remains
        // trim- and AOT-safe (no Type.MakeGenericType / Activator.CreateInstance).
        return Type.GetTypeCode(elementType) switch
        {
            TypeCode.Byte => JsonStringRangeConverter<byte>.Default,
            TypeCode.Int16 => JsonStringRangeConverter<short>.Default,
            TypeCode.Int32 => JsonStringRangeConverter<int>.Default,
            TypeCode.Int64 => JsonStringRangeConverter<long>.Default,
            TypeCode.SByte => JsonStringRangeConverter<sbyte>.Default,
            TypeCode.UInt16 => JsonStringRangeConverter<ushort>.Default,
            TypeCode.UInt32 => JsonStringRangeConverter<uint>.Default,
            TypeCode.UInt64 => JsonStringRangeConverter<ulong>.Default,
            _ => throw new NotSupportedException(
                $"No {nameof(JsonStringRangeConverter<int>)} is registered for Range element type '{elementType}'. "
                + "Register a converter for that element type in the serializer options."),
        };
    }
}
