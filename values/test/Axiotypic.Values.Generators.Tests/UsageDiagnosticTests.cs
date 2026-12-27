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
