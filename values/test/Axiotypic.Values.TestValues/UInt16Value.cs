// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[AddableValue(Json = ValueJson.Number)]
public readonly partial struct UInt16Value : IAddableValue<UInt16Value, ushort>
{
    public static int MaxSerializedCharLength => 5;

    public static int MaxSerializedByteLength => 5;

    public static bool IsValidValue(ushort value)
    {
        return true;
    }
}
