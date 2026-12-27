// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class BinsTests
{
    [Fact]
    public void MissingIntegerEdgesAreInvalidArguments()
    {
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges<NaInt<int>>([NaInt<int>.Na, 1]));
    }

    [Fact]
    public void MissingFloatingPointEdgesAreInvalidArguments()
    {
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges<NaFloat<double>>([new(0), NaFloat<double>.Na]));
    }
}
