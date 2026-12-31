// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A value with its own equality, which compares only the last digit, and a hash code that matches it.
/// </summary>
[EquatableValue(MaxSerializedCharLength = 11)]
public readonly partial struct Modulo : IEquatableValue<Modulo, int>
{
    public static bool IsValidValue(int value)
    {
        return true;
    }

    public bool Equals(Modulo other)
    {
        return _value % 10 == other._value % 10;
    }

    public override int GetHashCode()
    {
        return _value % 10;
    }
}
