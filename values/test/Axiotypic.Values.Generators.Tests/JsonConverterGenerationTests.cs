// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

public sealed class JsonConverterGenerationTests : ValueTypeGenerationTests
{
    private const string JsonConverterAttribute = "System.Text.Json.Serialization.JsonConverterAttribute";

    public JsonConverterGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    /// <summary>
    /// Each row gives the underlying type, JSON form, UTF-8 support and expected converter.
    /// </summary>
    public static TheoryData<string, string, bool, string> Converters => new()
    {
        { "ulong", "Number", true, "JsonUInt64ValueConverter<Shapes.Wrapper>" },
        { "int", "Number", false, "JsonInt32ValueConverter<Shapes.Wrapper>" },
        { "byte", "Number", true, "JsonByteValueConverter<Shapes.Wrapper>" },
        { "decimal", "Number", true, "JsonDecimalValueConverter<Shapes.Wrapper>" },
        { "ushort", "Number", false, "JsonUInt16ValueConverter<Shapes.Wrapper>" },
        { "uint", "Number", true, "JsonUInt32ValueConverter<Shapes.Wrapper>" },
        { "sbyte", "Number", false, "JsonSByteValueConverter<Shapes.Wrapper>" },
        { "short", "Number", true, "JsonInt16ValueConverter<Shapes.Wrapper>" },
        { "long", "Number", false, "JsonInt64ValueConverter<Shapes.Wrapper>" },
        { "float", "Number", true, "JsonSingleValueConverter<Shapes.Wrapper>" },
        { "double", "Number", false, "JsonDoubleValueConverter<Shapes.Wrapper>" },
        { "byte", "String", true, "JsonUtf8SpanSerializableValueConverter<Shapes.Wrapper, byte>" },
        { "long", "String", true, "JsonUtf8SpanSerializableValueConverter<Shapes.Wrapper, long>" },
        { "short", "String", false, "JsonSpanSerializableValueConverter<Shapes.Wrapper, short>" },
        { "Axiotypic.Values.Primitives.AsciiString", "String", true, "JsonUtf8SpanSerializableValueConverter<Shapes.Wrapper, Axiotypic.Values.Primitives.AsciiString>" },
        { "Axiotypic.Values.Primitives.AsciiString", "String", false, "JsonSpanSerializableValueConverter<Shapes.Wrapper, Axiotypic.Values.Primitives.AsciiString>" },
        { "Axiotypic.Values.Primitives.CharSequence", "String", false, "JsonSpanSerializableValueConverter<Shapes.Wrapper, Axiotypic.Values.Primitives.CharSequence>" },
    };

    [Theory]
    [MemberData(nameof(Converters))]
    public void Attaches_the_converter_for_the_requested_json_form(
        string underlying, string json, bool utf8, string expectedConverter)
    {
        var result = Run(Wrapper(underlying, $"Json = ValueJson.{json}", utf8));

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);

