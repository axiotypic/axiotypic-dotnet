// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Values.Generators.Tests;

public sealed class EqualityDiagnosticTests
{
    private const string SelfEquality = "public bool Equals(Sample other) => _value % 10 == other._value % 10;";
    private const string ExplicitEquality = "bool IEquatable<Sample>.Equals(Sample other) => _value % 10 == other._value % 10;";
    private const string ObjectEquality = "public override bool Equals(object? obj) => obj is Sample other && _value % 10 == other._value % 10;";
    private const string HashCode = "public override int GetHashCode() => _value % 10;";

    [Theory]
    [InlineData("Equatable", SelfEquality)]
    [InlineData("Comparable", SelfEquality)]
    [InlineData("Addable", SelfEquality)]
    [InlineData("Divisible", SelfEquality)]
    [InlineData("Equatable", ExplicitEquality)]
    [InlineData("Equatable", ObjectEquality)]
    [InlineData("Equatable", ObjectEquality + SelfEquality)]
    [InlineData("Equatable", SelfEquality + "public int GetHashCode(int seed) => seed;")]
    [InlineData("Equatable", SelfEquality + "public int GetHashCode<T>() => 0;")]
    public void Warns_about_declared_equality_that_keeps_the_generated_hash_code(string kind, string members)
    {
        var result = Generate(GetSource(members, kind));

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0009", diagnostic.Id);
        Assert.False(diagnostic.IsSuppressed);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("'Sample'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("return _value.GetHashCode();", result.NewCompilation.SyntaxTrees.Last().ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SelfEquality)]
    [InlineData(ExplicitEquality)]
    [InlineData(ObjectEquality)]
    public void Warns_when_the_declared_hash_code_hides_the_one_that_collections_call(string equality)
    {
        var result = Generate(GetSource(equality + "public new int GetHashCode() => _value % 10;"));

        Assert.Equal("AXVG0009", Assert.Single(result.Diagnostics).Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData(HashCode)]
    [InlineData(SelfEquality + HashCode)]
    [InlineData(ExplicitEquality + HashCode)]
    [InlineData(ObjectEquality + HashCode)]
    [InlineData(ObjectEquality + SelfEquality + HashCode)]
    [InlineData("public new bool Equals(object? obj) => obj is Sample other && _value % 10 == other._value % 10;")]
    [InlineData("public bool Equals(int other) => _value == other;")]
    [InlineData("public bool Equals(string? other) => ToString() == other;")]
    [InlineData("public bool Equals(in Sample other) => _value == other._value;")]
    [InlineData("public bool Equals(Sample other, int divisor) => _value % divisor == other._value % divisor;")]
    [InlineData("public static bool Equals(Sample left, Sample right) => left._value == right._value;")]
    [InlineData("bool IMatcher.Equals(Sample other) => _value % 10 == other._value % 10;", ", IMatcher")]
    [InlineData("bool IEquatable<object>.Equals(object? other) => other is int number && number == _value;", ", IEquatable<object>")]
    public void Accepts_generated_equality_and_declared_hash_codes(string members, string interfaces = "")
    {
        Assert.Empty(Generate(GetSource(members, interfaces: interfaces)).Diagnostics);
    }

    [Theory]
    [InlineData(SelfEquality)]
    [InlineData(ExplicitEquality)]
    [InlineData(ObjectEquality)]
    public void Points_to_the_declared_method_in_another_partial_declaration(string member)
    {
        var part = "namespace Members; using System; public readonly partial struct Sample { " + member + " }";

        var diagnostic = Assert.Single(Generate(GetSource(""), part).Diagnostics);

        Assert.Equal("AXVG0009", diagnostic.Id);
        Assert.Equal("1.cs", diagnostic.Location.SourceTree?.FilePath);
        Assert.Equal(part.IndexOf("Equals(", StringComparison.Ordinal), diagnostic.Location.SourceSpan.Start);
        Assert.Equal("Equals".Length, diagnostic.Location.SourceSpan.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Points_to_the_declaring_file_when_files_share_a_path(bool suppress)
    {
        var part = "namespace Members; public readonly partial struct Sample {\n"
            + (suppress ? "#pragma warning disable AXVG0009\n" : "") + SelfEquality + "\n}";
        var trees = new[] { GetSource(""), part }.Select(static file => CSharpSyntaxTree.ParseText(file)).ToArray();
        var compilation = CompilationHelper.CreateCompilation("").RemoveAllSyntaxTrees().AddSyntaxTrees(trees);

        var diagnostic = Assert.Single(CompilationHelper.RunValuesSourceGenerator(compilation).Diagnostics);

        Assert.Same(trees[1], diagnostic.Location.SourceTree);
        Assert.Equal(part.IndexOf("Equals(", StringComparison.Ordinal), diagnostic.Location.SourceSpan.Start);
        Assert.Equal(suppress, diagnostic.IsSuppressed);
    }

    [Fact]
    public void Prefers_the_typed_method_that_hash_collections_call()
    {
        var source = GetSource(ObjectEquality + SelfEquality);

        var diagnostic = Assert.Single(Generate(source).Diagnostics);

        Assert.Equal(source.IndexOf(SelfEquality, StringComparison.Ordinal) + "public bool ".Length, diagnostic.Location.SourceSpan.Start);
    }

    [Fact]
    public void Accepts_a_hash_code_in_another_partial_declaration()
    {
        var part = "namespace Members; public readonly partial struct Sample { " + HashCode + " }";

        Assert.Empty(Generate(GetSource(SelfEquality), part).Diagnostics);
    }

    [Fact]
    public void Reports_equality_and_other_problems_together()
    {
        var source = GetSource(SelfEquality, "Addable", ", INegatableValue<Sample>")
            .Replace("<Sample, int>", "<Sample, uint>", StringComparison.Ordinal)
            .Replace("IsValidValue(int value)", "IsValidValue(uint value)", StringComparison.Ordinal);

        Assert.Equal(["AXVG0008", "AXVG0009"], Generate(source).Diagnostics.Select(static diagnostic => diagnostic.Id).Order());
    }

    [Fact]
    public void Can_be_suppressed_where_the_method_is_declared()
    {
        var source = GetSource("\n#pragma warning disable AXVG0009\n" + SelfEquality + "\n#pragma warning restore AXVG0009\n");

        // The driver marks a suppressed diagnostic, and the compiler then leaves it out.
        Assert.True(Assert.Single(Generate(source).Diagnostics).IsSuppressed);
    }

    private static string GetSource(string members, string kind = "Equatable", string interfaces = "")
    {
        return $$"""
            using System;
            using Axiotypic.Values;

            namespace Members;

            #nullable enable

            public interface IMatcher
            {
                bool Equals(Sample other);
            }

            [{{kind}}Value(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : I{{kind}}Value<Sample, int>{{interfaces}}
            {
                {{(kind is "Addable" or "Divisible" ? "public static Sample Zero => default;" : "")}}

                public static bool IsValidValue(int value) => true;

                {{members}}
            }
            """;
    }

    /// <summary>
    /// Runs the generator over files named by their position, so a test can tell which one a diagnostic names.
    /// </summary>
    private static SourceGenerationResult Generate(params string[] files)
    {
        var trees = files.Select(static (file, index) => CSharpSyntaxTree.ParseText(file, path: $"{index}.cs"));
        var compilation = CompilationHelper.CreateCompilation("").RemoveAllSyntaxTrees().AddSyntaxTrees(trees);

        return CompilationHelper.RunValuesSourceGenerator(compilation);
    }
}
