// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Tests;

public sealed class UsageDiagnosticTests
{
    [Theory]
    [InlineData("Addable", "byte")]
    [InlineData("Divisible", "uint")]
    public void Unsigned_operators_cannot_advertise_negation(string kind, string underlyingType)
    {
        var compilation = CompilationHelper.CreateCompilation($$"""
            using Axiotypic.Values;

            [{{kind}}Value(MaxSerializedCharLength = 10)]
            public readonly partial struct Count : I{{kind}}Value<Count, {{underlyingType}}>, INegatableValue<Count>
            {
                public static Count Zero => default;
                public static bool IsValidValue({{underlyingType}} value) => true;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0008", diagnostic.Id);
        Assert.Contains("INegatableValue<Count>", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.True(diagnostic.Location.IsInSource);
    }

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

    [Theory]
    [InlineData("ComparableValue", "IEquatableValue<Invalid, int>", "IComparableValue")]
    [InlineData("EquatableValue", "IEquatableValue<Label, Axiotypic.CharSequence>", "IEquatableValue")]
    [InlineData("AddableValue", "Other.IAddableValue<Invalid, int>", "IAddableValue")]
    public void Marker_requires_its_own_interface_for_the_annotated_type(string marker, string contract, string expected)
    {
        var compilation = CompilationHelper.CreateCompilation(
            $$"""
            using Axiotypic.Values;
            namespace Other { public interface IAddableValue<TSelf, T> {} }

            [{{marker}}]
            public readonly partial struct Invalid : {{contract}} {}
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0002", diagnostic.Id);
        Assert.Contains(expected, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Single(result.NewCompilation.SyntaxTrees);
    }

    [Theory]
    [InlineData("public readonly partial record struct Invalid : IEquatableValue<Invalid, int>;", "'Invalid': it must be a struct, not a record struct")]
    [InlineData("public readonly partial struct Invalid<T> : IEquatableValue<Invalid<T>, int>;", "'Invalid': it must not be generic")]
    [InlineData("public readonly struct Invalid : IEquatableValue<Invalid, int>;", "'Invalid': the struct must be partial")]
    [InlineData("file readonly partial struct Invalid : IEquatableValue<Invalid, int>;", "'Invalid': 'Invalid' must not be file-local")]
    public void Reports_a_value_type_it_cannot_complete(string declaration, string reason)
    {
        AssertCannotComplete("[EquatableValue] " + declaration, reason);
    }

    [Fact]
    public void Reports_a_value_type_inside_a_non_partial_type()
    {
        AssertCannotComplete(
            "class Outer { partial class Inner { [EquatableValue] public readonly partial struct Invalid : IEquatableValue<Invalid, int>; } }",
            "'Invalid': its containing type 'Outer' must be partial");
    }

    [Fact]
    public void Reports_a_value_type_in_a_file_local_type()
    {
        AssertCannotComplete(
            "file partial class Outer { [EquatableValue] public readonly partial struct Invalid : IEquatableValue<Invalid, int>; }",
            "'Invalid': 'Outer' must not be file-local");
    }

    private static void AssertCannotComplete(string declaration, string reason)
    {
        var compilation = CompilationHelper.CreateCompilation("using Axiotypic.Values; " + declaration);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0007", diagnostic.Id);
        Assert.Contains(reason, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.Single(result.NewCompilation.SyntaxTrees);
    }

    private const string OwnFormatter =
        "public bool TryFormat(Span<char> text, out int written, ReadOnlySpan<char> format, IFormatProvider provider) => throw null;";

    private const string OwnParser =
        "public static bool TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Moment result) => throw null;";

    private const string OwnUtf8Parser = """
        public static int MaxSerializedByteLength => 33;
        public static Moment Parse(ReadOnlySpan<byte> text, IFormatProvider provider) => throw null;
        public static bool TryParse(ReadOnlySpan<byte> text, IFormatProvider provider, out Moment result) => throw null;
        """;

    [Theory]
    [InlineData("DateTime", "fractions of a second and the Kind")]
    [InlineData("DateTimeOffset", "fractions of a second")]
    [InlineData("TimeOnly", "seconds and fractions of a second")]
    public void Default_text_that_loses_data_is_an_error(string underlyingType, string lost)
    {
        const string Formatter = "TryFormat(Span<char>, out int, ReadOnlySpan<char>, IFormatProvider)";
        const string Parser = "TryParse(ReadOnlySpan<char>, IFormatProvider, out Moment)";

        AssertLosesData("", $"declare {Formatter} and {Parser}, because the default text of '{underlyingType}' loses {lost}");
        AssertLosesData(OwnFormatter, $"declare {Parser}, because");
        AssertLosesData(OwnParser, $"declare {Formatter}, because");

        // The generator would still write the members for characters that the JSON converter calls.
        AssertLosesData("""
            public string ToString(string format, IFormatProvider provider) => throw null;
            public static bool TryParse(string text, IFormatProvider provider, out Moment result) => throw null;
            """, $"declare {Formatter} and {Parser}, because");

        // The type cannot parse UTF-8, but the generator would write its default text as UTF-8.
        AssertLosesData(OwnFormatter + OwnParser + OwnUtf8Parser,
            "declare TryFormat(Span<byte>, out int, ReadOnlySpan<char>, IFormatProvider), because", ", IUtf8SpanSerializable<Moment>");

        void AssertLosesData(string members, string expected, string contract = "")
        {
            var diagnostic = Assert.Single(RunMoment("Comparable", underlyingType, members, contract).Diagnostics);
            Assert.Equal("AXVG0010", diagnostic.Id);
            Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Contains("'Moment' must " + expected, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            Assert.True(diagnostic.Location.IsInSource);
        }
    }

    [Theory]
    [InlineData("DateTime")]
    [InlineData("DateTimeOffset")]
    [InlineData("TimeOnly")]
    public void A_type_that_writes_and_reads_its_own_text_compiles(string underlyingType)
    {
        AssertCompiles(RunMoment("Equatable", underlyingType, OwnFormatter + OwnParser));
        AssertCompiles(RunMoment("Equatable", underlyingType, """
            bool ISpanFormattable.TryFormat(Span<char> text, out int written, ReadOnlySpan<char> format, IFormatProvider provider)
                => throw null;
            static bool ISpanParsable<Moment>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Moment result)
                => throw null;
            static Moment ISpanParsable<Moment>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => throw null;
            """));
        AssertCompiles(RunMoment("Comparable", underlyingType, OwnFormatter + OwnParser + OwnUtf8Parser + """
            public bool TryFormat(Span<byte> text, out int written, ReadOnlySpan<char> format, IFormatProvider provider) => throw null;
            """, ", IUtf8SpanSerializable<Moment>"));
    }

    [Theory]
    [InlineData("Comparable", "Guid")]
    [InlineData("Comparable", "DateOnly")]
    [InlineData("Comparable", "TimeSpan")]
    [InlineData("Comparable", "System.Text.Rune")]
    [InlineData("Equatable", "System.Net.IPNetwork")]
    public void A_type_whose_default_text_keeps_the_whole_value_needs_no_members(string kind, string underlyingType)
    {
        AssertCompiles(RunMoment(kind, underlyingType, ""));
    }

    [Theory]
    [InlineData("Comparable", "TimeOnly", "", "AXVG0010")]
    [InlineData("Addable", "uint", ", INegatableValue<Moment>", "AXVG0008")]
    public void A_warning_about_the_json_converter_does_not_hide_an_error(
        string kind, string underlyingType, string contract, string error)
    {
        var compilation = CompilationHelper.CreateCompilation(
            $$"""
            using System;
            using System.Text.Json.Serialization;
            using Axiotypic.Values;
            using Axiotypic.Values.Text.Json.Serialization;

            [JsonConverter(typeof(JsonSpanSerializableValueConverter<Moment, {{underlyingType}}>))]
            [{{kind}}Value(Json = ValueJson.String, MaxSerializedCharLength = 64)]
            public readonly partial struct Moment : I{{kind}}Value<Moment, {{underlyingType}}>{{contract}}
            {
                public static Moment Zero => default;
                public static bool IsValidValue({{underlyingType}} value) => true;
            }
            """,
            CompilationHelper.JsonReferences);

        var ids = CompilationHelper.RunValuesSourceGenerator(compilation).Diagnostics.Select(static diagnostic => diagnostic.Id);

        Assert.Equal(["AXVG0004", error], ids.Order());
    }

    [Theory]
    [InlineData("struct, IEquatable<T>, ISpanParsable<T>, ISpanFormattable", "'DateOnly' or 'DateTime' or 'DateTimeOffset' or 'TimeOnly'")]
    [InlineData("IEquatable<T>, ISpanParsable<T>, ISpanFormattable", "'DateOnly' or 'DateTime' or 'DateTimeOffset' or 'TimeOnly'")]
    [InlineData("struct, IEquatable<T>, ISpanParsable<T>, ISpanFormattable, ISerializable", "'DateTime' or 'DateTimeOffset'")]
    [InlineData("struct, IEquatable<T>, ISpanParsable<T>, ISpanFormattable, ISubtractionOperators<T, T, TOther>", "'DateOnly' or 'DateTime' or 'DateTimeOffset' or 'TimeOnly'")]
    public void Default_text_of_a_type_parameter_that_can_be_a_date_or_a_time_is_an_error(string constraints, string types)
    {
        var diagnostic = Assert.Single(RunNested(constraints, "").Diagnostics);

        Assert.Equal("AXVG0010", diagnostic.Id);
        Assert.Contains($"because 'T' can be {types}, whose", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        AssertCompiles(RunNested(constraints, OwnFormatter + OwnParser));
    }

    [Theory]
    [InlineData("struct, INumber<T>")]
    [InlineData("class, IEquatable<T>, ISpanParsable<T>, ISpanFormattable")]
    // Earlier versions needed this constraint, which the date and time types do not meet.
    [InlineData("struct, IEquatable<T>, ISpanParsable<T>, ISpanFormattable, IEqualityOperators<T, T, bool>")]
    public void A_type_parameter_that_cannot_be_a_date_or_a_time_needs_no_members(string constraints)
    {
        AssertCompiles(RunNested(constraints, ""));
    }

    private static SourceGenerationResult RunNested(string constraints, string members)
    {
        return CompilationHelper.RunValuesSourceGenerator(CompilationHelper.CreateCompilation(
            $$"""
            using System;
            using System.Numerics;
            using System.Runtime.Serialization;
            using Axiotypic.Values;

            public partial class Outer<T, TOther> where T : {{constraints}}
            {
                [EquatableValue(MaxSerializedCharLength = 64)]
                public readonly partial struct Moment : IEquatableValue<Moment, T>
                {
                    public static bool IsValidValue(T value) => true;
                    {{members}}
                }
            }
            """));
    }

    private static SourceGenerationResult RunMoment(string kind, string underlyingType, string members, string contract = "")
    {
        return CompilationHelper.RunValuesSourceGenerator(CompilationHelper.CreateCompilation(
            $$"""
            using System;
            using Axiotypic;
            using Axiotypic.Values;

            [{{kind}}Value(MaxSerializedCharLength = 64)]
            public readonly partial struct Moment : I{{kind}}Value<Moment, {{underlyingType}}>{{contract}}
            {
                public static bool IsValidValue({{underlyingType}} value) => true;
                {{members}}
            }
            """,
            [Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(System.Net.IPNetwork).Assembly.Location)]));
    }

    private static void AssertCompiles(SourceGenerationResult result)
    {
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
    }

    [Fact]
    public void Reports_conflicting_markers_on_partial_declarations_only_once()
    {
        var compilation = CompilationHelper.CreateCompilation(
            """
            using Axiotypic.Values;
            [EquatableValue] public readonly partial struct Invalid {}
            [ComparableValue] public readonly partial struct Invalid {}
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Equal("AXVG0001", Assert.Single(result.Diagnostics).Id);
        Assert.Single(result.NewCompilation.SyntaxTrees);
    }
}
