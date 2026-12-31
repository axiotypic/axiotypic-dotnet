// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

public class EquatableValueTypeGenerationTests : ValueTypeGenerationTests
{
    public EquatableValueTypeGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    [Theory]
    [InlineData("public")]
    [InlineData("protected internal")]
    [InlineData("internal")]
    [InlineData("protected")]
    [InlineData("private protected")]
    [InlineData("private")]
    public void Generated_declaration_repeats_the_accessibility(string accessibility)
    {
        var compilation = CompilationHelper.CreateCompilation($$"""
            using Axiotypic.Values;

            namespace TestNamespace;

            public partial class Outer
            {
                [EquatableValue(MaxSerializedCharLength = 11)]
                {{accessibility}} readonly partial struct Number : IEquatableValue<Number, int>
                {
                    public static bool IsValidValue(int value) => true;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Contains(
            $"\n    {accessibility} readonly partial struct Number\n",
            Assert.Single(result.NewCompilation.SyntaxTrees.Skip(1)).ToString(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void A_maximum_length_that_is_not_positive_leaves_the_property_to_the_struct(int maxLength)
    {
        var compilation = CompilationHelper.CreateCompilation($$"""
            using Axiotypic.Values;

            namespace TestNamespace;

            [EquatableValue(MaxSerializedCharLength = {{maxLength}})]
            public readonly partial struct Number : IEquatableValue<Number, int>
            {
                public static int MaxSerializedCharLength => 11;

                public static bool IsValidValue(int value) => true;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generates_type_nested_in_a_partial_interface()
    {
        var compilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            public partial interface IContainer
            {
                [EquatableValue(MaxSerializedCharLength = 11)]
                public readonly partial struct Code : IEquatableValue<Code, int>
                {
                    public static bool IsValidValue(int value) => true;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
        Assert.Null(result.NewCompilation.GetTypeByMetadataName("Code"));
    }

    [Fact]
    public void Keeps_a_declared_type_converter()
    {
        var compilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            [System.ComponentModel.TypeConverter(typeof(Code))]
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Code : IEquatableValue<Code, int>
            {
                public static bool IsValidValue(int value) => true;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
        var code = result.NewCompilation.GetTypeByMetadataName("Code")!;
        var converter = Assert.Single(code.GetAttributes(), static attribute => attribute.AttributeClass?.Name == "TypeConverterAttribute");
        Assert.Equal("Code", converter.ConstructorArguments[0].Value?.ToString());
    }

    [Theory]
    [InlineData("nint")]
    [InlineData("Axiotypic.AsciiString")]
    [InlineData("Measure<int>")]
    public void Documentation_can_name_any_underlying_type(string underlying)
    {
        var compilation = CompilationHelper.CreateCompilation(
            $$"""
            using System;
            using System.Numerics;
            using Axiotypic.Values;

            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Implicit : IEquatableValue<Implicit, {{underlying}}>
            {
                public static bool IsValidValue({{underlying}} value) => true;
            }

            [EquatableValue(MaxSerializedCharLength = 11, ImplicitDowncast = false)]
            public readonly partial struct Explicit : IEquatableValue<Explicit, {{underlying}}>
            {
                public static bool IsValidValue({{underlying}} value) => true;
            }

            #nullable enable
            public readonly record struct Measure<T>
                : IEqualityOperators<Measure<T>, Measure<T>, bool>, ISpanFormattable, ISpanParsable<Measure<T>>
            {
                public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
                {
                    charsWritten = 0;
                    return true;
                }

                public string ToString(string? format, IFormatProvider? provider) => "";
                public static Measure<T> Parse(string s, IFormatProvider? provider) => default;
                public static Measure<T> Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => default;
                public static bool TryParse(string? s, IFormatProvider? provider, out Measure<T> result)
                {
                    result = default;
                    return true;
                }

                public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Measure<T> result)
                {
                    result = default;
                    return true;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        Assert.Empty(CompilationHelper.GetDiagnosticsWithDocumentation(result.NewCompilation));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ascii_backed_value_emits_only_one_conversion_to_ascii(bool implicitDowncast)
    {
        var compilation = CompilationHelper.CreateCompilation(
            $$"""
            using Axiotypic.Values;
            using Axiotypic;

            [EquatableValue(MaxSerializedCharLength = 16, AsciiStringConversion = true, ImplicitDowncast = {{(implicitDowncast ? "true" : "false")}})]
            public readonly partial struct Code : IEquatableValue<Code, AsciiString>
            {
                public static bool IsValidValue(AsciiString value) => true;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
        var code = result.NewCompilation.GetTypeByMetadataName("Code")!;
        Assert.Single(code.GetMembers("AsAsciiString"));
        Assert.Equal(implicitDowncast, code.GetMembers("op_Implicit").Length == 1);
    }

    [Fact]
    public void Generates_escaped_keyword_namespace_and_type_names()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            #nullable enable

            namespace Company.@internal
            {
                [EquatableValue]
                public readonly partial struct @event : IEquatableValue<@event, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;

                    public bool Equals(@event other) => _value == other._value;

                    public override int GetHashCode() => _value;
                }

                public partial class @class
                {
                    [ComparableValue]
                    public readonly partial struct @event : IComparableValue<@event, int>
                    {
                        public static int MaxSerializedCharLength => 11;

                        public static bool IsValidValue(int value) => true;

                        public int CompareTo(@event other) => _value.CompareTo(other._value);
                    }
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        var generatedTrees = result.NewCompilation.SyntaxTrees.Skip(1).ToArray();
        Assert.Equal(2, generatedTrees.Length);
        Assert.Contains(generatedTrees, tree => Path.GetFileName(tree.FilePath).StartsWith("Company.internal.event_", StringComparison.Ordinal));
        Assert.Contains(generatedTrees, tree => Path.GetFileName(tree.FilePath).StartsWith("Company.internal.class+event_", StringComparison.Ordinal));
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Generates_distinct_hints_for_case_only_namespace_differences()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            #nullable enable

            namespace Company.First
            {
                [EquatableValue]
                public readonly partial struct Identifier : IEquatableValue<Identifier, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;
                }
            }

            namespace Company.first
            {
                [EquatableValue]
                public readonly partial struct Identifier : IEquatableValue<Identifier, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        var generatedTrees = result.NewCompilation.SyntaxTrees.Skip(1).ToArray();
        Assert.Equal(2, generatedTrees.Length);
        Assert.Equal(2, generatedTrees.Select(tree => tree.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));

        var repeated = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, repeated.Diagnostics);
        Assert.Equal(generatedTrees.Select(tree => tree.FilePath),
            repeated.NewCompilation.SyntaxTrees.Skip(1).Select(tree => tree.FilePath));
    }

    [Fact]
    public void Generates_safe_distinct_hints_for_identifiers_with_combining_marks()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            #nullable enable

            namespace Company.Na\u0301mes
            {
                [EquatableValue]
                public readonly partial struct Val\u0301ue : IEquatableValue<Val\u0301ue, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;
                }
            }

            namespace Company.Na_mes
            {
                [EquatableValue]
                public readonly partial struct Val_ue : IEquatableValue<Val_ue, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        var generatedNames = result.NewCompilation.SyntaxTrees.Skip(1)
            .Select(tree => Path.GetFileName(tree.FilePath)).ToArray();
        Assert.Equal(2, generatedNames.Length);
        Assert.Equal(2, generatedNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(generatedNames, name => Assert.All(name, character => Assert.True(char.IsAscii(character))));
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
    }

    // The compiler reports CS0261 for each pair. The generator must not add a failure of its own that hides it.
    [Theory]
    [InlineData("class Outer", "struct Outer")]
    [InlineData("class Outer", "interface Outer")]
    [InlineData("class Outer", "record Outer")]
    [InlineData("struct Outer", "record struct Outer")]
    [InlineData("struct Outer", "union Outer(int)")]
    public void Containing_types_of_different_kinds_do_not_break_other_value_types(string first, string second)
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            $$"""
            using Axiotypic.Values;
            public partial {{first}} { [EquatableValue] public readonly partial struct V : IEquatableValue<V, int>; }
            public partial {{second}} { [EquatableValue] public readonly partial struct V : IEquatableValue<V, int>; }
            [EquatableValue] public readonly partial struct W : IEquatableValue<W, int>;
            """);

        var driver = CompilationHelper.CreateValuesSourceGeneratorDriver()
            .RunGenerators(inputCompilation, TestContext.Current.CancellationToken);

        var result = Assert.Single(driver.GetRunResult().Results);
        Assert.Null(result.Exception);
        Assert.Equal(3, result.GeneratedSources.Length);
        Assert.Equal(2, result.GeneratedSources.Count(static source => source.HintName.StartsWith("Outer+V_", StringComparison.Ordinal)));
        var other = Assert.Single(result.GeneratedSources, static source => source.HintName.StartsWith("W_", StringComparison.Ordinal));
        Assert.Contains("partial struct W", other.SourceText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Generates_same_named_types_in_different_namespaces()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            #nullable enable

            namespace First
            {
                [EquatableValue]
                public readonly partial struct Identifier : IEquatableValue<Identifier, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;
                }
            }

            namespace Second
            {
                [EquatableValue]
                public readonly partial struct Identifier : IEquatableValue<Identifier, int>
                {
                    public static int MaxSerializedCharLength => 11;

                    public static bool IsValidValue(int value) => true;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        Assert.Equal(3, result.NewCompilation.SyntaxTrees.Count());
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Generates_type_given_minimal_specification()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """

            using Axiotypic.Values;

            namespace TestNamespace;

            #nullable enable

            [EquatableValue]
            public readonly partial struct MyOptions : IEquatableValue<MyOptions, byte>
            {
                public static readonly MyOptions Option1;
                public static readonly MyOptions Option2 = new(1);

                public static int MaxSerializedCharLength { get; } = 1;

                public static bool IsValidValue(byte value) => value is <= 1;
            }

            [EquatableValue]
            internal readonly partial struct MyOptions2 : IEquatableValue<MyOptions2, byte>
            {
            #pragma warning disable CS0649
                public static readonly MyOptions2 Option1;
            #pragma warning restore CS0649
                public static readonly MyOptions2 Option2 = new(1);

                public static int MaxSerializedCharLength { get; } = 1;

                public static bool IsValidValue(byte value) => value is <= 1;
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
    public void Generates_type_given_user_defined_constructor()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """

            using Axiotypic.Values;

            namespace TestNamespace;

            #nullable enable

            [EquatableValue]
            public readonly partial struct MyOptions : IEquatableValue<MyOptions, long>
            {
                public static readonly MyOptions Option1;
                public static readonly MyOptions Option2 = new(1);
                public static readonly MyOptions Option3 = new(2);

                public static int MaxSerializedCharLength { get; } = 1;

                public static bool IsValidValue(long value) => value is >= 0 and <= 2;

                private MyOptions(long value)
                {
                    _value = value;
                }
            }

            #nullable disable

            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Fact]
    public void Generates_type_given_MaxSerializedCharLength()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue(MaxSerializedCharLength = 1)]
                                                                   public readonly partial struct MyOptions : IEquatableValue<MyOptions, long>
                                                                   {
                                                                       public static readonly MyOptions Option1;
                                                                       public static readonly MyOptions Option2 = new(1);
                                                                       public static readonly MyOptions Option3 = new(2);

                                                                       public static bool IsValidValue(long value) => value is >= 0 and <= 2;

                                                                       private MyOptions(long value, bool skipValidation = false)
                                                                       {
                                                                           _value = value;
                                                                       }
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Fact]
    public void Generates_type_using_getstring_methods()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using System;
                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue]
                                                                   public readonly partial struct MyOptions : IEquatableValue<MyOptions, long>
                                                                   {
                                                                       public static readonly MyOptions Option1;
                                                                       public static readonly MyOptions Option2 = new(1);
                                                                       public static readonly MyOptions Option3 = new(2);

                                                                       public static int MaxSerializedCharLength { get; } = 1;

                                                                       public static bool IsValidValue(long value) => value is >= 0 and <= 2;

                                                                       private static string GetString(string s) => string.IsInterned(s) ?? s;

                                                                       private static string GetString(ReadOnlySpan<char> s) => GetString(s.ToString());
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Fact]
    public void Generates_type_using_user_equals_method()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue]
                                                                   public readonly partial struct MyOptions : IEquatableValue<MyOptions, long>
                                                                   {
                                                                       public static readonly MyOptions Option1;
                                                                       public static readonly MyOptions Option2 = new(1);
                                                                       public static readonly MyOptions Option3 = new(2);

                                                                       public static int MaxSerializedCharLength { get; } = 1;

                                                                       public static bool IsValidValue(long value) => value is >= 0 and <= 2;

                                                                       public bool Equals(MyOptions other) => _value == other._value;

                                                                       public override int GetHashCode() => _value.GetHashCode();
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Fact]
    public void Generates_type_using_user_gethashcode_method()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue]
                                                                   public readonly partial struct MyOptions : IEquatableValue<MyOptions, long>
                                                                   {
                                                                       public static readonly MyOptions Option1;
                                                                       public static readonly MyOptions Option2 = new(1);
                                                                       public static readonly MyOptions Option3 = new(2);

                                                                       public static int MaxSerializedCharLength { get; } = 1;

                                                                       public static bool IsValidValue(long value) => value is >= 0 and <= 2;

                                                                       public override int GetHashCode() => _value.GetHashCode();
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Fact]
    public void Generates_type_using_user_tryformat_method()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using System;
                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue]
                                                                   public readonly partial struct MyOptions : IEquatableValue<MyOptions, long>
                                                                   {
                                                                       public static readonly MyOptions Option1;
                                                                       public static readonly MyOptions Option2 = new(1);
                                                                       public static readonly MyOptions Option3 = new(2);

                                                                       public static int MaxSerializedCharLength { get; } = 1;

                                                                       public static bool IsValidValue(long value) => value is >= 0 and <= 2;

                                                                       public bool TryFormat(
                                                                           Span<char> destination,
                                                                           out int charsWritten,
                                                                           ReadOnlySpan<char> format,
                                                                           IFormatProvider? provider)
                                                                       {
                                                                           return _value.TryFormat(destination, out charsWritten, format, provider);
                                                                       }}

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Generates_ascii_string_conversion_from_backing_field(bool implicitDowncast)
    {
        var inputCompilation = CompilationHelper.CreateCompilation($$"""

                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue(ImplicitDowncast = {{(implicitDowncast ? "true" : "false")}}, AsciiStringConversion = true)]
                                                                   public readonly partial struct MyIdentifier : IEquatableValue<MyIdentifier, Identifier>
                                                                   {
                                                                       public static int MaxSerializedCharLength => Identifier.MaxLength;

                                                                       public static bool IsValidValue(Identifier value) => value.StartsWith("my_"u8);
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var outputSyntaxTrees = result.NewCompilation.SyntaxTrees.ToImmutableArray();

        Assert.Equal(2, outputSyntaxTrees.Length);

        WriteSyntax(outputSyntaxTrees[1]);

        var generated = outputSyntaxTrees[1].ToString();

        Assert.Contains("return (global::Axiotypic.AsciiString)_value;", generated, StringComparison.Ordinal);
        Assert.Contains("public static implicit operator global::Axiotypic.AsciiString(MyIdentifier value)", generated, StringComparison.Ordinal);
        Assert.Contains("return (global::Axiotypic.AsciiString)value._value;", generated, StringComparison.Ordinal);

        var newCompilationDiagnostics = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, newCompilationDiagnostics);

        using var output = new MemoryStream();
        var emitted = result.NewCompilation.Emit(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        var references = System.Reflection.Assembly.Load(output.ToArray()).GetReferencedAssemblies();
        Assert.Contains(references, r => r.Name == "Axiotypic.Core");
        Assert.DoesNotContain(references, r => r.Name is "Axiotypic.Collections" or "Axiotypic.Values.Generators");
    }

    [Fact]
    public void Does_not_generate_ascii_string_conversion_by_default()
    {
        var inputCompilation = CompilationHelper.CreateCompilation("""

                                                                   using Axiotypic.Values;

                                                                   namespace TestNamespace;

                                                                   #nullable enable

                                                                   [EquatableValue]
                                                                   public readonly partial struct MyIdentifier : IEquatableValue<MyIdentifier, Identifier>
                                                                   {
                                                                       public static int MaxSerializedCharLength => Identifier.MaxLength;

                                                                       public static bool IsValidValue(Identifier value) => value.StartsWith("my_"u8);
                                                                   }

                                                                   #nullable disable

                                                                   """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);

        var generated = result.NewCompilation.SyntaxTrees.ToImmutableArray()[1].ToString();

        Assert.DoesNotContain("AsciiString", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Supports_backing_struct_with_explicit_formatting_interfaces()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Numerics;
            using Axiotypic;
            using Axiotypic.Values;

            #nullable enable

            namespace TestNamespace;

            public readonly struct ExplicitFormatBacking :
                IEquatable<ExplicitFormatBacking>,
                IEqualityOperators<ExplicitFormatBacking, ExplicitFormatBacking, bool>,
                ISpanFormattable,
                IFormattable,
                IUtf8SpanFormattable,
                ISpanParsable<ExplicitFormatBacking>,
                IUtf8SpanParsable<ExplicitFormatBacking>
            {
                private readonly int _value;

                public ExplicitFormatBacking(int value) => _value = value;

                public bool Equals(ExplicitFormatBacking other) => _value == other._value;

                public override bool Equals(object? obj) => obj is ExplicitFormatBacking other && Equals(other);

                public override int GetHashCode() => _value;

                public static bool operator ==(ExplicitFormatBacking left, ExplicitFormatBacking right) => left.Equals(right);

                public static bool operator !=(ExplicitFormatBacking left, ExplicitFormatBacking right) => !left.Equals(right);

                bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
                    => _value.TryFormat(destination, out charsWritten, format, provider);

                string IFormattable.ToString(string? format, IFormatProvider? formatProvider)
                    => _value.ToString(format, formatProvider);

                bool IUtf8SpanFormattable.TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
                    => _value.TryFormat(utf8Destination, out bytesWritten, format, provider);

                public static ExplicitFormatBacking Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
                    => new(int.Parse(s, provider));

                public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, [MaybeNullWhen(false)] out ExplicitFormatBacking result)
                {
                    if (int.TryParse(s, provider, out var v))
                    {
                        result = new(v);
                        return true;
                    }

                    result = default;
                    return false;
                }

                public static ExplicitFormatBacking Parse(string s, IFormatProvider? provider)
                    => new(int.Parse(s, provider));

                public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out ExplicitFormatBacking result)
                    => TryParse(s.AsSpan(), provider, out result);

                public static ExplicitFormatBacking Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
                    => new(int.Parse(utf8Text, provider));

                public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, [MaybeNullWhen(false)] out ExplicitFormatBacking result)
                {
                    if (int.TryParse(utf8Text, provider, out var v))
                    {
                        result = new(v);
                        return true;
                    }

                    result = default;
                    return false;
                }
            }

            [EquatableValue]
            public readonly partial struct ExplicitFormatWrapper :
                IEquatableValue<ExplicitFormatWrapper, ExplicitFormatBacking>,
                IUtf8SpanSerializable<ExplicitFormatWrapper>
            {
                public static int MaxSerializedCharLength => 11;

                public static int MaxSerializedByteLength => 11;

                public static bool IsValidValue(ExplicitFormatBacking value) => true;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));

        var generated = result.NewCompilation.SyntaxTrees.ToImmutableArray()[1].ToString();
        Assert.Contains("ValueFormatter.TryFormat<ExplicitFormatWrapper, global::TestNamespace.ExplicitFormatBacking>(this, destination, out charsWritten, format, provider)", generated, StringComparison.Ordinal);
        Assert.Contains("ValueFormatter.Format<ExplicitFormatWrapper, global::TestNamespace.ExplicitFormatBacking>(this, format, formatProvider)", generated, StringComparison.Ordinal);
        Assert.Contains("ValueFormatter.TryFormat<ExplicitFormatWrapper, global::TestNamespace.ExplicitFormatBacking>(this, utf8Destination, out bytesWritten, format, provider)", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Generates_once_for_multi_partial_struct_and_grows_buffer_when_TryFormat_exceeds_MaxSerializedCharLength()
    {
        var baseCompilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;

            #nullable enable

            namespace TestNamespace;

            [EquatableValue]
            public readonly partial struct SplitCode : IEquatableValue<SplitCode, int>
            {
                public static int MaxSerializedCharLength => 2;
            }
            """);

        var secondPartialTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            """
            using System;

            #nullable enable

            namespace TestNamespace;

            public readonly partial struct SplitCode
            {
                public static bool IsValidValue(int value) => value >= 0;

                public bool Equals(SplitCode other) => _value == other._value;

                public override int GetHashCode() => _value;

                private static string GetString(ReadOnlySpan<char> chars) => new(chars);
            }
            """,
            cancellationToken: TestContext.Current.CancellationToken);

        var compilation = baseCompilation.AddSyntaxTrees(secondPartialTree);
        var driver = CompilationHelper.CreateValuesSourceGeneratorDriver();
        driver = (Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out var outputCompilation,
            out var diagnostics,
            TestContext.Current.CancellationToken);

        AssertDiagnosticsCount(0, diagnostics);
        AssertDiagnosticsCount(0, outputCompilation.GetDiagnostics(TestContext.Current.CancellationToken));
        Assert.Equal(3, outputCompilation.SyntaxTrees.Count());

        // Unrelated syntax-tree edit should cache the generator output.
        var unrelatedTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            "namespace TestNamespace { public sealed class Unrelated {} }",
            cancellationToken: TestContext.Current.CancellationToken);
        driver = (Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver)driver.RunGenerators(
            compilation.AddSyntaxTrees(unrelatedTree),
            TestContext.Current.CancellationToken);
        var runResult = driver.GetRunResult().Results.Single();
        Assert.All(runResult.TrackedOutputSteps.SelectMany(kvp => kvp.Value).SelectMany(step => step.Outputs),
            output => Assert.Equal(Microsoft.CodeAnalysis.IncrementalStepRunReason.Cached, output.Reason));

        // Execute generated IFormattable.ToString(format, provider) where formatted length (8) > MaxSerializedCharLength (2).
        using var peStream = new MemoryStream();
        var emitResult = outputCompilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success);
        var assembly = System.Reflection.Assembly.Load(peStream.ToArray());
        var splitCodeType = assembly.GetType("TestNamespace.SplitCode", throwOnError: true)!;
        var instance = splitCodeType.GetMethod("FromValue")!.Invoke(null, [42])!;
        var formatted = ((IFormattable)instance).ToString("00000000", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("00000042", formatted);

        // Single-char invalid standard numeric format specifier throws FormatException.
        _ = Assert.Throws<FormatException>(() => ((IFormattable)instance).ToString("Z", null));
    }

