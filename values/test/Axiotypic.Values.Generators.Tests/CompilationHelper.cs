// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Reflection;
using Axiotypic.Values.Primitives;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Values.Generators.Tests;

internal static class CompilationHelper
{
    private static readonly CSharpParseOptions s_parseOptions = new(kind: SourceCodeKind.Regular, documentationMode: DocumentationMode.Parse);

    private static readonly Assembly s_systemRuntimeAssembly = Assembly.Load("System.Runtime");

    public static Compilation CreateCompilation(

        string source,
        IEnumerable<MetadataReference>? additionalReferences = null,
        string assemblyName = "TestAssembly")
    {
        var references = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(s_systemRuntimeAssembly.Location),

            MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location),

            // System.ObjectModel
            MetadataReference.CreateFromFile(typeof(TypeConverterAttribute).GetTypeInfo().Assembly.Location),

            // Axiotypic.Values.Primitives
            MetadataReference.CreateFromFile(typeof(AsciiString).Assembly.Location),

            // Axiotypic.Values.Abstractions
            MetadataReference.CreateFromFile(typeof(DivisibleValueAttribute).GetTypeInfo().Assembly.Location),

            // Axiotypic.Values
            MetadataReference.CreateFromFile(typeof(ValueFormatter).GetTypeInfo().Assembly.Location),
        };

        if (additionalReferences is not null)
        {
            foreach (var r in additionalReferences)
            {
                references.Add(r);
            }
        }

        var options = new CSharpCompilationOptions(
            outputKind: OutputKind.DynamicallyLinkedLibrary,
            allowUnsafe: true);

        return CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(source)],
            [.. references],
            options: options);
    }

    public static CSharpGeneratorDriver CreateValuesSourceGeneratorDriver(ValueTypesGenerator? generator = null)
    {
        generator ??= new();

        return CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            parseOptions: s_parseOptions,
            driverOptions: new(
                disabledOutputs: IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true)
            );
    }

    public static SourceGenerationResult RunValuesSourceGenerator(Compilation compilation)
    {
        var driver = CreateValuesSourceGeneratorDriver();

        _ = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outCompilation, out var diagnostics);

        return new()
        {
            NewCompilation = outCompilation,
            Diagnostics = diagnostics,
        };
    }

    /// <summary>
    /// Runs the value generator and the EF Core value converter generator together, as a project
    /// that references the generator package does.
    /// </summary>
    public static SourceGenerationResult RunAllSourceGenerators(Compilation compilation)
    {
        var driver = CSharpGeneratorDriver.Create(
            generators: [new ValueTypesGenerator().AsSourceGenerator(), new EfCoreValueConverterGenerator().AsSourceGenerator()],
            parseOptions: s_parseOptions,
            driverOptions: new(disabledOutputs: IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        _ = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outCompilation, out var diagnostics);

        return new()
        {
            NewCompilation = outCompilation,
            Diagnostics = diagnostics,
        };
    }

    /// <summary>
    /// Gets the errors and warnings of a project that sets <c>GenerateDocumentationFile</c>, except those for the test
    /// types that have no documentation.
    /// </summary>
    public static IEnumerable<Diagnostic> GetDiagnosticsWithDocumentation(Compilation compilation)
    {
        var options = s_parseOptions.WithDocumentationMode(DocumentationMode.Diagnose);
        var trees = compilation.SyntaxTrees.Select(tree => CSharpSyntaxTree.ParseText(tree.ToString(), options, tree.FilePath));

        return compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(trees)
            .GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning && diagnostic.Id != "CS1591");
    }

    /// <summary>
    /// Emits <paramref name="compilation"/> and loads it into a collectible context, so a test can
    /// call the generated members.
    /// </summary>
    public static Assembly EmitAndLoad(Compilation compilation)
    {
        using var stream = new MemoryStream();
        var emitResult = compilation.Emit(stream);
        Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
        stream.Position = 0;

        var context = new System.Runtime.Loader.AssemblyLoadContext(compilation.AssemblyName, isCollectible: true);
        context.Resolving += static (_, name) =>
            AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == name.Name);
        return context.LoadFromStream(stream);
    }

    /// <summary>
    /// References System.Text.Json, so test sources can use its attributes.
    /// </summary>
    public static IReadOnlyList<MetadataReference> JsonReferences { get; } =
    [
        MetadataReference.CreateFromFile(typeof(System.Text.Json.Serialization.JsonConverterAttribute).Assembly.Location),
    ];

    /// <summary>
    /// References System.Linq.Expressions, so test sources can declare a stand-in for EF Core's
    /// <c>ValueConverter&lt;TModel, TProvider&gt;</c>.
    /// </summary>
    public static IReadOnlyList<MetadataReference> ExpressionReferences { get; } =
    [
        MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location),
    ];
}
