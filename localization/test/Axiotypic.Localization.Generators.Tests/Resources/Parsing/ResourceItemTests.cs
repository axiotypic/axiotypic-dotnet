// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using Axiotypic.Localization.Generators.Resources.Parsing;

namespace Axiotypic.Localization.Generators.Tests.Resources.Parsing;

public sealed class ResourceItemTests
{
    [Fact]
    public void Create_PopulatesProperties()
    {
        var holes = new ReadOnlyCollection<Hole>(
        [
            new Hole { Index = 0, Length = 3, Name = "arg0", Type = null },
        ]);

        var item = ResourceItem.Create("Greeting", holes, formatLength: 12);

        Assert.Equal("Greeting", item.Key);
        Assert.Same(holes, item.Holes);
        Assert.Equal(12, item.FormatLength);
    }

    [Fact]
    public void Equals_KeyMatch_True()
    {
        var a = ResourceItem.Create("Same", new ReadOnlyCollection<Hole>([]), 0);
        var b = ResourceItem.Create("Same", new ReadOnlyCollection<Hole>(
        [
            new Hole { Index = 0, Length = 3, Name = "ignored", Type = null },
        ]), formatLength: 5);

        Assert.True(a.Equals(b));
    }

    [Fact]
    public void Equals_DifferentKey_False()
    {
        var a = ResourceItem.Create("A", new ReadOnlyCollection<Hole>([]), 0);
        var b = ResourceItem.Create("B", new ReadOnlyCollection<Hole>([]), 0);

        Assert.False(a.Equals(b));
    }

    [Fact]
    public void Equals_NullOther_False()
    {
        var a = ResourceItem.Create("A", new ReadOnlyCollection<Hole>([]), 0);
#pragma warning disable CA1508 // explicitly testing the null-arg branch on Equals
        Assert.False(a.Equals(null));
#pragma warning restore CA1508
    }

    [Fact]
    public void GetHashCode_KeyedOnKey()
    {
        var a = ResourceItem.Create("Same", new ReadOnlyCollection<Hole>([]), 0);
        var b = ResourceItem.Create("Same", new ReadOnlyCollection<Hole>([]), 99);

        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }
}
