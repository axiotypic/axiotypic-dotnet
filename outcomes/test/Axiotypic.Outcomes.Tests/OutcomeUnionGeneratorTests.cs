// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Axiotypic.Notifications;
using Axiotypic.Outcomes.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Outcomes.Tests;

public sealed class OutcomeUnionGeneratorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly MetadataReference[] s_references =
    [
        MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
        MetadataReference.CreateFromFile(Assembly.Load("System.Runtime").Location),
        MetadataReference.CreateFromFile(typeof(Outcome).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Notification).Assembly.Location),
    ];

    private static (Compilation Compilation, GeneratorDriverRunResult Generator) Compile(
        string source, IReadOnlyDictionary<string, string>? properties = null)
    {
        var driver = CreateDriver(properties)
            .RunGeneratorsAndUpdateCompilation(CreateCompilation(source), out var output, out _, Token);
        return (output, driver.GetRunResult());
    }

    private static CSharpCompilation CreateCompilation(string source)
    {
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
            generalDiagnosticOption: ReportDiagnostic.Error, nullableContextOptions: NullableContextOptions.Enable);
        return CSharpCompilation.Create("Operation", [CSharpSyntaxTree.ParseText(source, cancellationToken: Token)], s_references, options);
    }

    private static CSharpGeneratorDriver CreateDriver(IReadOnlyDictionary<string, string>? properties = null)
    {
        return CSharpGeneratorDriver.Create([new OutcomeUnionGenerator().AsSourceGenerator()],
            optionsProvider: new BuildProperties(properties ?? new Dictionary<string, string>()),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
    }

    [Fact]
    public void An_unrelated_edit_reuses_the_generated_source()
    {
        var compilation = CreateCompilation("""
            using Axiotypic.Outcomes;
            public partial union Choice(NotFoundOutcome) : IOutcomeUnion;
            """);
        var driver = CreateDriver().RunGenerators(compilation, Token);

        var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class Unrelated;", cancellationToken: Token));
        var result = Assert.Single(driver.RunGenerators(edited, Token).GetRunResult().Results);

        _ = Assert.Single(result.GeneratedSources);
        Assert.DoesNotContain(
            result.TrackedOutputSteps.SelectMany(static steps => steps.Value).SelectMany(static step => step.Outputs),
            static output => output.Reason is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New);
    }

    [Theory]
    [InlineData("UnsuccessfulOutcome")]
    [InlineData("OpenFailure")]
    [InlineData("Changeable")]
    [InlineData("string")]
    public void Rejects_invalid_cases_at_the_case_reference(string invalid)
    {
        var (output, generator) = Compile($$"""
            using Axiotypic.Outcomes;
            public record OpenFailure : UnsuccessfulOutcome;
            public sealed record Changeable(bool Flag) : Outcome { public override bool IsSuccess => Flag; }
            public partial union Choice(NotFoundOutcome, {{invalid}}) : IOutcomeUnion;
            """);
        var diagnostic = Assert.Single(generator.Diagnostics);
        Assert.Equal("AXOG0002", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(invalid, diagnostic.Location.SourceTree!.GetText(Token).ToString(diagnostic.Location.SourceSpan));
        if (invalid == "string")
        {
            Assert.Contains(output.GetDiagnostics(Token), d => d.Id == "CS8509" && d.Severity == DiagnosticSeverity.Error);
        }
    }

    [Theory]
    [InlineData("public class Outer { public partial union Choice(NotFoundOutcome) : IOutcomeUnion; }", "Outer")]
    [InlineData("public union Choice(NotFoundOutcome) : IOutcomeUnion;", "Choice")]
    [InlineData("file partial union Choice(NotFoundOutcome) : IOutcomeUnion;", "Choice")]
    public void Reports_which_type_cannot_be_reopened(string declaration, string expected)
    {
        var (_, generator) = Compile("using Axiotypic.Outcomes; " + declaration);
        var diagnostic = Assert.Single(generator.Diagnostics);
        Assert.Equal("AXOG0001", diagnostic.Id);
        Assert.Equal(expected, diagnostic.Location.SourceTree!.GetText(Token).ToString(diagnostic.Location.SourceSpan));
    }

    [Fact]
    public void Reports_an_invalid_case_of_a_union_that_cannot_be_reopened()
    {
        var (_, generator) = Compile(
            "using Axiotypic.Outcomes; public union Choice(string, NotFoundOutcome) : IOutcomeUnion;");

        Assert.Equal(["AXOG0001", "AXOG0002"], generator.Diagnostics.Select(diagnostic => diagnostic.Id).Order());
        Assert.Empty(generator.GeneratedTrees);
    }

    [Fact]
    public void Leaves_a_case_of_unknown_type_to_the_compiler()
    {
        var (output, generator) = Compile(
            "using Axiotypic.Outcomes; public partial union Choice(NotFoundOutcome, Unknown) : IOutcomeUnion;");

        Assert.Empty(generator.Diagnostics);
        Assert.Contains(output.GetDiagnostics(Token), d => d.Id == "CS0246");
    }

    [Fact]
    public void Adds_nothing_to_a_union_with_a_method_named_AsOutcome()
    {
        var (output, generator) = Compile("""
            using Axiotypic.Outcomes;
            public partial union Choice(NotFoundOutcome) : IOutcomeUnion { public Outcome AsOutcome() => (Outcome)Value!; }
            """);

        Assert.Empty(generator.GeneratedTrees);
        Assert.Equal("CS0535", Assert.Single(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error).Id);
    }

    [Theory]
    [InlineData("public partial union Choice(NotFoundOutcome) : IOutcomeUnion { public Outcome AsOutcome => (Outcome)Value!; }")]
    [InlineData("public union Choice(NotFoundOutcome) : IOutcomeUnion { public Outcome AsOutcome => (Outcome)Value!; }")]
    [InlineData("public partial union Choice(NotFoundOutcome) : IOutcomeUnion { Outcome IOutcomeUnion.AsOutcome => (Outcome)Value!; }")]
    [InlineData("public union Choice(NotFoundOutcome) : IOutcomeUnion { Outcome IOutcomeUnion.AsOutcome => (Outcome)Value!; }")]
    [InlineData("""
        public partial union Choice(NotFoundOutcome) : IOutcomeUnion;
        public partial union Choice { public Outcome AsOutcome => (Outcome)Value!; }
        """)]
    public void Adds_nothing_to_a_union_that_declares_AsOutcome(string declaration)
    {
        var (output, generator) = Compile("using Axiotypic.Outcomes; " + declaration);

        Assert.Empty(generator.Diagnostics);
        Assert.Empty(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("union", "OpenFailure", "public Outcome AsOutcome")]
    [InlineData("partial union", "OpenFailure", "Outcome IOutcomeUnion.AsOutcome")]
    [InlineData("partial union", "string", "public Outcome AsOutcome")]
    [InlineData("union", "string", "Outcome IOutcomeUnion.AsOutcome")]
    public void Checks_the_cases_of_a_union_that_declares_AsOutcome(string keywords, string invalid, string property)
    {
        var (_, generator) = Compile($$"""
            using Axiotypic.Outcomes;
            public record OpenFailure : UnsuccessfulOutcome;
            public {{keywords}} Choice(NotFoundOutcome, {{invalid}}) : IOutcomeUnion { {{property}} => (Outcome)Value!; }
            """);

        Assert.Equal("AXOG0002", Assert.Single(generator.Diagnostics).Id);
        Assert.Empty(generator.GeneratedTrees);
    }

    [Theory]
    [InlineData("IA, IB", "Outcome IA.AsOutcome => (Outcome)Value!;", 1)]
    [InlineData("IB, IA", "Outcome IA.AsOutcome => (Outcome)Value!;", 1)]
    [InlineData("IA, IB", "Outcome IA.AsOutcome => (Outcome)Value!; Outcome IB.AsOutcome => (Outcome)Value!;", 0)]
    public void Generates_AsOutcome_if_any_property_of_the_contract_needs_it(string bases, string members, int expected)
    {
        var (output, generator) = Compile($$"""
            namespace Other
            {
                public abstract record Outcome;
                public abstract record SuccessfulOutcome : Outcome;
                public sealed record Done : SuccessfulOutcome;
                public interface IA { Outcome AsOutcome { get; } }
                public interface IB { Outcome AsOutcome { get; } }
                public interface IContract : {{bases}} { }
                public partial union Choice(Done) : IContract { {{members}} }
            }
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = "Other.IContract" });

        Assert.Empty(generator.Diagnostics);
        Assert.Equal(expected, generator.GeneratedTrees.Length);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generates_AsOutcome_beside_the_AsOutcome_of_another_interface()
    {
        var (output, generator) = Compile("""
            using Axiotypic.Outcomes;
            public interface IOther { string AsOutcome { get; } }
            public partial union Choice(NotFoundOutcome) : IOutcomeUnion, IOther { string IOther.AsOutcome => ""; }
            """);

        Assert.Empty(generator.Diagnostics);
        _ = Assert.Single(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("IContract<object>, IContract<Outcome>")]
    [InlineData("IContract<Outcome>, IContract<object>")]
    public void Generates_AsOutcome_for_the_remaining_generic_interface(string interfaces)
    {
        var (output, generator) = Compile($$"""
            namespace Other;
            public abstract record Outcome;
            public abstract record SuccessfulOutcome : Outcome;
            public sealed record Done : SuccessfulOutcome;
            public interface IContract<T> { T AsOutcome { get; } }
            public partial union Choice(Done) : {{interfaces}}
            {
                object IContract<object>.AsOutcome => Value!;
            }
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = "Other.IContract`1" });

        Assert.Empty(generator.Diagnostics);
        _ = Assert.Single(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("static string AsOutcome => \"\";")]
    [InlineData("private string AsOutcome => \"\";")]
    public void Ignores_helpers_that_cannot_be_implemented_by_the_union(string helper)
    {
        var (output, generator) = Compile($$"""
            namespace Other;
            public abstract record Outcome;
            public abstract record SuccessfulOutcome : Outcome;
            public sealed record Done : SuccessfulOutcome;
            public interface IHelper { {{helper}} }
            public interface IView { Outcome AsOutcome { get; } }
            public interface IContract : IHelper, IView { }
            public partial union Choice(Done) : IContract;
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = "Other.IContract" });

        Assert.Empty(generator.Diagnostics);
        _ = Assert.Single(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    // The compiler rejects each pair of declarations, which can occur while the code is being edited.
    [Theory]
    [InlineData("""
        public partial union Choice(NotFoundOutcome) : IOutcomeUnion;
        public partial union Choice(AccessDeniedOutcome);
        """)]
    [InlineData("""
        public partial class Outer { public partial union Choice(NotFoundOutcome) : IOutcomeUnion; }
        public partial struct Outer { public partial union Choice(NotFoundOutcome) : IOutcomeUnion; }
        """)]
    public void Conflicting_declarations_do_not_break_other_unions(string declarations)
    {
        var (output, generator) = Compile($"""
            using Axiotypic.Outcomes;
            {declarations}
            public partial union Valid(NotFoundOutcome) : IOutcomeUnion;
            """);

        Assert.Contains(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
        Assert.Null(Assert.Single(generator.Results).Exception);
        Assert.Contains(generator.GeneratedTrees,
            tree => tree.GetText(Token).ToString().Contains("union Valid", StringComparison.Ordinal));
    }

    [Fact]
    public void Adds_one_projection_per_opted_in_union_across_scopes_and_partial_declarations()
    {
        var (output, generator) = Compile("""
            using Axiotypic.Outcomes;
            public partial union Global(NotFoundOutcome) : IOutcomeUnion;
            namespace A {
                public abstract record Failure : UnsuccessfulOutcome;
                public sealed record Missing : Failure;
                public partial record struct Outer<T> where T : class {
                    public partial union Choice(Missing);
                    public partial union Choice : IOutcomeUnion;
                }
                public partial union Other(int, string);
            }
            namespace B {
                public partial union Global(AccessDeniedOutcome) : IOutcomeUnion;
                // Roslyn ignores case when it compares the names of generated files.
                public partial union GLOBAL(AccessDeniedOutcome) : IOutcomeUnion;
                public partial union ContractFirst : IOutcomeUnion;
                public partial union ContractFirst(ConflictOutcome);
            }
            """);
        Assert.Empty(generator.Diagnostics);
        Assert.Equal(5, generator.GeneratedTrees.Length);
        Assert.All(generator.GeneratedTrees, tree => Assert.DoesNotContain('\r', tree.GetText(Token).ToString()));
        Assert.Empty(output.GetDiagnostics(Token).Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Adding_a_withdrawal_case_requires_both_downstream_callers_to_handle_it(bool addDenial)
    {
        var (operation, generator) = Compile($$"""
            using Axiotypic.Outcomes;
            public partial union WithdrawalOutcome(WithdrawalOutcome.Withdrawn, WithdrawalOutcome.Replayed,
                NotFoundOutcome{{(addDenial ? ", AccessDeniedOutcome" : "")}}) : IOutcomeUnion
            {
                public sealed record Withdrawn(int RequestId) : SuccessfulOutcome;
                public sealed record Replayed(int RequestId) : SuccessfulOutcome;
            }
            """);
        Assert.Empty(generator.Diagnostics);
        using var assembly = new MemoryStream();
        var emitted = operation.Emit(assembly, cancellationToken: Token);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        var callers = CSharpSyntaxTree.ParseText("""
            using Axiotypic.Outcomes;
            using static WithdrawalOutcome;
            public static class StaffEndpoint {
                public static int Status(WithdrawalOutcome outcome) => outcome switch {
                    Withdrawn => 200, Replayed => 200, NotFoundOutcome => 404, null => throw new System.InvalidOperationException()
                };
            }
            public static class Workflow {
                public static bool ShouldSignal(WithdrawalOutcome outcome) => outcome switch {
                    Withdrawn => true, Replayed => true, NotFoundOutcome => false, null => throw new System.InvalidOperationException()
                };
            }
            """, cancellationToken: Token);
        var consumer = CSharpCompilation.Create("Callers", [callers],
            [.. s_references, MetadataReference.CreateFromImage(assembly.ToArray())], (CSharpCompilationOptions)operation.Options);
        var errors = consumer.GetDiagnostics(Token).Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.Equal(addDenial ? 2 : 0, errors.Length);
        Assert.All(errors, error =>
        {
            Assert.Equal("CS8509", error.Id);
            Assert.Same(callers, error.Location.SourceTree);
            Assert.Contains("AccessDeniedOutcome", error.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        });
    }

    private const string OtherContract = """
        namespace Other.Outcomes
        {
            public abstract record Outcome { public abstract bool IsSuccess { get; } }
            public abstract record Completed : Outcome { public sealed override bool IsSuccess => true; }
            public abstract record Failed : Outcome { public sealed override bool IsSuccess => false; }
            public interface IOutcomeUnion { Outcome AsOutcome { get; } }
            public sealed record Done : Completed;
            public sealed record Missing : Failed;
        }

        """;

    private static readonly Dictionary<string, string> s_otherTargets = new()
    {
        ["build_property.OutcomeUnionContract"] = "Other.Outcomes.IOutcomeUnion",
        ["build_property.OutcomeUnionSuccessBase"] = "Other.Outcomes.Completed",
        ["build_property.OutcomeUnionFailureBase"] = "Other.Outcomes.Failed",
    };

    [Fact]
    public void Targets_the_contract_a_host_names_and_ignores_the_default_one()
    {
        var (output, generator) = Compile(OtherContract + """
            namespace Operations
            {
                public partial union Retargeted(Other.Outcomes.Done, Other.Outcomes.Missing) : Other.Outcomes.IOutcomeUnion;
                public partial union Ignored(Axiotypic.Outcomes.NotFoundOutcome) : Axiotypic.Outcomes.IOutcomeUnion;
            }
            """, s_otherTargets);

        Assert.Empty(generator.Diagnostics);
        var generated = Assert.Single(generator.GeneratedTrees).GetText(Token).ToString();
        Assert.Contains("public global::Other.Outcomes.Outcome AsOutcome => this switch", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Axiotypic", generated, StringComparison.Ordinal);
        var error = Assert.Single(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal("CS0535", error.Id);
        Assert.Contains("Ignored", error.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Checks_cases_against_the_bases_a_host_names()
    {
        var (_, generator) = Compile(OtherContract + """
            namespace Operations
            {
                public sealed record Direct(bool Flag) : Other.Outcomes.Outcome { public override bool IsSuccess => Flag; }
                public partial union Choice(Other.Outcomes.Done, Direct) : Other.Outcomes.IOutcomeUnion;
            }
            """, s_otherTargets);

        var diagnostic = Assert.Single(generator.Diagnostics);
        Assert.Equal("AXOG0002", diagnostic.Id);
        Assert.Equal(
            "Case 'Operations.Direct' in 'Choice' must be a concrete sealed record inheriting Completed or Failed",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Defaults_the_case_bases_to_the_contract_namespace()
    {
        var (output, generator) = Compile("""
            namespace Other
            {
                public abstract record Outcome { public abstract bool IsSuccess { get; } }
                public abstract record SuccessfulOutcome : Outcome { public sealed override bool IsSuccess => true; }
                public abstract record UnsuccessfulOutcome : Outcome { public sealed override bool IsSuccess => false; }
                public interface IOutcomeUnion { Outcome AsOutcome { get; } }
                public sealed record Done : SuccessfulOutcome;
                public partial union Choice(Done) : IOutcomeUnion;
            }
            """, new Dictionary<string, string>
        {
            ["build_property.OutcomeUnionContract"] = "Other.IOutcomeUnion",
            // MSBuild passes a property that the project does not set as an empty value.
            ["build_property.OutcomeUnionSuccessBase"] = "",
            ["build_property.OutcomeUnionFailureBase"] = "",
        });

        Assert.Empty(generator.Diagnostics);
        _ = Assert.Single(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Targets_a_global_contract_with_a_nested_base_and_a_generic_base()
    {
        var (_, generator) = Compile("""
            public abstract record Outcome;
            public static class Bases { public abstract record Completed : Outcome; }
            public abstract record Failed<T> : Outcome;
            public interface IContract { Outcome AsOutcome { get; } }
            public sealed record Done : Bases.Completed;
            public sealed record Missing : Failed<int>;
            public partial union Choice(Done, Missing, string) : IContract;
            """, new Dictionary<string, string>
        {
            ["build_property.OutcomeUnionContract"] = " IContract ",
            ["build_property.OutcomeUnionSuccessBase"] = "Bases+Completed",
            ["build_property.OutcomeUnionFailureBase"] = "Failed`1",
        });

        _ = Assert.Single(generator.GeneratedTrees);
        Assert.Equal("Case 'string' in 'Choice' must be a concrete sealed record inheriting Completed or Failed",
            Assert.Single(generator.Diagnostics).GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Replaces_the_default_AsOutcome_of_a_contract()
    {
        var (output, generator) = Compile("""
            namespace Other
            {
                public abstract record Outcome;
                public abstract record SuccessfulOutcome : Outcome;
                public sealed record Done : SuccessfulOutcome;
                public interface IContract { Outcome AsOutcome => throw null!; }
                public partial union Choice(Done) : IContract;
            }
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = "Other.IContract" });

        Assert.Empty(generator.Diagnostics);
        _ = Assert.Single(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Targets_a_nested_contract_that_inherits_AsOutcome()
    {
        var (output, generator) = Compile("""
            namespace Other
            {
                public abstract record Outcome { public abstract bool IsSuccess { get; } }
                public abstract record SuccessfulOutcome : Outcome { public sealed override bool IsSuccess => true; }
                public abstract record UnsuccessfulOutcome : Outcome { public sealed override bool IsSuccess => false; }
                public interface IHasOutcome { Outcome AsOutcome { get; } }
                public static class Contracts { public interface IOutcomeUnion : IHasOutcome { } }
                public sealed record Done : SuccessfulOutcome;
                public partial union Choice(Done) : Contracts.IOutcomeUnion;
            }
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = "Other.Contracts+IOutcomeUnion" });

        Assert.Empty(generator.Diagnostics);
        var generated = Assert.Single(generator.GeneratedTrees).GetText(Token).ToString();
        Assert.Contains("public global::Other.Outcome AsOutcome => this switch", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("interface IOutcomeUnion { Outcome<string?> AsOutcome { get; } }", "IOutcomeUnion", "Other.IOutcomeUnion")]
    [InlineData("interface IOutcomeUnion { Outcome<string?>? AsOutcome { get; } }", "IOutcomeUnion", "Other.IOutcomeUnion")]
    [InlineData("interface IOutcomeUnion<T> { T AsOutcome { get; } }", "IOutcomeUnion<Outcome<string?>>", "Other.IOutcomeUnion`1")]
    public void Keeps_the_nullability_of_type_arguments(string contract, string implemented, string metadataName)
    {
        var (output, generator) = Compile($$"""
            namespace Other
            {
                public abstract record Outcome<T> { public abstract bool IsSuccess { get; } }
                public abstract record SuccessfulOutcome : Outcome<string?> { public sealed override bool IsSuccess => true; }
                public abstract record UnsuccessfulOutcome : Outcome<string?> { public sealed override bool IsSuccess => false; }
                public {{contract}}
                public sealed record Done : SuccessfulOutcome;
                public partial union Choice(Done) : {{implemented}};
            }
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = metadataName });

        Assert.Empty(generator.Diagnostics);
        var generated = Assert.Single(generator.GeneratedTrees).GetText(Token).ToString();
        Assert.Contains("public global::Other.Outcome<string?> AsOutcome => this switch", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Targets_a_contract_whose_namespace_is_a_keyword()
    {
        var (output, generator) = Compile("""
            namespace @event.Operations
            {
                public abstract record Outcome { public abstract bool IsSuccess { get; } }
                public abstract record SuccessfulOutcome : Outcome { public sealed override bool IsSuccess => true; }
                public abstract record UnsuccessfulOutcome : Outcome { public sealed override bool IsSuccess => false; }
                public interface IOutcomeUnion { Outcome AsOutcome { get; } }
                public sealed record Done : SuccessfulOutcome;
                public partial union Choice(Done) : IOutcomeUnion;
            }
            """, new Dictionary<string, string> { ["build_property.OutcomeUnionContract"] = "event.Operations.IOutcomeUnion" });

        Assert.Empty(generator.Diagnostics);
        _ = Assert.Single(generator.GeneratedTrees);
        Assert.DoesNotContain(output.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    private sealed class BuildProperties(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptionsProvider
    {
        private static readonly Options s_none = new(new Dictionary<string, string>());

        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(values);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => s_none;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => s_none;

        private sealed class Options(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
            {
                return values.TryGetValue(key, out value);
            }
        }
    }
}
