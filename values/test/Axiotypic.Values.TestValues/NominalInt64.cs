// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[EquatableValue]
public readonly partial struct NominalInt64 : IEquatableValue<NominalInt64, long>
{
    public static int MaxSerializedCharLength => 1;

    public static int MaxSerializedByteLength => MaxSerializedCharLength;

    public static IEnumerable<NominalInt64> ValueSet => [default];

    public static bool IsValidValue(long value)
    {
        return value == 0;
    }
}
