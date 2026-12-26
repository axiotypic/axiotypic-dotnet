// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Text.Json.Serialization;

// The common types that NaValueJsonConverter<T> needs where the caller's own context lacks them. A floating-point value
// that is not finite is written as "NaN", "Infinity" or "-Infinity".
[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(char))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTime64))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(Half))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(sbyte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(ushort))]
internal sealed partial class CoreJsonContext : JsonSerializerContext
{
    private static readonly ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> s_fallbacks = new();

    internal static JsonSerializerOptions GetFallback(JsonSerializerOptions options)
    {
        // Direct converter calls can use options that the caller will change before the next call.
        return options.IsReadOnly ? s_fallbacks.GetValue(options, CreateFallback) : CreateFallback(options);
    }

    private static JsonSerializerOptions CreateFallback(JsonSerializerOptions source)
    {
        var fallback = new JsonSerializerOptions(source)
        {
            TypeInfoResolver = JsonTypeInfoResolver.Combine(source.TypeInfoResolver, Default),
            NumberHandling = source.NumberHandling | JsonNumberHandling.AllowNamedFloatingPointLiterals
        };
        fallback.MakeReadOnly();
        return fallback;
    }
}
