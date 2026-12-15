// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Tests;

public class ValueAttributeTests
{
    [Fact]
    public void Default_ImplicitDowncast_True()
    {
        var attr = new TestValueAttribute();
        Assert.True(attr.ImplicitDowncast);
    }

    [Fact]
    public void Default_MaxSerializedCharLength_IsZero()
    {
        var attr = new TestValueAttribute();
        Assert.Equal(0, attr.MaxSerializedCharLength);
    }

    [Fact]
    public void ImplicitDowncast_CanBeOverridden()
    {
        var attr = new TestValueAttribute { ImplicitDowncast = false };
        Assert.False(attr.ImplicitDowncast);
    }

    [Fact]
    public void MaxSerializedCharLength_CanBeSet()
    {
        var attr = new TestValueAttribute { MaxSerializedCharLength = 64 };
        Assert.Equal(64, attr.MaxSerializedCharLength);
    }

    [Fact]
    public void EquatableValueAttribute_DerivesFromValueAttribute()
    {
        _ = Assert.IsAssignableFrom<ValueAttribute>(new EquatableValueAttribute());
    }

    [Fact]
    public void ComparableValueAttribute_DerivesFromValueAttribute()
    {
        _ = Assert.IsAssignableFrom<ValueAttribute>(new ComparableValueAttribute());
    }

    [Fact]
    public void AddableValueAttribute_DerivesFromValueAttribute()
    {
        _ = Assert.IsAssignableFrom<ValueAttribute>(new AddableValueAttribute());
    }

    [Fact]
    public void DivisibleValueAttribute_DerivesFromValueAttribute()
    {
        _ = Assert.IsAssignableFrom<ValueAttribute>(new DivisibleValueAttribute());
    }

    private sealed class TestValueAttribute : ValueAttribute
    {
    }
}
