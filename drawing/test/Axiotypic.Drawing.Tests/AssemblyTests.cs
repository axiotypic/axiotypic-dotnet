// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Drawing.Tests;

public class AssemblyTests
{
    [Fact]
    public void LibraryReferencesNoOtherAxiotypicLibrary()
    {
        var library = Assembly.Load("Axiotypic.Drawing");

        Assert.DoesNotContain(
            library.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("Axiotypic.", StringComparison.Ordinal));
    }

    [Fact]
    public void RasterReferencesOnlyDrawingAmongAxiotypicLibraries()
    {
        var library = Assembly.Load("Axiotypic.Drawing.Raster");

        Assert.Equal(
            ["Axiotypic.Drawing"],
            library.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => name.StartsWith("Axiotypic.", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheTextBridgeReferencesOnlyDrawingAndTypography()
    {
        var library = Assembly.Load("Axiotypic.Drawing.Text");

        Assert.Equal(
            ["Axiotypic.Drawing", "Axiotypic.Typography"],
            library.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => name.StartsWith("Axiotypic.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal));
    }
}
