// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Linq.Expressions;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Values.Generators.Tests;

/// <summary>
/// Runs the EF Core converter generator against a stand-in for EF Core's <c>ValueConverter</c>.
/// No test here compiles the generated converters against EF Core itself.
/// </summary>
public sealed class EfCoreValueConverterGenerationTests : ValueTypeGenerationTests
{
    private const string ValueConverterStandIn = """
        namespace Microsoft.EntityFrameworkCore.Storage.ValueConversion
        {
            public class ValueConverter<TModel, TProvider>
            {
                public ValueConverter(
                    System.Linq.Expressions.Expression<System.Func<TModel, TProvider>> convertToProviderExpression,
                    System.Linq.Expressions.Expression<System.Func<TProvider, TModel>> convertFromProviderExpression)
                {
                    ConvertToProviderExpression = convertToProviderExpression;
                    ConvertFromProviderExpression = convertFromProviderExpression;
                }

                public System.Linq.Expressions.Expression<System.Func<TModel, TProvider>> ConvertToProviderExpression { get; }

                public System.Linq.Expressions.Expression<System.Func<TProvider, TModel>> ConvertFromProviderExpression { get; }
            }
        }
        """;

    private const string ValueTypes = """
        namespace Stored
        {
            using Axiotypic;
            using Axiotypic.Values;

            [ComparableValue]
            public readonly partial struct Slug : IComparableValue<Slug, AsciiString>, IUtf8SpanSerializable<Slug>
            {
                public static int MaxSerializedCharLength => 32;

                public static int MaxSerializedByteLength => 32;

                public static bool IsValidValue(AsciiString value) => value.Length is > 0 and <= 32;
            }

            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Level : IEquatableValue<Level, int>
            {
                public static bool IsValidValue(int value) => value is >= 1 and <= 40_000;
            }

            [EquatableValue(MaxSerializedCharLength = 20)]
            public readonly partial struct HashId : IEquatableValue<HashId, ulong>
            {
                public static bool IsValidValue(ulong value) => value != 0;
            }

            [EquatableValue(MaxSerializedCharLength = 1)]
            public readonly partial struct Flag : IEquatableValue<Flag, byte>
            {
                public static bool IsValidValue(byte value) => value < 2;

                public static implicit operator bool(Flag value) => (byte)value == 1;

                public static implicit operator Flag(bool value) => FromValue(value ? (byte)1 : (byte)0);
            }

            [EquatableValue(MaxSerializedCharLength = 31)]
            public readonly partial struct Price : IEquatableValue<Price, decimal>
            {
                public static bool IsValidValue(decimal value) => value > 0;
            }
        }

        [Axiotypic.Values.EquatableValue(MaxSerializedCharLength = 11)]
        public readonly partial struct GlobalAmount : Axiotypic.Values.IEquatableValue<GlobalAmount, int>
        {
            public static bool IsValidValue(int value) => value > 0;
        }
        """;

    public EfCoreValueConverterGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    [Fact]
    public void Formats_and_parses_a_string_store_with_the_invariant_culture()
    {
        var converter = Generate("[EfCoreValueConverter<Slug, string>] public sealed partial class SlugToStringConverter;");

        var slug = Invoke(converter, "FromStore", "a-slug");
        Assert.Equal("a-slug", Invoke(converter, "ToStore", slug));
        AssertExpressionsCallTheStaticMethods(converter);
        Assert.IsType<FormatException>(Unwrap(() => Invoke(converter, "FromStore", "")));
    }

    [Fact]
    public void Stores_the_underlying_value_and_validates_it_on_read()
    {
        var converter = Generate("[EfCoreValueConverter<Level, int>] public sealed partial class LevelToInt32Converter;");

        Assert.Equal(7, Invoke(converter, "ToStore", Invoke(converter, "FromStore", 7)));
        Assert.IsType<ArgumentOutOfRangeException>(Unwrap(() => Invoke(converter, "FromStore", 0)));
    }

