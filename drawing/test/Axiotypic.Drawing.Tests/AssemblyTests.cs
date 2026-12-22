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
}
