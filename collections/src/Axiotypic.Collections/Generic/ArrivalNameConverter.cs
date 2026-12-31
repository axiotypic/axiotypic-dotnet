// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Makes each JSON name that a dictionary reads different from the others, so that repeats stay in the order they arrive.
/// </summary>
/// <remarks>
/// System.Text.Json collects the properties of a read-only dictionary in a <see cref="Dictionary{TKey, TValue}"/>. A
/// repeated name keeps its first place there, so the order no longer says which of two names that sort as equal came last.
/// The serializer creates that dictionary itself and gives no converter or callback access to it, so nothing can replace the
/// earlier entry. It therefore holds every value until the object ends, including those that a repeated name replaces.
/// This covers strings, which the default comparer orders by culture. A repeat can still lose its place for a custom key
/// type whose comparer treats unequal keys as the same, or if the caller reads strings with a converter for objects.
/// </remarks>
internal sealed class ArrivalNameConverter(JsonConverter<string> inner) : JsonConverter<string>
{
    // One 64-bit number, as four UTF-16 code units.
    private const int MarkLength = 4;

    private static long s_arrivals;

    /// <summary>
    /// Returns a contract that marks each name, or the same contract if this cannot wrap its converter.
    /// </summary>
    internal static JsonTypeInfo Wrap(JsonTypeInfo key)
    {
        if (key is not JsonTypeInfo<string> { Converter: JsonConverter<string> converter })
        {
            return key;
        }

        var info = JsonMetadataServices.CreateValueInfo<string>(key.Options, new ArrivalNameConverter(converter));
        info.OriginatingResolver = key.OriginatingResolver;
        return info;
    }

    /// <summary>Returns the name that the JSON holds, for a name that this converter read.</summary>
    internal static string Remove(string name, JsonSerializerOptions options)
    {
        return options.AllowDuplicateProperties ? name[..^MarkLength] : name;
    }

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return inner.Read(ref reader, typeToConvert, options);
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        inner.Write(writer, value, options);
    }

    public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var name = inner.ReadAsPropertyName(ref reader, typeToConvert, options);

        // If duplicates are not allowed, let the serializer reject an exact repeat where it finds it.
        // It also rejects a null name from a caller's converter.
        return name is null || !options.AllowDuplicateProperties
            ? name!
            : string.Create(name.Length + MarkLength, (name, Interlocked.Increment(ref s_arrivals)), static (marked, state) =>
            {
                state.name.CopyTo(marked);
                for (var i = 1; i <= MarkLength; i++)
                {
                    marked[^i] = (char)(state.Item2 >> (16 * (i - 1)));
                }
            });
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        inner.WriteAsPropertyName(writer, value, options);
    }
}
