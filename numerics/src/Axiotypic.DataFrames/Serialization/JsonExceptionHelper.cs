// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

internal static class JsonExceptionHelper
{
    public static void ThrowIfLengthExceedsSerializationLimit(int length)
    {
        if (length > SeriesJsonConstants.MaximumSerializedLength)
        {
            throw new JsonException($"Length exceeds maximum serialization limit of {SeriesJsonConstants.MaximumSerializedLength}");
        }
    }

    /// <summary>
    /// The exception for a 128-bit integer in JSON. A series can hold them, but a JSON number of that
    /// width is not read back faithfully by most clients, so the format does not carry them.
    /// </summary>
    public static NotSupportedException WideIntegerNotSupported()
    {
        return new NotSupportedException(
            "128-bit integers are not supported in JSON. Convert the values to a narrower type first.");
    }

    /// <summary>
    /// The exception for a null in a string series or its categories. The reader rejects one, so writing
    /// it would not round-trip.
    /// </summary>
    public static JsonException NullString()
    {
        return new JsonException("A string series or its categories cannot hold null. Use NaValue<string> for missing values.");
    }

    public static void ThrowIfWideInteger(SeriesDataType dataType)
    {
        if (dataType is SeriesDataType.Int128
            or SeriesDataType.UInt128
            or SeriesDataType.NaInt128
            or SeriesDataType.NaUInt128)
        {
            throw WideIntegerNotSupported();
        }
    }
}
