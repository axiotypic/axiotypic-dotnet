// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Values.Generators.Tests;

public class DivisibleValueTypeGenerationTests : ValueTypeGenerationTests
{
    public DivisibleValueTypeGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    [Fact]
    public void GeneratesValueType()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [DivisibleValue]
                                                                   public readonly partial struct Percentage : IDivisibleValue<Percentage, int>
                                                                   {
                                                                       public static Percentage Zero { get; } = new(0);

                                                                       public static int MaxSerializedCharLength { get; } = 1;

                                                                       public static bool IsValidValue(int value) => value is >= 0 and <= 100;
                                                                   }

                                                                   [DivisibleValue]
                                                                   public readonly partial struct PercentageF : IDivisibleValue<PercentageF, float>
                                                                   {
                                                                       public static PercentageF Zero { get; } = new(0);

                                                                       public static int MaxSerializedCharLength { get; } = 1;

                                                                       public static bool IsValidValue(float value) => value is >= 0 and <= 100;
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(3, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Fact]
    public void SignedDivisibleValue_EmitsUnaryNegationImplementation()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            namespace TestNamespace;

            #nullable enable

            [DivisibleValue]
            public readonly partial struct SignedRatio : IDivisibleValue<SignedRatio, int>
            {
                public static SignedRatio Zero => new(0, true);

                public static int MaxSerializedCharLength => 11;

                public static bool IsValidValue(int value) => true;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);
        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));

        using var peStream = new MemoryStream();
        var emitResult = result.NewCompilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success);

        var assembly = System.Reflection.Assembly.Load(peStream.ToArray());
        var ratioType = assembly.GetType("TestNamespace.SignedRatio", throwOnError: true)!;
        var positive = ratioType.GetMethod("FromValue")!.Invoke(null, [42])!;
        var negated = ratioType.GetMethod("op_UnaryNegation")!.Invoke(null, [positive])!;
        Assert.Equal("-42", negated.ToString());
    }
}

