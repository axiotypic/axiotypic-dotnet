// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Pre-configured <see cref="JsonSerializerOptions"/> sets for data frame JSON
/// serialization. Two flavors: a reflection-based one that uses runtime
/// converters, and a source-generated one (<see cref="SourceGenerated"/>) that
/// is AOT-safe.
/// </summary>
/// <remarks>
/// Both use snake-case property and dictionary-key names, relaxed escaping and named
/// floating-point literals, with the converters for data points. They carry no converters for
/// other libraries' types: add those to a copy of the options.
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
    /// Reflection-based options. Not AOT-safe. They are shared and read-only: to add a converter, add it to a copy,
    /// such as <c>new JsonSerializerOptions(DataFrameJsonSharedOptions.Reflected)</c>.
    /// </summary>
    public static JsonSerializerOptions Reflected => s_reflected.Value;

    /// <summary>Source-generated options. AOT-safe; the recommended default for production code.</summary>
    public static JsonSerializerOptions SourceGenerated => s_sourceGenerated.Value;

    /// <summary>Alias for <see cref="SourceGenerated"/>.</summary>
    public static JsonSerializerOptions Default => SourceGenerated;

    private static JsonSerializerOptions CreateReflected()
    {
        var options = Create();

        // Without reflection, as in a trimmed application, there is no resolver to make these options read-only
        // with. A copy can add one.
        if (JsonSerializer.IsReflectionEnabledByDefault)
        {
            MakeReadOnlyWithReflection(options);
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
