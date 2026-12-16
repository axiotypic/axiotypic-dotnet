// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[EquatableValue]
public readonly partial struct NominalByteValue : IEquatableValue<NominalByteValue, byte>
{
    public static int MaxSerializedCharLength => 1;

    public static int MaxSerializedByteLength => MaxSerializedCharLength;

    public static readonly NominalByteValue Value1;
    public static readonly NominalByteValue Value2 = new(1);

    public static IEnumerable<NominalByteValue> ValidValues { get; } = [Value1, Value2];

    public static bool IsValidValue(byte value)
    {
        return value <= 1;
    }
}
