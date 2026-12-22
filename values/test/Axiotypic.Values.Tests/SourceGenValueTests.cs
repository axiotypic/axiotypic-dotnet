// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

// Smoke test for the value-type source generator.

public class SourceGenValueTests
{
    [Theory]
    [MemberData(nameof(ValidValues))]
    public void Can_create_value(int value)
    {
        var v = (Int32ValueType)value;
        Assert.Equal(value, (int)v);
    }

    public static TheoryData<int> ValidValues
    {
        get
        {
            var result = new TheoryData<int>();
            Enumerable.Range(0, 100).ToList().ForEach(i => result.Add(i));
            return result;
        }
    }
}

[EquatableValue]
internal readonly partial struct Int32ValueType : IEquatableValue<Int32ValueType, int>
{
    public static int MaxSerializedCharLength => 128;

    public static bool IsValidValue(int value)
    {
        return value is >= 0 and <= 100;
    }
}

