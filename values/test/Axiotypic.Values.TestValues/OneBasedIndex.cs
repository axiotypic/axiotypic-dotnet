// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A value whose default, zero, is not valid. It opts in to the default guard and to a
/// generated JSON converter.
/// </summary>
[EquatableValue(RejectDefault = true, Json = ValueJson.Number)]
public readonly partial struct OneBasedIndex : IEquatableValue<OneBasedIndex, int>
{
    public static int MaxSerializedCharLength => 11;

    public static int MaxSerializedByteLength => 11;

    public static bool IsValidValue(int value)
    {
        return value >= 1;
    }
}
