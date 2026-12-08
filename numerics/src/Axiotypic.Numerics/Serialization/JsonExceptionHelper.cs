// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

internal static class JsonExceptionHelper
{
    public static void ThrowIfLengthExceedsSerializationLimit(int length)
    {
        if (length > SeriesJsonConstants.MaximumSerializedLength)
        {
            throw new JsonException($"Series length exceeds maximum serialization limit of {SeriesJsonConstants.MaximumSerializedLength}");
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
