// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Reports.Tests;

// The README tells code in another Axiotypic namespace to put this line here. At the top of the file, `Plot` would mean
// the namespace, and this file would not compile.
using Axiotypic.Plot;

public class NamespaceTests
{
    [Fact]
    public void PlotMeansTheClassInAnotherAxiotypicNamespace()
    {
        Assert.Single(Plot.Points([1], [2]).Layers);
    }
}
