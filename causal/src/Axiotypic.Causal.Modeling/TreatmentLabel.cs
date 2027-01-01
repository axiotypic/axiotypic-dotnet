// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;

namespace Axiotypic.Causal.Modeling;

/// <summary>Writes a treatment level in the same way for a comparison and a diagram.</summary>
internal static class TreatmentLabel
{
    /// <summary>Gives the level as invariant text. The text can contain any character, so escape it before drawing it.</summary>
    internal static string Format(SeriesValue value)
    {
        value = InterventionRows.Key(value);
        // The default date and time formats omit fractional seconds and can label both interventions alike.
        return value.DataType switch
        {
            SeriesDataType.DateTime => value.ToDateTime().ToString("O", CultureInfo.InvariantCulture),
            SeriesDataType.DateTimeOffset => value.ToDateTimeOffset().ToString("O", CultureInfo.InvariantCulture),
            SeriesDataType.NaDateTime => value.ToNaDateTime().Value.ToString("O", CultureInfo.InvariantCulture),
            SeriesDataType.NaDateTimeOffset => value.ToNaDateTimeOffset().Value.ToString("O", CultureInfo.InvariantCulture),
            _ => value.ToString()
        };
    }
}
