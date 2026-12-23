// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives.Text.Json.Serialization;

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
    protected override int MaxCharCountToRead => CountryCode.Length;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(CountryCode value)
    {
        return CountryCode.Length;
    }
}
