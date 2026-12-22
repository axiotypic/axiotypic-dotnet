// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs public test classes, and they derive from it.")]
public abstract class ValueTypeGenerationTests
{
    protected ValueTypeGenerationTests(ITestOutputHelper testOutput)
    {
        TestOutput = testOutput;
    }

    public ITestOutputHelper TestOutput { get; }

    public void AssertDiagnosticsCount(int expectedCount, ImmutableArray<Diagnostic> diagnostics)
    {
        if (diagnostics.Length != expectedCount)
        {
            TestOutput.WriteLine("Unexpected diagnostics:");

            foreach (var diagnostic in diagnostics)
            {
                TestOutput.WriteLine(diagnostic.ToString());
            }
        }

        Assert.Equal(expectedCount, diagnostics.Length);
    }

    public void WriteSyntax(SyntaxTree syntaxTree)
    {
        Assert.NotNull(syntaxTree);
        TestOutput.WriteLine("----------------------------------------------------------");
        TestOutput.WriteLine(syntaxTree.ToString());
        TestOutput.WriteLine("----------------------------------------------------------");
    }
}

