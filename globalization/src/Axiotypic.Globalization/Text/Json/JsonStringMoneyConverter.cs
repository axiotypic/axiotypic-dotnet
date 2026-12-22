// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Globalization.Text.Json;

/// <summary>
/// JSON converter that reads and writes <see cref="Money"/> values as strings using the invariant culture.
/// </summary>
public sealed class JsonStringMoneyConverter : SpanParsableCharWritingJsonConverter<Money>
{
    /// <summary>The shared default instance.</summary>
    public static readonly JsonStringMoneyConverter Default = new();

    /// <inheritdoc/>
    protected override IFormatProvider FormatProvider => CultureInfo.InvariantCulture;

    /// <inheritdoc/>
    protected override string FormatString => "G";

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(Money value)
    {
        if (value.IsDefault)
        {
            return 0;
        }

        if (value.CurrencyCode == default)
        {
            throw new JsonException("Cannot serialize a non-zero Money value with an uninitialized CurrencyCode.");
        }

        return Money.MaxLengthAsString;
    }

    /// <inheritdoc/>
    protected override bool TryParse(ReadOnlySpan<char> data, out Money value)
    {
        if (data.IsEmpty)
        {
            value = default;
            return true;
        }

        return base.TryParse(data, out value);
    }
}