    [Theory]
    [InlineData("Slug", "string", typeof(FormatException))]
    [InlineData("Level", "int", typeof(ArgumentOutOfRangeException))]
    [InlineData("Level", "short", typeof(ArgumentOutOfRangeException))]
    [InlineData("Level", "string", typeof(FormatException))]
    [InlineData("HashId", "long", typeof(ArgumentOutOfRangeException))]
    public void Refuses_to_store_a_default_that_it_could_not_read(string value, string store, Type readError)
    {
        var converter = Generate($"[EfCoreValueConverter<{value}, {store}>] public sealed partial class Converter;");

        var uninitialized = Activator.CreateInstance(GetValueType(converter, value))!;
        var exception = Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(converter, "ToStore", uninitialized)));
        Assert.Contains($"Cannot store this {value},", exception.Message, StringComparison.Ordinal);
        Assert.IsType(readError, exception.InnerException);
    }

    [Fact]
    public void Refuses_a_default_that_only_the_wrapped_type_rejects()
    {
        var converter = Generate("""
            [EquatableValue(MaxSerializedCharLength = 100)]
            public readonly partial struct Category : IEquatableValue<Category, Tag>
            {
                public static bool IsValidValue(Tag value) => true;
            }

            [EfCoreValueConverter<Category, string>]
            public sealed partial class Converter;
            """);

        var uninitialized = Activator.CreateInstance(GetValueType(converter, "Storage.Category"))!;
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(converter, "ToStore", uninitialized)));
        Assert.Equal("a-tag", Invoke(converter, "ToStore", Invoke(converter, "FromStore", "a-tag")));
    }

    [Fact]
    public void Refuses_a_value_that_becomes_unreadable_when_it_loses_its_fraction()
    {
        var converter = Generate("[EfCoreValueConverter<Price, int>] public sealed partial class Converter;");
        var fromValue = GetValueType(converter, "Price").GetMethod("FromValue")!;

        var half = fromValue.Invoke(null, [0.5m])!;
        var exception = Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(converter, "ToStore", half)));
        Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);

        Assert.Equal(1, Invoke(converter, "ToStore", fromValue.Invoke(null, [1.99m])!));
    }

    [Fact]
    public void Converts_a_value_type_in_the_global_namespace()
    {
        var converter = Generate("[EfCoreValueConverter<GlobalAmount, int>] public sealed partial class Converter;");

        Assert.Equal(7, Invoke(converter, "ToStore", Invoke(converter, "FromStore", 7)));
        var uninitialized = Activator.CreateInstance(converter.Assembly.GetType("GlobalAmount", throwOnError: true)!)!;
        var exception = Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(converter, "ToStore", uninitialized)));
        Assert.Contains("Cannot store this GlobalAmount,", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Stores_a_rejected_default_that_the_type_can_read()
    {
        const string rank = """
            [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
            public readonly partial struct Rank : IEquatableValue<Rank, int>
            {
                public static bool IsValidValue(int value) => value > 0;

                public override string ToString() => ToString(null, null);

                public string ToString(string format, System.IFormatProvider provider) => _value == 0 ? "none" : _value.ToString(format, provider);

                public static bool TryParse(string s, System.IFormatProvider provider, out Rank result)
                {
                    result = default;
                    return s == "none" || (int.TryParse(s, provider, out var value) && TryFromValue(value, out result));
                }

                public static explicit operator long(Rank value) => value._value;

                public static explicit operator Rank(long value) => value == 0 ? default : FromValue((int)value);
            }

            """;

        var text = Generate(rank + "[EfCoreValueConverter<Rank, string>] public sealed partial class Converter;");
        var none = Invoke(text, "FromStore", "none");
        Assert.Equal("none", Invoke(text, "ToStore", none));
        Assert.Equal("4", Invoke(text, "ToStore", Invoke(text, "FromStore", "4")));

        var number = Generate(rank + "[EfCoreValueConverter<Rank, long>] public sealed partial class Converter;");
        none = Invoke(number, "FromStore", 0L);
        Assert.Equal(0L, Invoke(number, "ToStore", none));
    }

    [Fact]
    public void Refuses_a_null_reference_without_validating_it()
    {
        var converter = Generate("""
            using System;

            public readonly record struct Name(string Text) : IValue<Name, string>
            {
                public static int MaxSerializedCharLength => 10;
                public static bool IsValidValue(string value) => value.Length > 0;
                public static bool TryFromValue(string value, out Name result)
                {
                    result = IsValidValue(value) ? new Name(value) : default;
                    return IsValidValue(value);
                }

                static string Axiotypic.IConvertibleTo<Name, string>.ConvertTo(Name value) => value.Text;
                static explicit Axiotypic.ITryConvertibleFrom<Name, string>.operator Name(string value) =>
                    TryFromValue(value, out var result) ? result : throw new ArgumentOutOfRangeException(nameof(value));

                public string ToString(string format, IFormatProvider provider) => Text;
                public bool TryFormat(Span<char> text, out int written, ReadOnlySpan<char> format, IFormatProvider provider)
                    => throw new NotSupportedException();
                public static Name Parse(string s, IFormatProvider provider) => new Name(s);
                public static Name Parse(ReadOnlySpan<char> s, IFormatProvider provider) => new Name(s.ToString());
                public static bool TryParse(string s, IFormatProvider provider, out Name result) => TryFromValue(s, out result);
                public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider provider, out Name result)
                    => TryFromValue(s.ToString(), out result);
            }

            [EfCoreValueConverter<Name, string>]
            public sealed partial class Converter;
            """);

        var uninitialized = Activator.CreateInstance(converter.Assembly.GetType("Stored.Storage.Name", throwOnError: true)!)!;
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(converter, "ToStore", uninitialized)));
        Assert.Equal("ada", Invoke(converter, "ToStore", Invoke(converter, "FromStore", "ada")));
    }

    [Theory]
    [InlineData("int", 42, -1)]
    [InlineData("short", (short)42, (short)-1)]
    public void Uses_the_interface_conversions_when_a_value_has_no_public_casts(string store, object valid, object invalid)
    {
        var converter = Generate($$"""
            using System;

            public readonly record struct Score(int Points) : IValue<Score, int>
            {
                public static int MaxSerializedCharLength => 10;
                public static bool IsValidValue(int value) => value >= 0;
                public static bool TryFromValue(int value, out Score result)
                {
                    result = IsValidValue(value) ? new Score(value) : default;
                    return IsValidValue(value);
                }

                static int Axiotypic.IConvertibleTo<Score, int>.ConvertTo(Score value) => value.Points;
                static explicit Axiotypic.ITryConvertibleFrom<Score, int>.operator Score(int value) =>
                    TryFromValue(value, out var result) ? result : throw new ArgumentOutOfRangeException(nameof(value));

                public string ToString(string format, IFormatProvider provider) => Points.ToString(format, provider);
                public bool TryFormat(Span<char> text, out int written, ReadOnlySpan<char> format, IFormatProvider provider)
                    => Points.TryFormat(text, out written, format, provider);
                public static Score Parse(string s, IFormatProvider provider) => Parse(s.AsSpan(), provider);
                public static Score Parse(ReadOnlySpan<char> s, IFormatProvider provider)
                    => TryParse(s, provider, out var value) ? value : throw new FormatException();
                public static bool TryParse(string s, IFormatProvider provider, out Score result)
                    => TryParse(s.AsSpan(), provider, out result);
                public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider provider, out Score result)
                {
                    result = default;
                    return int.TryParse(s, provider, out var points) && TryFromValue(points, out result);
                }
            }

            [EfCoreValueConverter<Score, {{store}}>]
            public sealed partial class ScoreConverter;
            """);

        Assert.Equal(valid, Invoke(converter, "ToStore", Invoke(converter, "FromStore", valid)));
        Assert.IsType<ArgumentOutOfRangeException>(Unwrap(() => Invoke(converter, "FromStore", invalid)));
    }

    [Fact]
    public void Keeps_every_bit_between_integers_of_the_same_size()
    {
        var converter = Generate("[EfCoreValueConverter<HashId, long>] public sealed partial class HashIdToInt64Converter;");

        var large = Invoke(converter, "FromStore", -1L);
        Assert.Equal(-1L, Invoke(converter, "ToStore", large));
        Assert.Equal(ulong.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture), large.ToString());
    }

    [Fact]
    public void Keeps_every_bit_between_native_integers()
    {
        AssertPreservesBits("nuint", "nint", nuint.MaxValue, (nint)(-1));
    }

    [Fact]
    public void Keeps_every_bit_between_128_bit_integers()
    {
        AssertPreservesBits("System.UInt128", "System.Int128", UInt128.MaxValue, (Int128)(-1));
    }

    [Theory]
    [InlineData("nuint")]
    [InlineData("System.UInt128")]
    public void Checks_conversions_from_a_different_integer_width(string underlying)
    {
        var converter = GenerateCounterConverter(underlying, "long");

        Assert.IsType<OverflowException>(Unwrap(() => Invoke(converter, "FromStore", -1L)));
    }

    [Fact]
    public void Checks_a_narrowing_conversion_for_overflow()
    {
        var converter = Generate("[EfCoreValueConverter<Level, short>] public sealed partial class LevelToInt16Converter;");

        Assert.Equal((short)40, Invoke(converter, "ToStore", Invoke(converter, "FromStore", (short)40)));

        var outOfRange = GetValueType(converter, "Level").GetMethod("FromValue")!.Invoke(null, [40_000])!;
        Assert.IsType<OverflowException>(Unwrap(() => Invoke(converter, "ToStore", outOfRange)));
    }

    [Fact]
    public void Uses_conversions_the_value_type_declares()
    {
        var converter = Generate("[EfCoreValueConverter<Flag, bool>] public sealed partial class FlagToBooleanConverter;");

        Assert.Equal(true, Invoke(converter, "ToStore", Invoke(converter, "FromStore", true)));
        Assert.Equal(false, Invoke(converter, "ToStore", Invoke(converter, "FromStore", false)));
    }

    [Fact]
    public void Generates_a_nested_converter()
    {
        var converter = Generate("""
            public static partial class Converters
            {
                [EfCoreValueConverter<Level, int>]
                internal sealed partial class LevelConverter;
            }
            """, "Stored.Storage.Converters+LevelConverter");

        Assert.Equal(3, Invoke(converter, "ToStore", Invoke(converter, "FromStore", 3)));
    }

    // The compiler reports CS0579 for the second attribute. The generator must not fail too and lose every converter.
    [Theory]
    [InlineData("int", false)]
    [InlineData("short", false)]
    [InlineData("int", true)]
    [InlineData("short", true)]
    public void A_repeated_attribute_does_not_break_other_converters(string secondStore, bool separateFiles)
    {
        var second = $"[EfCoreValueConverter<Level, {secondStore}>] public sealed partial class Repeated;";
        var result = Run($$"""
            [EfCoreValueConverter<Level, int>] public sealed partial class Repeated;
            {{(separateFiles ? "" : second)}}
            [EfCoreValueConverter<Level, int>] public sealed partial class Other;
            """, includeEfCore: true, secondFile: separateFiles ? second : "");

        AssertDiagnosticsCount(0, result.Diagnostics);
        var generated = result.NewCompilation.SyntaxTrees
            .Where(static tree => Path.GetFileName(tree.FilePath).StartsWith("Stored.Storage.", StringComparison.Ordinal))
            .Select(static tree => tree.ToString())
            .ToArray();
        Assert.Equal(2, generated.Length);
        _ = Assert.Single(generated, static source => source.Contains("partial class Other :", StringComparison.Ordinal));

        // The first attribute decides the store type.
        var repeated = Assert.Single(generated, static source => source.Contains("partial class Repeated :", StringComparison.Ordinal));
        Assert.Contains("public static int ToStore(", repeated, StringComparison.Ordinal);

        var error = Assert.Single(
            result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken),
            static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Equal("CS0579", error.Id);
    }

    [Fact]
    public void Containing_types_of_different_kinds_do_not_break_other_converters()
    {
        var result = Run("""
            public partial class Outer { [EfCoreValueConverter<Level, int>] public sealed partial class Nested; }
            public partial struct Outer { [EfCoreValueConverter<Level, int>] public sealed partial class Nested; }
            [EfCoreValueConverter<Level, int>] public sealed partial class Other;
            """, includeEfCore: true);

        AssertDiagnosticsCount(0, result.Diagnostics);
        var files = result.NewCompilation.SyntaxTrees.Select(static tree => Path.GetFileName(tree.FilePath)).ToArray();
        Assert.Equal(2, files.Count(static file => file.StartsWith("Stored.Storage.Outer+Nested_", StringComparison.Ordinal)));
        _ = Assert.Single(files, static file => file.StartsWith("Stored.Storage.Other_", StringComparison.Ordinal));
    }

    [Fact]
    public void Documentation_can_name_a_value_type_nested_in_a_generic_type()
    {
        var result = Run("""
            public static partial class Owned<T>
            {
                [EquatableValue(MaxSerializedCharLength = 11)]
                public readonly partial struct Rank : IEquatableValue<Rank, int>
                {
                    public static bool IsValidValue(int value) => true;
                }
            }

            [EfCoreValueConverter<Owned<string>.Rank, int>]
            public sealed partial class RankConverter;
            """, includeEfCore: true);

        AssertDiagnosticsCount(0, result.Diagnostics);
        Assert.Empty(CompilationHelper.GetDiagnosticsWithDocumentation(result.NewCompilation));
    }

    [Fact]
    public void A_constructor_can_call_the_generated_constructor()
    {
        var converter = Generate("""
            [EfCoreValueConverter<Level, int>]
            public sealed partial class Converter
            {
                public Converter(int id) : this() { }
            }
            """, "Stored.Storage.Converter");

        Assert.NotNull(converter.GetConstructor([typeof(int)]));
    }

    [Theory]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed class Converter;", "the class must be partial")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial record Converter;", "must be a class, not a record")]
    [InlineData("public static class Holder { [EfCoreValueConverter<Level, int>] public sealed partial class Converter; }", "containing type 'Holder' must be partial")]
    [InlineData("[EfCoreValueConverter<Level, int>] public abstract partial class Converter;", "must not be static, abstract or generic")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class Converter<T>;", "must not be static, abstract or generic")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class @Default;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class ToStore;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class FromStore;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class EnsureReadable;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class GetUnderlying;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class FromUnderlying;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, short>] public sealed partial class GetUnderlying;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Slug, string>] public sealed partial class FormatInvariant;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Slug, string>] public sealed partial class ParseInvariant;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Flag, bool>] public sealed partial class @EnsureReadable;", "name matches a generated member")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class Converter();", "constructor")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class Converter(int id);", "constructor")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class Converter { public Converter() { } }", "constructor")]
    [InlineData("[EfCoreValueConverter<Level, int>] file sealed partial class Converter;", "'Converter' must not be file-local")]
    [InlineData("file static partial class Holder { [EfCoreValueConverter<Level, int>] public sealed partial class Converter; }", "'Holder' must not be file-local")]
    [InlineData("[EfCoreValueConverter<Level, int>] public sealed partial class Converter : System.Exception;", "derives from 'System.Exception'")]
    [InlineData("[EfCoreValueConverter<System.DateTime, int>] public sealed partial class Converter;", "does not implement IValue<TSelf, T>")]
    [InlineData("[EfCoreValueConverter<Slug, System.Guid>] public sealed partial class Converter;", "no conversions exist between 'System.Guid'")]
    public void Reports_a_converter_it_cannot_generate(string declaration, string reason)
    {
        var result = Run(declaration, includeEfCore: true);

        var diagnostic = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Id.StartsWith("AXVG", StringComparison.Ordinal));
        Assert.Equal("AXVG0006", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(reason, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.True(diagnostic.Location.IsInSource);
    }

    [Theory]
    [InlineData("Level, int", "FormatInvariant")]
    [InlineData("Slug, string", "GetUnderlying")]
    [InlineData("Flag, bool", "FromUnderlying")]
    public void A_converter_can_use_the_name_of_a_helper_it_does_not_need(string mapping, string name)
    {
        var converter = Generate($"[EfCoreValueConverter<{mapping}>] public sealed partial class {name};");
        AssertExpressionsCallTheStaticMethods(converter);
    }

    [Fact]
    public void Reports_a_project_without_EF_Core()
    {
        var result = Run("[EfCoreValueConverter<Level, int>] public sealed partial class Converter;", includeEfCore: false);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("AXVG0006", diagnostic.Id);
        Assert.Contains("does not reference EF Core", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private void AssertPreservesBits(string underlying, string store, object unsignedMax, object minusOne)
    {
        var converter = GenerateCounterConverter(underlying, store);

        var value = Invoke(converter, "FromStore", minusOne);
        Assert.Equal(unsignedMax, Invoke(value.GetType(), "op_Implicit", value));
        Assert.Equal(minusOne, Invoke(converter, "ToStore", value));
    }

    private Type GenerateCounterConverter(string underlying, string store)
    {
        return Generate($$"""
            [EquatableValue(MaxSerializedCharLength = 39)]
            public readonly partial struct Counter : IEquatableValue<Counter, {{underlying}}>
            {
                public static bool IsValidValue({{underlying}} value) => true;
            }

            [EfCoreValueConverter<Counter, {{store}}>]
            public sealed partial class CounterConverter;
            """);
    }

    private Type Generate(string declaration, string converterName = "")
    {
        var result = Run(declaration, includeEfCore: true);

        AssertDiagnosticsCount(0, result.Diagnostics);
        var errors = result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        AssertDiagnosticsCount(0, [.. errors]);

        var converterTree = result.NewCompilation.SyntaxTrees.Last();
        WriteSyntax(converterTree);

        var assembly = CompilationHelper.EmitAndLoad(result.NewCompilation);
        if (string.IsNullOrEmpty(converterName))
        {
            var name = declaration.Split("partial class ")[1].TrimEnd(';', ' ');
            converterName = "Stored.Storage." + name;
        }

        return assembly.GetType(converterName, throwOnError: true)!;
    }

    private static SourceGenerationResult Run(string declaration, bool includeEfCore, string secondFile = "")
    {
        var source = ValueTypes + InStorageNamespace(declaration);

        if (includeEfCore)
        {
            source += Environment.NewLine + ValueConverterStandIn;
        }

        var compilation = CompilationHelper.CreateCompilation(source, CompilationHelper.ExpressionReferences);
        if (!string.IsNullOrEmpty(secondFile))
        {
            compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(InStorageNamespace(secondFile)));
        }

        return CompilationHelper.RunAllSourceGenerators(compilation);
    }

    private static string InStorageNamespace(string declaration)
    {
        return $$"""

            namespace Stored.Storage
            {
                using Axiotypic.Values;

                {{declaration}}
            }
            """;
    }

    private static void AssertExpressionsCallTheStaticMethods(Type converter)
    {
        var instance = converter.GetField("Default")!.GetValue(null)!;
        var toStore = (LambdaExpression)converter.GetProperty("ConvertToProviderExpression")!.GetValue(instance)!;
        var fromStore = (LambdaExpression)converter.GetProperty("ConvertFromProviderExpression")!.GetValue(instance)!;

        // EF Core compiled models call the public static methods that these expressions name.
        Assert.Equal("ToStore", Assert.IsAssignableFrom<MethodCallExpression>(toStore.Body).Method.Name);
        Assert.Equal("FromStore", Assert.IsAssignableFrom<MethodCallExpression>(fromStore.Body).Method.Name);
    }

    private static Type GetValueType(Type converter, string name)
    {
        return converter.Assembly.GetType("Stored." + name, throwOnError: true)!;
    }

    private static object Invoke(Type converter, string methodName, object argument)
    {
        return converter.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [argument])!;
    }

    private static Exception? Unwrap(Action action)
    {
        var exception = Record.Exception(action);
        return exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
    }
}
