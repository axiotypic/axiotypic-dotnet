// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[DivisibleValue]
public readonly partial struct Percentage : IDivisibleValue<Percentage, float>
{
    public static int MaxSerializedCharLength => 15;

    public static int MaxSerializedByteLength => MaxSerializedCharLength;

    public static Percentage Zero { get; } = new(0);

    public static bool IsValidValue(float value)
    {
        return value is >= 0 and <= 100;
    }
}
