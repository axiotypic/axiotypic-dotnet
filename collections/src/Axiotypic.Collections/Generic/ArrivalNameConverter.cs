// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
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
internal sealed class ArrivalNameConverter(JsonConverter<string> inner, bool keepInstances) : JsonConverter<string>
{
    // The names that the caller's converter returned, by the marked name that stands for each until the object ends.
    private readonly ConditionalWeakTable<string, string>? _originals = keepInstances ? new() : null;

    // One 64-bit number, as four UTF-16 code units.
    private const int MarkLength = 4;

    // Each thread takes this many numbers at a time, so that threads seldom wait for each other.
    private const int BlockSize = 1024;

    private static long s_reserved;

    [ThreadStatic]
    private static long t_next;

    [ThreadStatic]
    private static long t_end;

    /// <summary>
    /// Returns a contract that marks each name, or the same contract if this cannot wrap its converter.
    /// </summary>
    /// <param name="key">The contract for the names.</param>
    /// <param name="keepInstances">
    /// Whether <see cref="Remove"/> must return the same object that the caller's converter did. A comparer can tell two
    /// strings with the same text apart.
    /// </param>
    internal static JsonTypeInfo Wrap(JsonTypeInfo key, bool keepInstances)
    {
        if (key is not JsonTypeInfo<string> { Converter: JsonConverter<string> converter })
        {
            return key;
        }

        // The serializer's own converter creates every string, so no caller can hold one of them.
        var info = JsonMetadataServices.CreateValueInfo<string>(key.Options, new ArrivalNameConverter(
            converter, keepInstances && !ReferenceEquals(converter, JsonMetadataServices.StringConverter)));
        info.OriginatingResolver = key.OriginatingResolver;
        return info;
    }

    /// <summary>Returns the name that the JSON holds, for a name that this converter read.</summary>
    internal string Remove(string name, JsonSerializerOptions options)
    {
        return !options.AllowDuplicateProperties ? name
            : _originals is not null && _originals.TryGetValue(name, out var original) ? original
            : name[..^MarkLength];
    }

    // The serializer names the converter in an error. Name the caller's, which is the one that can be at fault.
    public override string? ToString()
    {
        return inner.ToString();
    }

    // The contract for a key never reads or writes a value.
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        throw new NotSupportedException();
    }

    public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var name = inner.ReadAsPropertyName(ref reader, typeToConvert, options);

        // If duplicates are not allowed, let the serializer reject an exact repeat where it finds it.
        // It also rejects a null name from a caller's converter.
        if (name is null || !options.AllowDuplicateProperties)
        {
            return name!;
        }

        var markedName = string.Create(name.Length + MarkLength, (name, NextMark()), static (marked, state) =>
        {
            state.name.CopyTo(marked);
            for (var i = 1; i <= MarkLength; i++)
            {
                marked[^i] = (char)(state.Item2 >> (16 * (i - 1)));
            }
        });
        _originals?.Add(markedName, name);
        return markedName;
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        inner.WriteAsPropertyName(writer, value, options);
    }

    // The numbers need not follow the order of arrival. They only have to differ, even if a read moves between threads.
    private static long NextMark()
    {
        if (t_next == t_end)
        {
            t_end = Interlocked.Add(ref s_reserved, BlockSize);
            t_next = t_end - BlockSize;
        }

        return t_next++;
    }
}
