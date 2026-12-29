// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

public sealed class DefaultGuardGenerationTests : ValueTypeGenerationTests
{
    private const string GuardMethod = "__GetInitializedValue";

    private const string OneBasedSource = """
        using Axiotypic.Values;

        namespace Guards;

        [DivisibleValue(RejectDefault = true, MaxSerializedCharLength = 11, AsciiStringConversion = false)]
        public readonly partial struct OneBased : IDivisibleValue<OneBased, int>
        {
            public static OneBased Zero => throw new System.NotSupportedException();

            public static bool IsValidValue(int value) => value >= 1;
        }

        [AddableValue(RejectDefault = true, MaxSerializedCharLength = 10)]
        public readonly partial struct UnsignedOneBased : IAddableValue<UnsignedOneBased, uint>
        {
            public static bool IsValidValue(uint value) => value >= 1;
        }

        [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
        public readonly partial struct ZeroAllowed : IEquatableValue<ZeroAllowed, int>
        {
            public static bool IsValidValue(int value) => value >= 0;
        }
        """;

    // A reference type that satisfies IEquatableValue's constraints on the wrapped type.
    private const string ReferenceTextSource = """
        using System;
        using System.Diagnostics.CodeAnalysis;
        using System.Numerics;
        using Axiotypic.Values;

        namespace Guards;

        public sealed class Text : IEquatable<Text>, IEqualityOperators<Text, Text, bool>, ISpanFormattable, ISpanParsable<Text>
        {
            public Text(string value) => Value = value;

            public string Value { get; }

            public bool Equals(Text? other) => other is not null && other.Value == Value;

            public override bool Equals(object? obj) => Equals(obj as Text);

            public override int GetHashCode() => Value.GetHashCode();

            public static bool operator ==(Text? left, Text? right) => left is null ? right is null : left.Equals(right);

            public static bool operator !=(Text? left, Text? right) => !(left == right);

            public string ToString(string? format, IFormatProvider? formatProvider) => Value;

            public override string ToString() => Value;

            public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
            {
                charsWritten = Value.Length;
                return Value.AsSpan().TryCopyTo(destination);
            }

            public static Text Parse(string s, IFormatProvider? provider) => new(s);

            public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Text result)
            {
                result = s is null ? null : new(s);
                return result is not null;
            }

            public static Text Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(s.ToString());

            public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, [MaybeNullWhen(false)] out Text result)
            {
                result = new(s.ToString());
                return true;
            }
        }

        [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 64)]
        public readonly partial struct Name : IEquatableValue<Name, Text>
        {
            public static bool IsValidValue(Text value) => value is not null && value.Value.Length > 0;
        }
        """;

    // An identifier with the AsciiString conversion and UTF-8 formatting, which reach the field by other paths.
    private const string AsciiIdentifierSource = """
        using Axiotypic;
        using Axiotypic.Values;

        namespace Guards;

        [EquatableValue(RejectDefault = true, AsciiStringConversion = true)]
        public readonly partial struct MyId : IEquatableValue<MyId, Identifier>, IUtf8SpanSerializable<MyId>
        {
            public static int MaxSerializedCharLength => Identifier.MaxLength;

            public static int MaxSerializedByteLength => Identifier.MaxLength;

            public static bool IsValidValue(Identifier value) => value.StartsWith("my_"u8);
        }

        public static class Probe
        {
            public static AsciiString AsAscii(MyId value) => value.AsAsciiString();

            public static AsciiString ToAscii(MyId value) => value;

            public static bool TryFormatUtf8(MyId value) => value.TryFormat(new byte[64], out _, default, null);
        }
        """;

