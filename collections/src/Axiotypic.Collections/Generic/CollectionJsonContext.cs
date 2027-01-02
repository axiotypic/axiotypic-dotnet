// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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
[JsonSerializable(typeof(BFloat16))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(Decimal32))]
[JsonSerializable(typeof(Decimal64))]
[JsonSerializable(typeof(Decimal128))]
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
        JsonSerializerOptions options, Func<TDictionary>? create = null, Func<JsonTypeInfo, JsonTypeInfo>? convertKey = null)
    {
        var key = Resolve<TKey>(options);
        return new()
        {
            ObjectCreator = create,
            KeyInfo = convertKey is null ? key : convertKey(key),
            ElementInfo = Resolve<TValue>(options),
            NumberHandling = options.NumberHandling
        };
    }

    /// <summary>
    /// Describes a dictionary whose comparer can treat keys as equal that <see cref="Dictionary{TKey, TValue}"/> does not.
    /// </summary>
    /// <param name="options">The options that resolve the key and value types.</param>
    /// <param name="create">Creates an empty dictionary with the comparer.</param>
    /// <param name="convert">Creates the result from the entries.</param>
    /// <param name="hasChosenComparer">
    /// Whether the caller chose the comparer. This then returns null if the serializer could merge or reorder keys before
    /// the comparer sees them.
    /// </param>
    internal static JsonTypeInfo? MergedDictionary<TDictionary, TKey, TValue, TEntries>(
        JsonSerializerOptions options, Func<TEntries> create, Func<TEntries, TDictionary> convert, bool hasChosenComparer)
        where TDictionary : IReadOnlyDictionary<TKey, TValue>
        where TKey : notnull
        where TEntries : IDictionary<TKey, TValue>
    {
        var contents = Dictionary<TDictionary, TKey, TValue>(
            options, convertKey: key => ArrivalNameConverter.Wrap(key, keepInstances: hasChosenComparer));

        // A caller's converter can leave the names as they are, so remove marks only if this contract adds them.
        var marks = contents.KeyInfo?.Converter as ArrivalNameConverter;
        return hasChosenComparer && marks is null
            ? null
            : JsonMetadataServices.CreateImmutableDictionaryInfo<TDictionary, TKey, TValue>(
                options, contents,
                items =>
                {
                    // As in the converters, distinct JSON names that compare equal keep the last value or count as duplicates.
                    var entries = create();
                    foreach (var (arrival, value) in items)
                    {
                        var key = marks is null ? arrival : (TKey)(object)marks.Remove((string)(object)arrival, options);
                        if (!entries.TryAdd(key, value))
                        {
                            entries[key] = options.AllowDuplicateProperties
                                ? value
                                : throw new JsonException("Duplicate properties not allowed during deserialization.");
                        }
                    }

                    return convert(entries);
                });
    }

    internal static JsonTypeInfo? ResolveBuiltIn(Type type, JsonSerializerOptions options)
    {
        return ((IJsonTypeInfoResolver)Default).GetTypeInfo(type, options);
    }

    private static JsonTypeInfo Resolve<T>(JsonSerializerOptions options)
    {
        return options.TryGetTypeInfo(typeof(T), out var info)
            ? info
            : ResolveBuiltIn(typeof(T), options)
                ?? ResolveNullable<T>(options)
                ?? options.GetTypeInfo<T>();
    }

    // A [JsonSerializable] entry for each nullable type would not work. The metadata that it generates looks for the
    // underlying type in the caller's options, which may not have it. The compiler keeps only the branch for T, so a
    // Native AOT program does not pay for the others.
    private static JsonTypeInfo? ResolveNullable<T>(JsonSerializerOptions options)
    {
        return typeof(T) == typeof(bool?) ? CreateNullable<bool>(options)
            : typeof(T) == typeof(char?) ? CreateNullable<char>(options)
            : typeof(T) == typeof(byte?) ? CreateNullable<byte>(options)
            : typeof(T) == typeof(sbyte?) ? CreateNullable<sbyte>(options)
            : typeof(T) == typeof(short?) ? CreateNullable<short>(options)
            : typeof(T) == typeof(ushort?) ? CreateNullable<ushort>(options)
            : typeof(T) == typeof(int?) ? CreateNullable<int>(options)
            : typeof(T) == typeof(uint?) ? CreateNullable<uint>(options)
            : typeof(T) == typeof(long?) ? CreateNullable<long>(options)
            : typeof(T) == typeof(ulong?) ? CreateNullable<ulong>(options)
            : typeof(T) == typeof(Int128?) ? CreateNullable<Int128>(options)
            : typeof(T) == typeof(UInt128?) ? CreateNullable<UInt128>(options)
            : typeof(T) == typeof(Half?) ? CreateNullable<Half>(options)
            : typeof(T) == typeof(BFloat16?) ? CreateNullable<BFloat16>(options)
            : typeof(T) == typeof(float?) ? CreateNullable<float>(options)
            : typeof(T) == typeof(double?) ? CreateNullable<double>(options)
            : typeof(T) == typeof(decimal?) ? CreateNullable<decimal>(options)
            : typeof(T) == typeof(Decimal32?) ? CreateNullable<Decimal32>(options)
            : typeof(T) == typeof(Decimal64?) ? CreateNullable<Decimal64>(options)
            : typeof(T) == typeof(Decimal128?) ? CreateNullable<Decimal128>(options)
            : typeof(T) == typeof(Guid?) ? CreateNullable<Guid>(options)
            : typeof(T) == typeof(DateTime?) ? CreateNullable<DateTime>(options)
            : typeof(T) == typeof(DateTimeOffset?) ? CreateNullable<DateTimeOffset>(options)
            : typeof(T) == typeof(DateOnly?) ? CreateNullable<DateOnly>(options)
            : typeof(T) == typeof(TimeOnly?) ? CreateNullable<TimeOnly>(options)
            : typeof(T) == typeof(TimeSpan?) ? CreateNullable<TimeSpan>(options)
            : typeof(T) == typeof(JsonElement?) ? CreateNullable<JsonElement>(options)
            : null;
    }

    private static JsonTypeInfo<T?> CreateNullable<T>(JsonSerializerOptions options) where T : struct
    {
        // The source generator supplies this method. It finds a converter that the caller added for T? itself.
        if (TryGetTypeInfoForRuntimeCustomConverter<T?>(options, out var custom))
        {
            return custom;
        }

        // A JSON schema can name the type only with the serializer's own converter, which looks for T in the options.
        return JsonMetadataServices.CreateValueInfo<T?>(
            options,
            options.TryGetTypeInfo(typeof(T), out var info)
                ? JsonMetadataServices.GetNullableConverter((JsonTypeInfo<T>)info)
                : new NullableConverter<T>((JsonTypeInfo<T>)ResolveBuiltIn(typeof(T), options)!));
    }

    // The serializer reads and writes null without calling this converter.
    private sealed class NullableConverter<T>(JsonTypeInfo<T> info) : JsonConverter<T?> where T : struct
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            try
            {
                return JsonSerializer.Deserialize(ref reader, info);
            }
            catch (JsonException exception)
            {
                // This path starts at the item. The serializer gives a new exception the item's place in the collection.
                throw new JsonException(null, exception);
            }
        }

        public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
        {
            JsonSerializer.Serialize(writer, value.GetValueOrDefault(), info);
        }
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
    // Returns null if only the converter itself can read the collection correctly.
    JsonTypeInfo? CreateContentsInfo(JsonSerializerOptions options);
}
