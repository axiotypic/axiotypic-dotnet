// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Axiotypic.Values;

/// <summary>
/// Serializer options with the two encoders the JSON converters are tested against.
/// </summary>
internal static class TestJsonOptions
{
    public static readonly JsonSerializerOptions UnicodeRangesAll = Create(JavaScriptEncoder.Create(UnicodeRanges.All));

    public static readonly JsonSerializerOptions RelaxedJsonEscaping = Create(JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

    private static JsonSerializerOptions Create(JavaScriptEncoder encoder)
    {
        return new()
        {
            Encoder = encoder,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };
    }
}
