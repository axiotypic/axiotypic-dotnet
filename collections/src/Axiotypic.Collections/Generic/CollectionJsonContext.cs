// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

// An attributed converter hides the element and key types from the caller's source generator.
// Supply scalar metadata when its context has no entry, and keep the caller's converters and options.
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(char))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(sbyte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(ushort))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(Int128))]
[JsonSerializable(typeof(UInt128))]
[JsonSerializable(typeof(Half))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(DateOnly))]
[JsonSerializable(typeof(TimeOnly))]
[JsonSerializable(typeof(TimeSpan))]
[JsonSerializable(typeof(Uri))]
[JsonSerializable(typeof(Version))]
[JsonSerializable(typeof(byte[]))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class CollectionJsonContext : JsonSerializerContext
{
    internal static JsonCollectionInfoValues<TCollection> Sequence<TCollection, TItem>(JsonSerializerOptions options)
    {
        return new() { ElementInfo = Resolve<TItem>(options), NumberHandling = options.NumberHandling };
    }

    internal static JsonCollectionInfoValues<TDictionary> Dictionary<TDictionary, TKey, TValue>(
        JsonSerializerOptions options, Func<TDictionary>? create = null)
    {
        return new()
        {
            ObjectCreator = create,
            KeyInfo = Resolve<TKey>(options),
            ElementInfo = Resolve<TValue>(options),
            NumberHandling = options.NumberHandling
        };
    }

    private static JsonTypeInfo Resolve<T>(JsonSerializerOptions options)
    {
        return options.TryGetTypeInfo(typeof(T), out var info)
            ? info
            : ((IJsonTypeInfoResolver)Default).GetTypeInfo(typeof(T), options) ?? options.GetTypeInfo<T>();
    }
}

// The serializer caches the converter. Cache its collection contract too, once the options are fixed.
internal sealed class CollectionJsonInfo<T>(ConditionalWeakTable<JsonSerializerOptions, JsonTypeInfo<T>>.CreateValueCallback create)
{
    private readonly ConditionalWeakTable<JsonSerializerOptions, JsonTypeInfo<T>> _contracts = new();

    internal JsonTypeInfo<T> Get(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.IsReadOnly ? _contracts.GetValue(options, create) : create(options);
    }

    // A resolver's caller can change what it returns, so do not share the cached contract.
    internal JsonTypeInfo<T> Create(JsonSerializerOptions options)
    {
        return create(options);
    }
}

// Gives JsonTypeInfoResolverExtensions the contract that a converter hides from System.Text.Json.
internal interface ICollectionJsonConverter
{
    JsonTypeInfo CreateContentsInfo(JsonSerializerOptions options);
}