    [Fact]
    public void Supports_explicit_MaxSerializedCharLength_nested_record_struct_and_caps_buffer_growth_on_invalid_format()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using System;
            using Axiotypic;
            using Axiotypic.Values;

            #nullable enable

            namespace TestNamespace;

            public partial record struct OuterRecordStruct
            {
                [EquatableValue]
                public readonly partial struct ExplicitMaxCode : IEquatableValue<ExplicitMaxCode, int>
                {
                    static int ISpanSerializable<ExplicitMaxCode>.MaxSerializedCharLength => 4;

                    public static bool IsValidValue(int value) => true;

                    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
                    {
                        if (!format.IsEmpty)
                        {
                            charsWritten = 0;
                            return false;
                        }

                        return _value.TryFormat(destination, out charsWritten, default, provider);
                    }
                }

                [EquatableValue]
                public readonly partial struct BackedCode : IEquatableValue<BackedCode, FalseOnBadFormatBacking>
                {
                    static int ISpanSerializable<BackedCode>.MaxSerializedCharLength => 4;

                    public static bool IsValidValue(FalseOnBadFormatBacking value) => true;

                    private static string GetString(ReadOnlySpan<char> chars) => new(chars);
                }
            }

            public readonly struct FalseOnBadFormatBacking(int value)
                : IEquatable<FalseOnBadFormatBacking>,
                  System.Numerics.IEqualityOperators<FalseOnBadFormatBacking, FalseOnBadFormatBacking, bool>,
                  ISpanFormattable,
                  ISpanParsable<FalseOnBadFormatBacking>
            {
                private readonly int _value = value;
                public bool Equals(FalseOnBadFormatBacking other) => _value == other._value;
                public override bool Equals(object? obj) => obj is FalseOnBadFormatBacking o && Equals(o);
                public override int GetHashCode() => _value;
                public static bool operator ==(FalseOnBadFormatBacking left, FalseOnBadFormatBacking right) => left._value == right._value;
                public static bool operator !=(FalseOnBadFormatBacking left, FalseOnBadFormatBacking right) => left._value != right._value;
                public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
                {
                    if (!format.IsEmpty)
                    {
                        charsWritten = 0;
                        return false;
                    }

                    return _value.TryFormat(destination, out charsWritten, default, provider);
                }
                public string ToString(string? format, IFormatProvider? formatProvider) =>
                    string.IsNullOrEmpty(format) ? _value.ToString(formatProvider) : throw new FormatException("Invalid format.");
                public static FalseOnBadFormatBacking Parse(string s, IFormatProvider? provider) => new(int.Parse(s, provider));
                public static bool TryParse(string? s, IFormatProvider? provider, out FalseOnBadFormatBacking result)
                {
                    if (int.TryParse(s, provider, out var v)) { result = new(v); return true; }
                    result = default; return false;
                }
                public static FalseOnBadFormatBacking Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(int.Parse(s, provider));
                public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out FalseOnBadFormatBacking result)
                {
                    if (int.TryParse(s, provider, out var v)) { result = new(v); return true; }
                    result = default; return false;
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));

        using var peStream = new MemoryStream();
        var emitResult = result.NewCompilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success);

        var assembly = System.Reflection.Assembly.Load(peStream.ToArray());
        var outerType = assembly.GetType("TestNamespace.OuterRecordStruct", throwOnError: true)!;

        var explicitType = outerType.GetNestedType("ExplicitMaxCode")!;
        var instance = explicitType.GetMethod("FromValue")!.Invoke(null, [12345])!;
        Assert.Equal("12345", ((IFormattable)instance).ToString(null, System.Globalization.CultureInfo.InvariantCulture));
        _ = Assert.Throws<FormatException>(() => ((IFormattable)instance).ToString("INVALID", null));

        // Underlying TryFormat returns false (without throwing) for invalid format specifiers;
        // generated ToString must cap pooled growth and delegate to ValueFormatter.Format -> FormatException.
        var backingType = assembly.GetType("TestNamespace.FalseOnBadFormatBacking", throwOnError: true)!;
        var backingValue = Activator.CreateInstance(backingType, [99])!;
        var backedCodeType = outerType.GetNestedType("BackedCode")!;
        var backedInstance = backedCodeType.GetMethod("FromValue")!.Invoke(null, [backingValue])!;
        _ = Assert.Throws<FormatException>(() => ((IFormattable)backedInstance).ToString("INVALID", null));
    }

    [Fact]
    public void Emits_ReadOnlySpan_TryFormatInvariant_delegates_Parse_to_custom_TryParse_and_supports_constrained_generic_outer()
    {
        var inputCompilation = CompilationHelper.CreateCompilation(
            """
            using System;
            using Axiotypic;
            using Axiotypic.Values;

            #nullable enable

            namespace TestNamespace;

            public partial class ConstrainedOuter<T> where T : IDisposable
            {
                [ComparableValue]
                public readonly partial struct CustomParsedCode :
                    IComparableValue<CustomParsedCode, int>,
                    IUtf8SpanSerializable<CustomParsedCode>
                {
                    public static int MaxSerializedCharLength => 16;

                    public static int MaxSerializedByteLength => 16;

                    public static bool IsValidValue(int value) => value >= 0;

                    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out CustomParsedCode result)
                    {
                        if (s.SequenceEqual("MAGIC"))
                        {
                            result = new(777, true);
                            return true;
                        }

                        result = default;
                        return false;
                    }

                    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out CustomParsedCode result)
                    {
                        if (utf8Text.SequenceEqual("MAGIC"u8))
                        {
                            result = new(888, true);
                            return true;
                        }

                        result = default;
                        return false;
                    }
                }
            }

            public static class CallerProbe
            {
                public static (int CharParsed, int Utf8Parsed, string LiteralFmt, string SpanFmt) Execute()
                {
                    var fromChars = ConstrainedOuter<IDisposable>.CustomParsedCode.Parse("MAGIC".AsSpan(), null);
                    var fromUtf8 = ConstrainedOuter<IDisposable>.CustomParsedCode.Parse("MAGIC"u8, null);

                    Span<char> dest1 = stackalloc char[16];
                    _ = fromChars.TryFormatInvariant(dest1, out var w1, "0000");

                    Span<char> mutableFmt = stackalloc char[] { '0', '0', '0', '0' };
                    Span<char> dest2 = stackalloc char[16];
                    _ = fromUtf8.TryFormatInvariant(dest2, out var w2, mutableFmt);

                    return ((int)fromChars, (int)fromUtf8, new string(dest1[..w1]), new string(dest2[..w2]));
                }
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(inputCompilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken));

        using var peStream = new MemoryStream();
        var emitResult = result.NewCompilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitResult.Success);

        var assembly = System.Reflection.Assembly.Load(peStream.ToArray());
        var probe = assembly.GetType("TestNamespace.CallerProbe", throwOnError: true)!;
        var tuple = ((int CharParsed, int Utf8Parsed, string LiteralFmt, string SpanFmt))probe.GetMethod("Execute")!.Invoke(null, null)!;
        Assert.Equal(777, tuple.CharParsed);
        Assert.Equal(888, tuple.Utf8Parsed);
        Assert.Equal("0777", tuple.LiteralFmt);
        Assert.Equal("0888", tuple.SpanFmt);
    }
}
