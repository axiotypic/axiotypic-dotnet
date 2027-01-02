// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A Unicode character that is read and written as UTF-8.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 2)]
public readonly partial struct Symbol : IComparableValue<Symbol, Rune>, IUtf8SpanSerializable<Symbol>
{
    public static int MaxSerializedByteLength => 4;

    public static bool IsValidValue(Rune value)
    {
        return true;
    }
}