    public DefaultGuardGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    [Fact]
    public void Types_that_do_not_opt_in_read_the_field_directly()
    {
        var compilation = CompilationHelper.CreateCompilation(OneBasedSource.Replace("RejectDefault = true, ", string.Empty, StringComparison.Ordinal));
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        Assert.All(result.NewCompilation.SyntaxTrees.Skip(1), tree =>
        {
            Assert.DoesNotContain(GuardMethod, tree.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("TryGetValue", tree.ToString(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Opting_in_guards_reads_but_not_equality_hashing_or_comparison()
    {
        var compilation = CompilationHelper.CreateCompilation(OneBasedSource);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);

        var source = GetGeneratedSource(result, "OneBased");
        WriteSyntax(GetGeneratedTree(result, "OneBased"));

        Assert.Contains($"return value.{GuardMethod}();", source, StringComparison.Ordinal);
        Assert.Contains($"__Add(left.{GuardMethod}(), right.{GuardMethod}())", source, StringComparison.Ordinal);
        Assert.Contains($"__Negate(value.{GuardMethod}())", source, StringComparison.Ordinal);
        Assert.Contains($"__Increment(value.{GuardMethod}())", source, StringComparison.Ordinal);
        Assert.Contains($"__Decrement(value.{GuardMethod}())", source, StringComparison.Ordinal);
        Assert.Contains("EqualityComparer<int>.Default.Equals(_value, other._value)", source, StringComparison.Ordinal);
        Assert.Contains("return _value.GetHashCode();", source, StringComparison.Ordinal);
        Assert.Contains("Comparer<int>.Default.Compare(_value, other._value)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Opted_in_value_type_refuses_only_its_invalid_default()
    {
        var compilation = CompilationHelper.CreateCompilation(OneBasedSource);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);
        var assembly = CompilationHelper.EmitAndLoad(result.NewCompilation);

        var oneBased = assembly.GetType("Guards.OneBased", throwOnError: true)!;
        var uninitialized = Activator.CreateInstance(oneBased)!;
        var one = Invoke(oneBased, "FromValue", 1);

        Assert.IsType<InvalidOperationException>(Unwrap(() => uninitialized.ToString()));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(oneBased, "op_Implicit", uninitialized)));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(oneBased, "op_Addition", uninitialized, one)));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(oneBased, "op_Increment", uninitialized)));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(oneBased, "op_Decrement", uninitialized)));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(oneBased, "op_UnaryNegation", uninitialized)));
        var unsigned = assembly.GetType("Guards.UnsignedOneBased", throwOnError: true)!;
        Assert.IsType<InvalidOperationException>(
            Unwrap(() => Invoke(unsigned, "op_UnaryNegation", Activator.CreateInstance(unsigned)!)));
        Assert.True((bool)Invoke(oneBased, "op_Equality", uninitialized, Activator.CreateInstance(oneBased)!));
        _ = uninitialized.GetHashCode();
        Assert.Equal("1", one.ToString());
        Assert.Equal(2, Invoke(oneBased, "op_Implicit", Invoke(oneBased, "op_Addition", one, one)));

        // Zero is valid for this type, so its default is an ordinary value.
        var zeroAllowed = assembly.GetType("Guards.ZeroAllowed", throwOnError: true)!;
        Assert.Equal("0", Activator.CreateInstance(zeroAllowed)!.ToString());
        Assert.Equal(0, Invoke(zeroAllowed, "op_Implicit", Activator.CreateInstance(zeroAllowed)!));
        object[] arguments = [42];
        Assert.True((bool)zeroAllowed.GetMethod("TryGetValue")!.Invoke(Activator.CreateInstance(zeroAllowed), arguments)!);
        Assert.Equal(0, arguments[0]);
    }

    [Fact]
    public void Opted_in_reference_wrapper_refuses_null()
    {
        var compilation = CompilationHelper.CreateCompilation(ReferenceTextSource);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);

        var assembly = CompilationHelper.EmitAndLoad(result.NewCompilation);
        var name = assembly.GetType("Guards.Name", throwOnError: true)!;
        var text = assembly.GetType("Guards.Text", throwOnError: true)!;
        var ada = Invoke(name, "FromValue", Activator.CreateInstance(text, "Ada")!);

        Assert.IsType<InvalidOperationException>(Unwrap(() => Activator.CreateInstance(name)!.ToString()));
        Assert.Equal("Ada", ada.ToString());

        var tryGetValue = name.GetMethod("TryGetValue")!;
        object?[] arguments = [null];
        Assert.True((bool)tryGetValue.Invoke(ada, arguments)!);
        Assert.Equal("Ada", arguments[0]?.ToString());
        Assert.False((bool)tryGetValue.Invoke(Activator.CreateInstance(name), arguments)!);
        Assert.Null(arguments[0]);
    }

    [Fact]
    public void A_custom_try_get_value_cannot_bypass_the_default_guard()
    {
        var compilation = CompilationHelper.CreateCompilation("""
            using Axiotypic.Values;

            [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
            public readonly partial struct Index : IEquatableValue<Index, int>
            {
                public static bool IsValidValue(int value) => value > 0;
            }

            public readonly partial struct Index
            {
                public bool TryGetValue(out int value)
                {
                    value = 1;
                    return true;
                }
            }
            """);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);
        var assembly = CompilationHelper.EmitAndLoad(result.NewCompilation);
        var type = assembly.GetType("Index", throwOnError: true)!;

        Assert.IsType<InvalidOperationException>(Unwrap(() => Activator.CreateInstance(type)!.ToString()));
    }

    [Fact]
    public void Opted_in_identifier_guards_its_ascii_and_utf8_reads()
    {
        var compilation = CompilationHelper.CreateCompilation(AsciiIdentifierSource);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);

        var assembly = CompilationHelper.EmitAndLoad(result.NewCompilation);
        var myId = assembly.GetType("Guards.MyId", throwOnError: true)!;
        var probe = assembly.GetType("Guards.Probe", throwOnError: true)!;
        var uninitialized = Activator.CreateInstance(myId)!;

        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(probe, "AsAscii", uninitialized)));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(probe, "ToAscii", uninitialized)));
        Assert.IsType<InvalidOperationException>(Unwrap(() => Invoke(probe, "TryFormatUtf8", uninitialized)));
    }

    [Fact]
    public void Guard_does_not_rewrite_the_namespace_of_the_wrapped_type()
    {
        var compilation = CompilationHelper.CreateCompilation("""
            using Axiotypic.Values;

            namespace _value;

            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Inner : IEquatableValue<Inner, int>
            {
                public static bool IsValidValue(int value) => value > 0;
            }

            [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
            public readonly partial struct Outer : IEquatableValue<Outer, Inner>
            {
                public static bool IsValidValue(Inner value) => value != default;
            }
            """);

        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);
    }

    [Fact]
    public void Guard_leaves_a_type_name_that_contains_the_field_name_alone()
    {
        var compilation = CompilationHelper.CreateCompilation("""
            using Axiotypic.Values;

            namespace Guards;

            [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
            public readonly partial struct Raw_value : IEquatableValue<Raw_value, int>
            {
                public static bool IsValidValue(int value) => value >= 1;
            }
            """);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        AssertDiagnosticsCount(0, result.Diagnostics);
        AssertDiagnosticsCount(0, [.. Errors(result.NewCompilation)]);
        Assert.Contains("ValueFormatter.TryFormat<Raw_value, int>(this,", GetGeneratedSource(result, "Raw_value"), StringComparison.Ordinal);
    }

    private static IEnumerable<Diagnostic> Errors(Compilation compilation)
    {
        return compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static SyntaxTree GetGeneratedTree(SourceGenerationResult result, string typeName)
    {
        return Assert.Single(result.NewCompilation.SyntaxTrees.Skip(1),
            tree => Path.GetFileName(tree.FilePath).StartsWith($"Guards.{typeName}_", StringComparison.Ordinal));
    }

    private static string GetGeneratedSource(SourceGenerationResult result, string typeName)
    {
        return GetGeneratedTree(result, typeName).ToString();
    }

    private static object Invoke(Type type, string methodName, params object[] arguments)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(method => method.Name == methodName
                && method.GetParameters().Length == arguments.Length
                && method.GetParameters().Select(static parameter => parameter.ParameterType)
                    .SequenceEqual(arguments.Select(static argument => argument.GetType())));
        return method.Invoke(null, arguments)!;
    }

    private static Exception? Unwrap(Action action)
    {
        var exception = Record.Exception(action);
        return exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
    }
}
