// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Reflection;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

[Trait("Tier", "Slow")]
public sealed class ArithmeticOperatorGenerationTests : ValueTypeGenerationTests
{
    // Steps by ten. The public product saturates, while generic multiplication does not.
    private const string StepSource = """
        public readonly record struct Step(int Amount) :
            IAdditionOperators<Step, Step, Step>, IDecrementOperators<Step>, IComparable<Step>,
            IComparisonOperators<Step, Step, bool>, IIncrementOperators<Step>, ISpanFormattable, ISpanParsable<Step>,
            ISubtractionOperators<Step, Step, Step>, IUnaryPlusOperators<Step, Step>, IUnaryNegationOperators<Step, Step>,
            IMultiplyOperators<Step, Step, Step>, IDivisionOperators<Step, Step, Step>
        {
            static Step IAdditionOperators<Step, Step, Step>.operator +(Step left, Step right) => new(left.Amount + right.Amount);
            static Step ISubtractionOperators<Step, Step, Step>.operator -(Step left, Step right) => new(left.Amount - right.Amount);
            static Step IMultiplyOperators<Step, Step, Step>.operator *(Step left, Step right) => new(left.Amount * right.Amount);
            public static Step operator *(Step left, Step right) => new(Math.Min(100, left.Amount * right.Amount));
            static Step IDivisionOperators<Step, Step, Step>.operator /(Step left, Step right) => new(left.Amount / right.Amount);
            public static Step operator %(Step left, Step right) => new(left.Amount % right.Amount);
            static Step IUnaryPlusOperators<Step, Step>.operator +(Step value) => value;
            static Step IUnaryNegationOperators<Step, Step>.operator -(Step value) => new(-value.Amount);
            static Step IDecrementOperators<Step>.operator --(Step value) => new(value.Amount - 10);
            static Step IIncrementOperators<Step>.operator ++(Step value) => new(value.Amount + 10);
            public static bool operator <(Step left, Step right) => left.Amount < right.Amount;
            public static bool operator >(Step left, Step right) => left.Amount > right.Amount;
            public static bool operator <=(Step left, Step right) => left.Amount <= right.Amount;
            public static bool operator >=(Step left, Step right) => left.Amount >= right.Amount;
            int IComparable<Step>.CompareTo(Step other) => Amount.CompareTo(other.Amount);
            public override string ToString() => Amount.ToString();
            public string ToString(string? format, IFormatProvider? provider) => Amount.ToString(format, provider);
            public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
                => Amount.TryFormat(destination, out charsWritten, format, provider);
            public static Step Parse(string s, IFormatProvider? provider) => new(int.Parse(s, provider));
            public static Step Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(int.Parse(s, provider));
            public static bool TryParse(string? s, IFormatProvider? provider, out Step result)
            {
                var parsed = int.TryParse(s, provider, out var amount);
                result = new(amount);
                return parsed;
            }
            public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Step result)
            {
                var parsed = int.TryParse(s, provider, out var amount);
                result = new(amount);
                return parsed;
            }
        }
        """;

