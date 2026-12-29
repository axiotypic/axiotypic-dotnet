// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Globalization.Text.Json;

/// <summary>
/// Reads and writes a <see cref="CountryCode"/> as a JSON string or property name.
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
