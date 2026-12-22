// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace Axiotypic.Language.Annotations;

internal static class AssertJson
{
    internal static JsonSerializerOptions UnicodeRangesAll { get; } =
        new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    internal static JsonSerializerOptions RelaxedJsonEscaping { get; } =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static void Roundtrip<T>(T value, JsonSerializerOptions? options = null)
    {
        var json = JsonSerializer.Serialize(value, options);
        Assert.Equivalent(value, JsonSerializer.Deserialize<T>(json, options), strict: true);
    }
}
