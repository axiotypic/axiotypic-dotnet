// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Globalization.Text.Json;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter"/> that serializes
/// <see cref="CountryCode"/> values as JSON strings.
/// </summary>
public class JsonStringCountryCodeConverter : SpanParsableCharWritingJsonConverter<CountryCode>
{
    /// <summary>
    /// Gets the default shared instance of the <see cref="JsonStringCountryCodeConverter"/>.
    /// </summary>
    public static readonly JsonStringCountryCodeConverter Default = new();

    /// <inheritdoc/>
    public override CountryCode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSpanSerializableValueConverter<CountryCode, AsciiChar2>.Default.Read(ref reader, typeToConvert, options);
    }

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(CountryCode value)
    {
        return CountryCode.Length;
    }
}
