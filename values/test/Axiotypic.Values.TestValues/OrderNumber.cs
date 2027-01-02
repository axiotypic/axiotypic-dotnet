// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// An identifier that wraps a <see cref="Guid"/>.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 36)]
public readonly partial struct OrderNumber : IComparableValue<OrderNumber, Guid>
{
    public static bool IsValidValue(Guid value)
    {
        return value != Guid.Empty;
    }
}
