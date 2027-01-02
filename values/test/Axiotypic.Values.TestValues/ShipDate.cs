// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A date in the year 2000 or later.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 10)]
public readonly partial struct ShipDate : IComparableValue<ShipDate, DateOnly>
{
    public static bool IsValidValue(DateOnly value)
    {
        return value.Year >= 2000;
    }
}