    public ArithmeticOperatorGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    [Fact]
    public void A_previous_consumer_runs_against_a_regenerated_wrapper_without_recompilation()
    {
        // Compile the caller against an external implementation of the original arithmetic contract.
        // Only the comparable members come from the generator in this reference assembly.
        var name = "External" + Guid.NewGuid().ToString("N");
        var previous = CompilationHelper.RunValuesSourceGenerator(CompilationHelper.CreateCompilation("""
            using Axiotypic.Values;

            [ComparableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Delta : IAddableValue<Delta, int>
            {
                public static bool IsValidValue(int value) => true;
                public static Delta operator +(Delta a, Delta b) => (Delta)(a._value + b._value);
                public static Delta operator -(Delta a, Delta b) => (Delta)(a._value - b._value);
                public static Delta operator ++(Delta value) => (Delta)(value._value + 1);
                public static Delta operator --(Delta value) => (Delta)(value._value - 1);
                public static Delta operator +(Delta value) => value;
                public static Delta operator -(Delta value) => (Delta)(-value._value);
            }
            """, assemblyName: name));
        Assert.Empty(previous.Diagnostics);
        Assert.Empty(previous.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var consumer = CompilationHelper.CreateCompilation("""
            using Axiotypic.Values;

            public static class Consumer
            {
                private static T Negate<T>(T value) where T : struct, IAddableValue<T, int> => -value;

                public static int Run()
                {
                    Delta sum = (Delta)5 + (Delta)2;
                    int result = Negate(sum) + -(Delta)1;
                    return result;
                }
            }
            """, [previous.NewCompilation.ToMetadataReference()]);
        var caller = CompilationHelper.EmitAndLoad(consumer);

        var current = CompilationHelper.RunValuesSourceGenerator(CompilationHelper.CreateCompilation("""
            using Axiotypic.Values;

            [AddableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
            public readonly partial struct Delta : IAddableValue<Delta, int>, INegatableValue<Delta>
            {
                public static bool IsValidValue(int value) => true;
            }
            """, assemblyName: name));
        Assert.Empty(current.Diagnostics);
        var library = CompilationHelper.EmitAndLoad(current.NewCompilation);

        Assert.Equal(-8, caller.GetType("Consumer")!.GetMethod("Run")!.Invoke(null, null));
        GC.KeepAlive(library);
    }

    [Theory]
    [InlineData("Step", "5", "15", "-5", "-5")]
    [InlineData("BigInteger", "5", "6", "4", "-5")]
    [InlineData("sbyte", "5", "6", "4", "-5")]
    [InlineData("short", "5", "6", "4", "-5")]
    [InlineData("nint", "5", "6", "4", "-5")]
    [InlineData("Int128", "5", "6", "4", "-5")]
    [InlineData("Half", "5", "6", "4", "-5")]
    [InlineData("decimal", "5", "6", "4", "-5")]
    public void Unary_operators_use_the_underlying_type(
        string underlyingType, string value, string incremented, string decremented, string negated)
    {
        var type = GenerateAndLoad(underlyingType, "true");
        var sample = Parse(type, value);

        Assert.Equal(value, Apply(type, "op_UnaryPlus", sample));
        Assert.Equal(incremented, Apply(type, "op_Increment", sample));
        Assert.Equal(decremented, Apply(type, "op_Decrement", sample));
        Assert.Equal(negated, Apply(type, "op_UnaryNegation", sample));
    }

    [Fact]
    public void Uses_explicit_arithmetic_and_comparison_on_the_underlying_value()
    {
        var type = GenerateAndLoad("Step", "true");
        var five = Parse(type, "5");
        var two = Parse(type, "2");

        Assert.Equal(Parse(type, "7"), type.GetMethod("op_Addition")!.Invoke(null, [five, two]));
        Assert.Equal(Parse(type, "3"), type.GetMethod("op_Subtraction")!.Invoke(null, [five, two]));
        Assert.True((bool)type.GetMethod("op_GreaterThan")!.Invoke(null, [five, two])!);
    }

    [Fact]
    public void Comparison_treats_NaN_as_equal_to_itself_and_less_than_every_other_value()
    {
        var type = GenerateAndLoad("double", "true");
        var nan = Parse(type, "NaN");
        var lowest = Parse(type, "-Infinity");

        Assert.True((bool)type.GetMethod("op_Equality")!.Invoke(null, [nan, nan])!);
        Assert.True((bool)type.GetMethod("op_LessThan")!.Invoke(null, [nan, lowest])!);
        Assert.False((bool)type.GetMethod("op_GreaterThanOrEqual")!.Invoke(null, [nan, lowest])!);
    }

    [Fact]
    public void Divisible_operators_preserve_an_existing_public_operator_over_an_explicit_implementation()
    {
        var type = GenerateAndLoad("Step", "true", divisible: true);
        var left = Parse(type, "15");
        var right = Parse(type, "10");

        Assert.Equal(Parse(type, "100"), type.GetMethod("op_Multiply")!.Invoke(null, [left, right]));
    }

    [Fact]
    public void Divisible_operators_support_explicit_interfaces_and_standalone_operators()
    {
        var type = GenerateAndLoad("Step", "value.Amount >= 0", divisible: true);
        var five = Parse(type, "5");
        var two = Parse(type, "2");

        Assert.Equal(Parse(type, "10"), type.GetMethod("op_Multiply")!.Invoke(null, [five, two]));
        Assert.Equal(Parse(type, "2"), type.GetMethod("op_Division")!.Invoke(null, [five, two]));
        Assert.Equal(Parse(type, "1"), type.GetMethod("op_Modulus")!.Invoke(null, [five, two]));
    }

    [Theory]
    [InlineData("op_Increment", "10")]
    [InlineData("op_Decrement", "0")]
    [InlineData("op_UnaryNegation", "5")]
    public void Unary_operators_validate_their_result(string operatorName, string value)
    {
        var type = GenerateAndLoad("int", "value is >= 0 and <= 10");

        var exception = Assert.Throws<TargetInvocationException>(() => Apply(type, operatorName, Parse(type, value)));

        _ = Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
    }

    [Theory]
    [InlineData("byte", "op_Addition", "200", "100")]
    [InlineData("byte", "op_Subtraction", "5", "6")]
    [InlineData("byte", "op_Increment", "255")]
    [InlineData("byte", "op_Decrement", "0")]
    [InlineData("sbyte", "op_UnaryNegation", "-128")]
    [InlineData("sbyte", "op_Division", "-128", "-1")]
    [InlineData("short", "op_Division", "-32768", "-1")]
    [InlineData("int", "op_Addition", "2147483647", "1")]
    [InlineData("int", "op_Division", "-2147483648", "-1")]
    [InlineData("int", "op_Multiply", "65536", "65537")]
    [InlineData("Int128", "op_Multiply", "170141183460469231731687303715884105727", "2")]
    [InlineData("decimal", "op_Addition", "79228162514264337593543950335", "1")]
    public void Arithmetic_that_overflows_the_underlying_type_throws(
        string underlyingType, string operatorName, params string[] operands)
    {
        var type = GenerateAndLoad(underlyingType, "true", divisible: true);

        var exception = Assert.Throws<TargetInvocationException>(
            () => Apply(type, operatorName, [.. operands.Select(operand => Parse(type, operand))]));

        _ = Assert.IsType<OverflowException>(exception.InnerException);
    }

    [Theory]
    [InlineData("sbyte", "-128", "1", "-128")]
    [InlineData("sbyte", "-7", "2", "-3")]
    [InlineData("short", "-32768", "-2", "16384")]
    public void Division_of_a_narrow_signed_type_gives_its_quotient(
        string underlyingType, string left, string right, string expected)
    {
        var type = GenerateAndLoad(underlyingType, "true", divisible: true);

        Assert.Equal(expected, Apply(type, "op_Division", Parse(type, left), Parse(type, right)));
    }

    [Theory]
    [InlineData("double", "op_Addition", "1.7976931348623157E+308", "1.7976931348623157E+308", "Infinity")]
    [InlineData("float", "op_Multiply", "1E+38", "-1E+38", "-Infinity")]
    [InlineData("double", "op_Division", "1", "0", "Infinity")]
    [InlineData("BigInteger", "op_Multiply", "18446744073709551616", "2", "36893488147419103232")]
    [InlineData("decimal", "op_Addition", "0.1", "0.2", "0.3")]
    public void Arithmetic_on_a_type_that_cannot_wrap_gives_its_own_result(
        string underlyingType, string operatorName, string left, string right, string expected)
    {
        var type = GenerateAndLoad(underlyingType, "true", divisible: true);

        Assert.Equal(expected, Apply(type, operatorName, Parse(type, left), Parse(type, right)));
    }

    [Theory]
    [InlineData("byte", "0", "1", "255")]
    [InlineData("ushort", "0", "1", "65535")]
    [InlineData("uint", "0", "1", "4294967295")]
    [InlineData("ulong", "0", "1", "18446744073709551615")]
    [InlineData("nuint", "0", "1", "4294967295")]
    [InlineData("UInt128", "0", "1", "340282366920938463463374607431768211455")]
    [InlineData("char", "\0", "\u0001", "\uffff")]
    public void Negating_an_unsigned_value_returns_zero_for_zero_and_overflows_otherwise(
        string underlyingType, string zero, string one, string large)
    {
        var type = GenerateAndLoad(underlyingType, "true");

        Assert.Equal(zero, Apply(type, "op_UnaryNegation", Parse(type, zero)));
        foreach (var operand in new[] { one, large })
        {
            var exception = Assert.Throws<TargetInvocationException>(
                () => Apply(type, "op_UnaryNegation", Parse(type, operand)));

            _ = Assert.IsType<OverflowException>(exception.InnerException);
        }
    }

    [Fact]
    public void Negating_an_unsigned_default_validates_the_result()
    {
        var type = GenerateAndLoad("uint", "value >= 1");

        var exception = Assert.Throws<TargetInvocationException>(
            () => Apply(type, "op_UnaryNegation", Activator.CreateInstance(type)!));

        _ = Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
    }

    private Type GenerateAndLoad(string underlyingType, string isValid, bool divisible = false)
    {
        var kind = divisible ? "Divisible" : "Addable";
        var compilation = CompilationHelper.CreateCompilation(
            $$"""
            using System;
            using System.Numerics;
            using Axiotypic.Values;

            namespace Arithmetic;

            #nullable enable annotations

            [{{kind}}Value(MaxSerializedCharLength = 64)]
            public readonly partial struct Sample : I{{kind}}Value<Sample, {{underlyingType}}>
            {
                public static Sample Zero => default;
                public static bool IsValidValue({{underlyingType}} value) => {{isValid}};
            }

            {{StepSource}}
            """,
            [MetadataReference.CreateFromFile(typeof(BigInteger).Assembly.Location)],
            "Arithmetic" + Guid.NewGuid().ToString("N"));
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        WriteSyntax(result.NewCompilation.SyntaxTrees.Last());
        Assert.Empty(result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        return CompilationHelper.EmitAndLoad(result.NewCompilation).GetType("Arithmetic.Sample", throwOnError: true)!;
    }

    private static object Parse(Type type, string value)
    {
        return type.GetMethod("ParseInvariant", [typeof(string)])!.Invoke(null, [value])!;
    }

    private static string Apply(Type type, string operatorName, params object[] operands)
    {
        var result = type.GetMethod(operatorName, [.. operands.Select(_ => type)])!.Invoke(null, operands)!;
        return ((IFormattable)result).ToString(null, CultureInfo.InvariantCulture);
    }
}
