// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Shared, read-only JSON options for data frames. <see cref="SourceGenerated"/> supports Native AOT.
/// </summary>
/// <remarks>
/// Both use snake-case property and dictionary-key names, relaxed escaping and named
/// floating-point literals and include converters for data points. To add a converter, make a copy.
/// </remarks>
public static class DataFrameJsonSharedOptions
{
    private static readonly Lazy<JsonSerializerOptions> s_reflected = new(CreateReflected);

    private static readonly Lazy<JsonSerializerOptions> s_sourceGenerated = new(() =>
    {
        var options = Create();
        options.TypeInfoResolverChain.Add(DataFrameJsonSerializationContext.Default);
        options.MakeReadOnly();
        return options;
    });

    /// <summary>
    /// Uses the default serializer's type resolver. When reflection is disabled, use <see cref="SourceGenerated"/>
    /// or add a resolver to <c>new JsonSerializerOptions(DataFrameJsonSharedOptions.Reflected)</c>.
    /// </summary>
    public static JsonSerializerOptions Reflected => s_reflected.Value;

    /// <summary>Uses the types in <see cref="DataFrameJsonSerializationContext"/>.</summary>
    public static JsonSerializerOptions SourceGenerated => s_sourceGenerated.Value;

    /// <summary>Alias for <see cref="SourceGenerated"/>.</summary>
    public static JsonSerializerOptions Default => SourceGenerated;

    private static JsonSerializerOptions CreateReflected()
    {
        var options = Create();

        if (JsonSerializer.IsReflectionEnabledByDefault)
        {
            MakeReadOnlyWithReflection(options);
        }
        else
        {
            // MakeReadOnly needs a resolver. An empty one keeps reflection off and lets a copy add its own.
            options.TypeInfoResolver = JsonTypeInfoResolver.Combine();
            options.MakeReadOnly();
        }

        return options;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only when reflection is enabled.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Runs only when reflection is enabled.")]
    private static void MakeReadOnlyWithReflection(JsonSerializerOptions options)
    {
        options.MakeReadOnly(populateMissingResolver: true);
    }

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };

        options.AddDefaultDataFrameJsonConverters();

        return options;
    }
}
