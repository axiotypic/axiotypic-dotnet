// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// Bounds for reading a JSON string whose decoded length is limited, when only its escaped wire
/// form has been measured.
/// </summary>
/// <remarks>
/// A reader's value span contains the escaped UTF-8 representation. Its byte length depends on
/// the writer's encoder and can exceed the decoded value's length. Apply the value type's limit
/// after decoding; use the ratio below only to reject values that cannot fit.
/// </remarks>
internal static class JsonEscapedValue
{
    /// <summary>
    /// The maximum ratio of escaped UTF-8 bytes to decoded UTF-8 bytes or UTF-16 code units.
    /// For example, <c>\u0041</c> uses six escaped bytes for one decoded byte or code unit.
    /// </summary>
    public const int MaxDecodeRatio = 6;

    /// <summary>
    /// Returns <see langword="true"/> when a JSON string that occupies
    /// <paramref name="escapedLength"/> bytes on the wire cannot decode to
    /// <paramref name="maxDecodedLength"/> decoded bytes or code units, even with the maximum
    /// reduction allowed by JSON escaping.
    /// </summary>
    public static bool CannotFit(int escapedLength, int maxDecodedLength)
    {
        return escapedLength > (long)maxDecodedLength * MaxDecodeRatio;
    }
}
