// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Plot.Tests;

public class AssemblyTests
{
    [Fact]
    public void LibraryNeedsNoFSharpRuntime()
    {
        var library = Assembly.Load("Axiotypic.Plot");

        Assert.DoesNotContain(library.GetReferencedAssemblies(), reference => reference.Name == "FSharp.Core");
    }
}
