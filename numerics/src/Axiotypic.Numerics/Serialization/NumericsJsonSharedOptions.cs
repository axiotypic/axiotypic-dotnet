// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Pre-configured <see cref="JsonSerializerOptions"/> sets for Numerics JSON
/// serialization. Two flavours: a reflection-based one that uses runtime
/// converters, and a source-generated one (<see cref="SourceGenerated"/>) that
/// is AOT-safe.
/// </summary>
/// <remarks>
/// Both use snake-case property and dictionary-key names, relaxed escaping and named
/// floating-point literals, with the Numerics converters. They carry no converters for
/// other libraries' types: add those to a copy of the options.
/// </remarks>
public static class NumericsJsonSharedOptions
{
    private static readonly Lazy<JsonSerializerOptions> s_reflected = new(Create);

    private static readonly Lazy<JsonSerializerOptions> s_sourceGenerated = new(() =>
    {
        var options = Create();
        options.TypeInfoResolverChain.Add(NumericsJsonSerializationContext.Default);
        options.MakeReadOnly();
        return options;
    });

    /// <summary>
    /// Reflection-based options. Not AOT-safe. They are shared: to add a converter, add it to a copy,
    /// such as <c>new JsonSerializerOptions(NumericsJsonSharedOptions.Reflected)</c>.
    /// </summary>
    public static JsonSerializerOptions Reflected => s_reflected.Value;

    /// <summary>Source-generated options. AOT-safe; the recommended default for production code.</summary>
    public static JsonSerializerOptions SourceGenerated => s_sourceGenerated.Value;

    /// <summary>Alias for <see cref="SourceGenerated"/>.</summary>
    public static JsonSerializerOptions Default => SourceGenerated;

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };

        options.AddDefaultNumericsJsonConverters();

        return options;
    }
}
