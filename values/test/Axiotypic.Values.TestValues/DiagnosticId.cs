// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A value that rejects its default but can still write it as diagnostic text.
/// </summary>
[EquatableValue(RejectDefault = true, TryFormatDefault = true, MaxSerializedCharLength = 15, Json = ValueJson.Number)]
public readonly partial struct DiagnosticId : IEquatableValue<DiagnosticId, int>
{
    public static bool IsValidValue(int value)
    {
        return value > 0;
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (TryGetValue(out var value))
        {
            return value.TryFormat(destination, out charsWritten, format, provider);
        }

        const string text = "<uninitialized>";
        var success = text.TryCopyTo(destination);
        charsWritten = success ? text.Length : 0;
        return success;
    }
}
