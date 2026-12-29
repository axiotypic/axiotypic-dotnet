// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public class CoverageDataValueLabelTests
{
    [Fact]
    public void Create_ReturnsThePair()
    {
        var label = ValueLabel.Create(7, "seven");

        Assert.Equal(7, label.Value);
        Assert.Equal("seven", label.Label);
        Assert.Equal(new ValueLabel<int>(7, "seven"), label);
    }

    [Fact]
    public void Deconstruct_ReturnsValueThenLabel()
    {
        var (value, label) = new ValueLabel<string>("k", "key");

        Assert.Equal("k", value);
        Assert.Equal("key", label);
    }

    [Fact]
    public void TupleConversions_RoundTrip()
    {
        ValueLabel<int> fromTuple = (3, "three");
        (int value, string label) toTuple = fromTuple;

        Assert.Equal(new ValueLabel<int>(3, "three"), fromTuple);
        Assert.Equal(3, toTuple.value);
        Assert.Equal("three", toTuple.label);
    }

    [Fact]
    public void NonGenericValue_BoxesTheValue()
    {
        IValueLabel label = new ValueLabel<int>(3, "three");

        Assert.Equal(3, Assert.IsType<int>(label.Value));
        Assert.Equal("three", label.Label);
    }

    [Fact]
    public void Default_HasDefaultValueAndNullLabel()
    {
        ValueLabel<int> label = default;

        Assert.Equal(0, label.Value);
        Assert.Null(label.Label);
    }
}
