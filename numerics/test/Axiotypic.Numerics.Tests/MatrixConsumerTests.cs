// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Numerics;

public sealed class MatrixConsumerTests
{
    // Before C# 13, the compiler also counts extension methods when it infers the type of a method group. An extension
    // called Add would break these declarations there, but not in the version that this repository uses.
    [Theory]
    [InlineData(LanguageVersion.CSharp10)]
    [InlineData(LanguageVersion.CSharp12)]
    [Trait("Tier", "Slow")]
    public void MethodGroupsCompileInEarlierVersionsOfCSharp(LanguageVersion version)
    {
        const string Source = """
            using Axiotypic.Numerics.LinearAlgebra;
            static class Consumer
            {
                public static void Use(NumericMatrix<int> writable, ReadOnlyNumericMatrix<int> readOnly)
                {
                    var add = writable.Add;
                    var addToReadOnly = readOnly.Add;
                    var addElementwise = writable.AddElementwise;
                    var multiplyElementwise = readOnly.MultiplyElementwise;
                    _ = add(writable);
                    _ = addToReadOnly(writable);
                    _ = addElementwise(readOnly);
                    _ = multiplyElementwise(readOnly);
                }
            }
            """;
        var token = TestContext.Current.CancellationToken;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var tree = CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(version), cancellationToken: token);
        var compilation = CSharpCompilation.Create("Consumer", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(token)
            .Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error));
    }
}
