// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[EquatableValue(Json = ValueJson.Number)]
public readonly partial struct BinaryInt32Value : IEquatableValue<BinaryInt32Value, int>
{
    public static int MaxSerializedCharLength => 1;

    public static int MaxSerializedByteLength => MaxSerializedCharLength;

    public static readonly BinaryInt32Value False = new(0);

    public static readonly BinaryInt32Value True = new(1);

    public static IEnumerable<BinaryInt32Value> ValidValues { get; } = [False, True];

    public static bool IsValidValue(int value)
    {
        return value is 0 or 1;
    }
}
