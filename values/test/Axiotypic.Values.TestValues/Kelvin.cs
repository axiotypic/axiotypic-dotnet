// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

[DivisibleValue]
public readonly partial struct Kelvin : IDivisibleValue<Kelvin, double>
{
    public static int MaxSerializedCharLength => 24;

    public static int MaxSerializedByteLength => MaxSerializedCharLength;

    public static readonly Kelvin Zero;

    static Kelvin IDivisibleValue<Kelvin, double>.Zero => Zero;

    public static bool IsValidValue(double value)
    {
        return value is >= 0 and <= 100;
    }
}