        var converter = GetJsonConverter(result.NewCompilation);
        Assert.NotNull(converter);
        Assert.Equal("Axiotypic.Values.Text.Json.Serialization." + expectedConverter, converter.ToDisplayString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Json = ValueJson.None")]
    public void Attaches_no_converter_unless_asked(string setting)
    {
        var result = Run(Wrapper("int", setting, utf8: false));

        AssertDiagnosticsCount(0, result.Diagnostics);
        Assert.Null(GetJsonConverter(result.NewCompilation));
    }

    [Theory]
    [InlineData("Axiotypic.Values.Primitives.AsciiString", "Json = ValueJson.Number", "Json = Number needs a numeric underlying type")]
    [InlineData("int", "Json = (ValueJson)7", "Json = 7 is not a ValueJson member")]
    public void Reports_a_setting_it_cannot_satisfy(string underlying, string setting, string reason)
    {
        var result = Run(Wrapper(underlying, setting, utf8: true));

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0003", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(reason, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.Null(GetJsonConverter(result.NewCompilation));
    }

    [Fact]
    public void Inherited_utf8_contract_enables_utf8_members_and_converter()
    {
        var result = Run("""
            using Axiotypic.Values;
            using Axiotypic.Values.Primitives;

            namespace Shapes;

            public interface ICode<T> : IEquatableValue<T, int>, IUtf8SpanSerializable<T> where T : struct, ICode<T>;

            [EquatableValue(Json = ValueJson.String, MaxSerializedCharLength = 11)]
            public readonly partial struct Wrapper : ICode<Wrapper>
            {
                public static int MaxSerializedByteLength => 11;
                public static bool IsValidValue(int value) => true;
            }
            """);

        Assert.Empty(result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);
        Assert.Equal("JsonUtf8SpanSerializableValueConverter", GetJsonConverter(result.NewCompilation)?.Name);
    }

    [Fact]
    public void Unrelated_utf8_interface_does_not_enable_utf8_generation()
    {
        var source = Wrapper("int", "Json = ValueJson.String", utf8: true) + """

            public interface IUtf8SpanSerializable<T>;
            """;

        var result = Run(source);

        Assert.Empty(result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);
        Assert.Equal("JsonSpanSerializableValueConverter", GetJsonConverter(result.NewCompilation)?.Name);
    }

    [Fact]
    public void Reports_a_value_type_nested_in_a_generic_type()
    {
        var result = Run("""
            using Axiotypic.Values;

            namespace Shapes;

            public partial class Outer<T>
            {
                [EquatableValue(Json = ValueJson.Number, MaxSerializedCharLength = 11)]
                public readonly partial struct Wrapper : IEquatableValue<Wrapper, int>
                {
                    public static bool IsValidValue(int value) => true;
                }
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0003", diagnostic.Id);
        Assert.Contains("nested in a generic type", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_a_hand_written_attribute_and_names_the_one_it_would_generate()
    {
        var source = Wrapper("int", "Json = ValueJson.Number", utf8: false).Replace(
            "[EquatableValue(",
            "[System.Text.Json.Serialization.JsonConverter(typeof(Axiotypic.Values.Text.Json.Serialization.JsonInt32ValueConverter<Wrapper>))]\n[EquatableValue(",
            StringComparison.Ordinal);

        var result = Run(source);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0004", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("JsonInt32ValueConverter<Wrapper>", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);
        Assert.NotNull(GetJsonConverter(result.NewCompilation));
    }

    [Fact]
    public void Keeps_a_hand_written_attribute_derived_from_JsonConverterAttribute()
    {
        // System.Text.Json counts a derived attribute as a JsonConverterAttribute, and refuses a type with two.
        var source = Wrapper("int", "Json = ValueJson.Number", utf8: false).Replace(
            "[EquatableValue(",
            "[Int32Converter]\n[EquatableValue(",
            StringComparison.Ordinal) + """

            public sealed class Int32ConverterAttribute()
                : System.Text.Json.Serialization.JsonConverterAttribute(typeof(Axiotypic.Values.Text.Json.Serialization.JsonInt32ValueConverter<Wrapper>));
            """;

        var result = Run(source);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0004", diagnostic.Id);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);
        Assert.Null(GetJsonConverter(result.NewCompilation));
    }

    [Fact]
    public void Warns_when_System_Text_Json_source_generation_in_the_project_cannot_see_the_attribute()
    {
        var source = Wrapper("int", "Json = ValueJson.Number", utf8: false) + """

            [System.Text.Json.Serialization.JsonSerializable(typeof(Wrapper))]
            internal partial class WrapperJsonContext;
            """;

        var result = Run(source);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0005", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.NotNull(GetJsonConverter(result.NewCompilation));
    }

    [Fact]
    public void Does_not_warn_about_a_context_when_no_type_asks_for_a_converter()
    {
        var source = Wrapper("int", string.Empty, utf8: false) + """

            [System.Text.Json.Serialization.JsonSerializable(typeof(Wrapper))]
            internal partial class WrapperJsonContext;
            """;

        var result = Run(source);

        AssertDiagnosticsCount(0, result.Diagnostics);
    }

    [Fact]
    public void An_edit_that_only_moves_the_type_reuses_its_generated_source()
    {
        var token = TestContext.Current.CancellationToken;
        var source = Wrapper("int", "Json = ValueJson.Number", utf8: false);
        var compilation = CompilationHelper.CreateCompilation(source, CompilationHelper.JsonReferences);
        var driver = CompilationHelper.CreateValuesSourceGeneratorDriver().RunGenerators(compilation, token);

        var tree = Assert.Single(compilation.SyntaxTrees);
        var moved = compilation.ReplaceSyntaxTree(tree, Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            "// A comment above the type.\n" + source, cancellationToken: token));
        var result = driver.RunGenerators(moved, token).GetRunResult().Results.Single();

        _ = Assert.Single(result.GeneratedSources);
        Assert.DoesNotContain(
            result.TrackedOutputSteps.SelectMany(static steps => steps.Value).SelectMany(static step => step.Outputs),
            static output => output.Reason is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New);
    }

    private static string Wrapper(string underlying, string setting, bool utf8)
    {
        var settings = string.IsNullOrEmpty(setting) ? "MaxSerializedCharLength = 64" : setting + ", MaxSerializedCharLength = 64";
        var utf8Interface = utf8 ? ", IUtf8SpanSerializable<Wrapper>" : string.Empty;
        var utf8Length = utf8 ? "public static int MaxSerializedByteLength => 64;" : string.Empty;
        return $$"""
            using Axiotypic.Values.Primitives;
            using Axiotypic.Values;

            namespace Shapes;

            [EquatableValue({{settings}})]
            public readonly partial struct Wrapper : IEquatableValue<Wrapper, {{underlying}}>{{utf8Interface}}
            {
                {{utf8Length}}

                public static bool IsValidValue({{underlying}} value) => true;
            }
            """;
    }

    private static SourceGenerationResult Run(string source)
    {
        var compilation = CompilationHelper.CreateCompilation(source, CompilationHelper.JsonReferences);
        return CompilationHelper.RunValuesSourceGenerator(compilation);
    }

    private static INamedTypeSymbol? GetJsonConverter(Compilation compilation)
    {
        var wrapper = compilation.GetTypeByMetadataName("Shapes.Wrapper")
            ?? compilation.GetTypeByMetadataName("Shapes.Outer`1+Wrapper");
        Assert.NotNull(wrapper);

        var attribute = wrapper.GetAttributes()
            .SingleOrDefault(static attribute => attribute.AttributeClass?.ToDisplayString() == JsonConverterAttribute);
        return attribute?.ConstructorArguments[0].Value as INamedTypeSymbol;
    }

    private static IEnumerable<Diagnostic> Errors(Compilation compilation)
    {
        return compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }
}
