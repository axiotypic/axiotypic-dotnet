// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A time span of any length.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 26)]
public readonly partial struct Delay : IComparableValue<Delay, TimeSpan>
{
    public static bool IsValidValue(TimeSpan value)
    {
        return true;
    }
}
