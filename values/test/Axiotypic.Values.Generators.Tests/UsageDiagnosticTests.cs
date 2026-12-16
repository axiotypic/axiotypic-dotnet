// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Tests;

public sealed class UsageDiagnosticTests
{
    [Theory]
    [InlineData("[EquatableValue, ComparableValue]", "AXVG0001")]
    [InlineData("[EquatableValue]", "AXVG0002")]
    public void InvalidUsageReportsActionableDiagnostic(string attributes, string id)
    {
        var compilation = CompilationHelper.CreateCompilation(
            "using Axiotypic.Values; " + attributes + " public readonly partial struct Invalid {}");
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.Single(result.NewCompilation.SyntaxTrees);
    }
}
