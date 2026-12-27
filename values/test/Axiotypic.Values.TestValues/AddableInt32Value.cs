// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[AddableValue]
public readonly partial struct AddableInt32Value : IAddableValue<AddableInt32Value, int>, INegatableValue<AddableInt32Value>
{
    public static int MaxSerializedCharLength => 128;

    public static int MaxSerializedByteLength => 128;

    public static bool IsValidValue(int value)
    {
        return true;
    }
}
