// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

public sealed class UserDefinedMemberGenerationTests : ValueTypeGenerationTests
{
    public UserDefinedMemberGenerationTests(ITestOutputHelper testOutput) : base(testOutput)
    {
    }

    [Theory]
    [InlineData("")]
    [InlineData("public static bool IsValidValue(long value) => true;")]
    public void Construction_and_default_checks_use_the_explicit_validation_rule(string overload)
    {
        var type = GenerateAndLoad(
            $$"""
            [EquatableValue(MaxSerializedCharLength = 11, RejectDefault = true)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                static bool IValue<Sample, int>.IsValidValue(int value) => value > 0;

                {{overload}}
            }
            """);

        Assert.Equal("1", Create(type, 1).ToString());
        Assert.Equal(false, Invoke(type, "TryFromValue", [typeof(int), type.MakeByRefType()], null, 0, null));
        var error = Assert.Throws<TargetInvocationException>(() => Create(type, 0));
        Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
        Assert.Throws<InvalidOperationException>(() => Activator.CreateInstance(type)!.ToString());
    }

    [Fact]
    public void Validation_uses_the_underlying_type_of_the_marked_interface()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IValue<Sample, long>, IEquatableValue<Sample, int>
            {
                static bool IValue<Sample, int>.IsValidValue(int value) => value > 0;

                public static bool IsValidValue(long value) => throw new InvalidOperationException();
                public static long ConvertTo(Sample value) => throw new InvalidOperationException();
                public static bool TryFromValue(long value, out Sample result) => throw new InvalidOperationException();
                public static explicit operator Sample(long value) => throw new InvalidOperationException();
            }
            """);

        Assert.Equal("1", Create(type, 1).ToString());
    }

    [Fact]
    public void Explicit_equality_is_used_by_every_generated_equality_member()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                bool IEquatable<Sample>.Equals(Sample other) => _value % 10 == other._value % 10;

                public override int GetHashCode() => _value % 10;
            }
            """);
        var first = Create(type, 1);
        var same = Create(type, 11);
        var different = Create(type, 2);

        Assert.True(first.Equals(same));
        Assert.False(first.Equals(different));
        Assert.True((bool)Invoke(type, "Equals", [type], first, same)!);
        Assert.False((bool)Invoke(type, "Equals", [type], first, different)!);
        Assert.True((bool)Invoke(type, "op_Equality", [type, type], null, first, same)!);
        Assert.True((bool)Invoke(type, "op_Inequality", [type, type], null, first, different)!);
    }

    [Fact]
    public void Explicit_comparison_is_used_by_every_generated_comparison_member()
    {
        var type = GenerateAndLoad(
            """
            [ComparableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IComparableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                int IComparable<Sample>.CompareTo(Sample other) => other._value.CompareTo(_value);
            }
            """);
        var one = Create(type, 1);
        var two = Create(type, 2);

        Assert.True((int)Invoke(type, "CompareTo", [type], one, two)! > 0);
        Assert.True((bool)Invoke(type, "op_GreaterThan", [type, type], null, one, two)!);
        Assert.False((bool)Invoke(type, "op_LessThan", [type, type], null, one, two)!);
    }

    [Fact]
    public void Explicit_members_of_other_interfaces_do_not_replace_generated_members()
    {
        var type = GenerateAndLoad(
            """
            public interface IMatcher<T>
            {
                bool Equals(T other);

                int CompareTo(T other);
            }

            [ComparableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IComparableValue<Sample, int>, IMatcher<Sample>
            {
                public static bool IsValidValue(int value) => true;

                bool IMatcher<Sample>.Equals(Sample other) => throw new InvalidOperationException();

                int IMatcher<Sample>.CompareTo(Sample other) => throw new InvalidOperationException();
            }
            """);

        Assert.Equal(Create(type, 1), Create(type, 1));
        Assert.NotEqual(Create(type, 1), Create(type, 2));
        Assert.True((bool)Invoke(type, "op_LessThan", [type, type], null, Create(type, 1), Create(type, 2))!);
    }

    [Fact]
    public void Explicit_object_equality_does_not_replace_the_object_override()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>, IEquatable<object>
            {
                public static bool IsValidValue(int value) => true;

                public bool Equals(Sample other) => _value % 10 == other._value % 10;

                public override int GetHashCode() => _value % 10;

                bool IEquatable<object>.Equals(object? other) => other is int number && number == _value;
            }
            """);

        var one = Create(type, 1);
        Assert.True(one.Equals(Create(type, 11)));
        Assert.False(one.Equals(Create(type, 2)));
        Assert.True(((IEquatable<object>)one).Equals(1));
    }

    [Fact]
    public void Explicit_parsing_for_another_type_does_not_replace_the_value_parser()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>, IParsable<int>
            {
                public static bool IsValidValue(int value) => true;

                static int IParsable<int>.Parse(string s, IFormatProvider? provider) => int.Parse(s, provider);

                static bool IParsable<int>.TryParse(string? s, IFormatProvider? provider, out int result)
                    => int.TryParse(s, provider, out result);
            }
            """);

        Assert.Equal(Create(type, 42), Invoke(type, "Parse", [typeof(string)], null, "42"));
    }

    [Fact]
    public void Declared_object_equality_is_kept()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                public override bool Equals(object? obj) => obj is int number ? number == _value : obj is Sample other && Equals(other);

                public override int GetHashCode() => _value;
            }
            """);
        var one = Create(type, 1);

        Assert.True(one.Equals(1));
        Assert.True(one.Equals(Create(type, 1)));
        Assert.False(one.Equals(Create(type, 2)));
    }

    [Theory]
    [InlineData("System.ReadOnlySpan<char>", "System.IFormatProvider?", "string", "Sample")]
    [InlineData("global::System.ReadOnlySpan<System.Char>", "IFormatProvider", "System.String", "global::Members.Sample")]
    [InlineData("CharSpan", "Provider", "Text", "Self")]
    public void Declared_members_are_recognized_however_their_types_are_spelled(
        string charSpan, string provider, string text, string self)
    {
        var type = GenerateAndLoad(
            $$"""
            [ComparableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IComparableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                public static Sample Parse({{charSpan}} s, {{provider}} provider) => new(1);

                public static Sample Parse({{text}} s, {{provider}} provider) => new(2);

                public static bool TryParse({{charSpan}} s, {{provider}} provider, out {{self}} result)
                {
                    result = new(3);
                    return true;
                }

                public static bool TryParse({{text}} s, {{provider}} provider, out {{self}} result)
                {
                    result = new(4);
                    return true;
                }

                public bool Equals({{self}} other) => _value == other._value;

                public override int GetHashCode() => _value;

                public int CompareTo({{self}} other) => _value.CompareTo(other._value);

                public {{text}} ToString({{text}} format, {{provider}} formatProvider) => "declared";

                public bool TryFormat(Span<char> destination, out System.Int32 charsWritten, {{charSpan}} format, {{provider}} provider)
                {
                    charsWritten = 0;
                    return true;
                }
            }
            """);

        Assert.Equal("declared", Create(type, 1).ToString());
        Assert.Equal(Create(type, 2), Invoke(type, "Parse", [typeof(string), typeof(IFormatProvider)], null, "9", null));
    }

    [Fact]
    public void Declared_utf8_members_are_recognized_however_their_types_are_spelled()
    {
        _ = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>, Axiotypic.IUtf8SpanSerializable<Sample>
            {
                public static bool IsValidValue(int value) => true;

                public static int MaxSerializedByteLength => 11;

                public static Sample Parse(System.ReadOnlySpan<System.Byte> utf8Text, System.IFormatProvider provider) => new(1);

                public static bool TryParse(System.ReadOnlySpan<System.Byte> utf8Text, System.IFormatProvider provider, out Sample result)
                {
                    result = new(1);
                    return true;
                }

                public bool TryFormat(System.Span<System.Byte> utf8Destination, out int bytesWritten, System.ReadOnlySpan<char> format, System.IFormatProvider provider)
                {
                    bytesWritten = 0;
                    return true;
                }
            }
            """);
    }

    [Fact]
    public void Overloads_with_incompatible_signatures_do_not_replace_generated_members()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                private Sample(ref int value, bool skipValidation) => _value = value;

                private static int GetString(string s) => 0;
            }
            """);

        Assert.Equal("42", Create(type, 42).ToString());
    }

    [Fact]
    public void Convenience_members_use_explicit_formatting_and_parsing_implementations()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                string IFormattable.ToString(string? format, IFormatProvider? provider) => "custom";

                bool ISpanFormattable.TryFormat(Span<char> destination, out int written, ReadOnlySpan<char> format, IFormatProvider? provider)
                {
                    written = 1;
                    destination[0] = 'A';
                    return true;
                }

                static bool ISpanParsable<Sample>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Sample result)
                {
                    result = new(42);
                    return true;
                }

                public string Format()
                {
                    Span<char> buffer = stackalloc char[11];
                    TryFormatInvariant(buffer, out var written);
                    return buffer[..written].ToString();
                }
            }
            """);

        var value = Create(type, 42);
        Assert.Equal("custom", value.ToString());
        Assert.Equal("A", Invoke(type, "Format", [], value));
        Assert.Equal(value, Invoke(type, "Parse", [typeof(string)], null, "ignored"));
    }

    [Theory]
    [InlineData("public static bool TryParse(ReadOnlySpan<char> s")]
    [InlineData("static bool ISpanParsable<Sample>.TryParse(ReadOnlySpan<char> s")]
    public void Strings_go_through_a_declared_parser_for_spans(string declaration)
    {
        var type = GenerateAndLoad(
            $$"""
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, Axiotypic.CharSequence>
            {
                public static bool IsValidValue(Axiotypic.CharSequence value) => true;

                {{declaration}}, IFormatProvider? provider, out Sample result)
                {
                    result = new(new(s.Trim().ToString()));
                    return true;
                }
            }
            """);
        object?[] arguments = [" a ", null, null];

        Assert.Equal(true, Invoke(type, "TryParse", [typeof(string), typeof(IFormatProvider), type.MakeByRefType()], null, arguments));
        Assert.Equal("a", arguments[2]!.ToString());
        Assert.Equal("a", Invoke(type, "Parse", [typeof(string), typeof(IFormatProvider)], null, " a ", null)!.ToString());
        Assert.Equal("a", Invoke(type, "Parse", [typeof(string)], null, " a ")!.ToString());
    }

    [Theory]
    [InlineData("public static bool TryParse")]
    [InlineData("static bool IParsable<Sample>.TryParse")]
    public void Parse_uses_the_declared_string_parser_even_when_the_span_parser_is_generated(string declaration)
    {
        var type = GenerateAndLoad(
            $$"""
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, Axiotypic.CharSequence>
            {
                public static bool IsValidValue(Axiotypic.CharSequence value) => true;

                {{declaration}}(string? s, IFormatProvider? provider, out Sample result)
                {
                    result = new(new("parsed"));
                    return s == "accepted";
                }
            }
            """);

        Assert.Equal("parsed", Invoke(type, "Parse", [typeof(string)], null, "accepted")!.ToString());
        var error = Assert.Throws<TargetInvocationException>(
            () => Invoke(type, "Parse", [typeof(string), typeof(IFormatProvider)], null, "rejected", null));
        Assert.IsType<FormatException>(error.InnerException);
    }

    [Fact]
    public void Parse_checks_invalid_text_only_once()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, Axiotypic.CharSequence>
            {
                public static int Checks { get; private set; }

                public static bool IsValidValue(Axiotypic.CharSequence value)
                {
                    Checks++;
                    return false;
                }
            }
            """);

        var error = Assert.Throws<TargetInvocationException>(() => Invoke(type, "Parse", [typeof(string)], null, "rejected"));
        Assert.IsType<FormatException>(error.InnerException);
        Assert.Equal(1, type.GetProperty("Checks")!.GetValue(null));
    }

    [Fact]
    public void Generated_parsers_for_strings_keep_the_string_in_a_CharSequence()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, Axiotypic.CharSequence>
            {
                public static bool IsValidValue(Axiotypic.CharSequence value) => !value.IsEmpty;
            }
            """);
        const string text = "hello world";
        object?[] arguments = [text, null, null];
        Type[] tryParse = [typeof(string), typeof(IFormatProvider), type.MakeByRefType()];

        Assert.Equal(true, Invoke(type, "TryParse", tryParse, null, arguments));
        Assert.Same(text, arguments[2]!.ToString());
        Assert.Same(text, Invoke(type, "Parse", [typeof(string), typeof(IFormatProvider)], null, text, null)!.ToString());

        foreach (var invalid in (string?[])[null, "", text + "!"])
        {
            Assert.Equal(false, Invoke(type, "TryParse", tryParse, null, invalid, null, null));
            var error = Assert.Throws<TargetInvocationException>(
                () => Invoke(type, "Parse", [typeof(string), typeof(IFormatProvider)], null, invalid, null));
            Assert.IsType(invalid is null ? typeof(ArgumentNullException) : typeof(FormatException), error.InnerException);
        }
    }

    [Fact]
    public void Generated_ToString_checks_the_default_before_calling_a_custom_formatter()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(RejectDefault = true, MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => value > 0;

                public bool TryFormat(Span<char> destination, out int written, ReadOnlySpan<char> format, IFormatProvider? provider)
                    => _value.TryFormat(destination, out written, format, provider);
            }
            """);

        Assert.Throws<InvalidOperationException>(() => Activator.CreateInstance(type)!.ToString());
        Assert.Equal("42", Create(type, 42).ToString());
    }

    [Theory]
    [InlineData("public bool TryFormat")]
    [InlineData("bool ISpanFormattable.TryFormat")]
    public void An_opted_in_formatter_receives_the_default_with_the_format_and_provider(string method)
    {
        var type = GenerateAndLoad(GetFormatterSource("RejectDefault = true, TryFormatDefault = true", method));
        var uninitialized = Activator.CreateInstance(type)!;
        string[] expected = ["none//null", "none//invariant", "none/D4/invariant", "none/D4/invariant"];

        Assert.All(GetFormatters(uninitialized), (tryFormat, index) =>
        {
            var buffer = new char[expected[index].Length];
            Assert.True(tryFormat(buffer, out var written));
            Assert.Equal(expected[index], new string(buffer, 0, written));

            Assert.False(tryFormat(buffer.AsSpan(1), out written));
            Assert.Equal(0, written);
        });

        Assert.All(GetFormatters(Create(type, 42)), (tryFormat, index) =>
        {
            var buffer = new char[4];
            Assert.True(tryFormat(buffer, out var written));
            Assert.Equal(index < 2 ? "42" : "0042", new string(buffer, 0, written));
        });
    }

    [Theory]
    [InlineData("public bool TryFormat")]
    [InlineData("bool ISpanFormattable.TryFormat")]
    public void An_opted_in_formatter_leaves_strings_and_utf8_guarded(string method)
    {
        var type = GenerateAndLoad(GetFormatterSource("RejectDefault = true, TryFormatDefault = true", method));
        var uninitialized = Activator.CreateInstance(type)!;
        var tryFormatUtf8 = type.GetMethod("TryFormat",
            [typeof(Span<byte>), typeof(int).MakeByRefType(), typeof(ReadOnlySpan<char>), typeof(IFormatProvider)])!
            .CreateDelegate<TryFormatUtf8>(uninitialized);

        Assert.Throws<InvalidOperationException>(() => uninitialized.ToString());
        Assert.Throws<InvalidOperationException>(() => ((IFormattable)uninitialized).ToString("D4", null));
        Assert.Throws<InvalidOperationException>(() => tryFormatUtf8(new byte[32], out _, default, null));
        Assert.Equal("42", Create(type, 42).ToString());
        Assert.Equal("0042", ((IFormattable)Create(type, 42)).ToString("D4", null));
    }

    [Theory]
    [InlineData("RejectDefault = true", "public bool TryFormat")]
    [InlineData("RejectDefault = true", "bool ISpanFormattable.TryFormat")]
    [InlineData("RejectDefault = true, TryFormatDefault = false", "public bool TryFormat")]
    [InlineData("RejectDefault = true, TryFormatDefault = true", null)]
    public void Overloads_refuse_the_default_unless_a_custom_formatter_opts_in(string options, string? method)
    {
        var type = GenerateAndLoad(GetFormatterSource(options, method));

        Assert.All(GetFormatters(Activator.CreateInstance(type)!),
            static tryFormat => Assert.Throws<InvalidOperationException>(() => tryFormat(new char[32], out _)));
    }

    [Fact]
    public void Opting_in_a_formatter_changes_nothing_without_the_default_guard()
    {
        var strict = GetGeneratedSource(GetFormatterSource("TryFormatDefault = false", "public bool TryFormat"));
        var optedIn = GetGeneratedSource(GetFormatterSource("TryFormatDefault = true", "public bool TryFormat"));

        Assert.Equal(strict, optedIn);
    }

    [Fact]
    public void GetString_is_used_however_its_parameter_type_is_spelled()
    {
        var type = GenerateAndLoad(
            """
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;

                private static string GetString(System.ReadOnlySpan<System.Char> s) => "pooled";
            }
            """);

        Assert.Equal("pooled", Create(type, 1).ToString());
    }

    private delegate bool TryFormatDefaults(Span<char> destination, out int written);

    private delegate bool TryFormatMutable(Span<char> destination, out int written, Span<char> format);

    private delegate bool TryFormatReadOnly(Span<char> destination, out int written, ReadOnlySpan<char> format);

    private delegate bool TryFormatUtf8(Span<byte> destination, out int written, ReadOnlySpan<char> format, IFormatProvider? provider);

    /// <summary>
    /// Gets the generated overloads for characters: <c>TryFormat</c>, then <c>TryFormatInvariant</c> without a format,
    /// with a mutable format and with a read-only one. The last two receive the format <c>D4</c>.
    /// </summary>
    private static TryFormatDefaults[] GetFormatters(object value)
    {
        // Reflection cannot pass a span, and C# prefers the read-only overload for a mutable format.
        var mutable = Bind<TryFormatMutable>("TryFormatInvariant", typeof(Span<char>));
        var readOnly = Bind<TryFormatReadOnly>("TryFormatInvariant", typeof(ReadOnlySpan<char>));

        return
        [
            Bind<TryFormatDefaults>("TryFormat"),
            Bind<TryFormatDefaults>("TryFormatInvariant"),
            (destination, out written) => mutable(destination, out written, ['D', '4']),
            (destination, out written) => readOnly(destination, out written, "D4"),
        ];

        T Bind<T>(string name, params Type[] format) where T : Delegate
        {
            var method = value.GetType().GetMethod(name, [typeof(Span<char>), typeof(int).MakeByRefType(), .. format]);
            Assert.NotNull(method);
            return method.CreateDelegate<T>(value);
        }
    }

    // For its default, the formatter writes the format and provider that it received.
    private static string GetFormatterSource(string options, string? method)
    {
        var formatter = method is null ? "" : $$"""
            {{method}}(Span<char> destination, out int written, ReadOnlySpan<char> format, IFormatProvider? provider)
            {
                if (_value != 0)
                {
                    return _value.TryFormat(destination, out written, format, provider);
                }

                var culture = provider is null ? "null"
                    : ReferenceEquals(provider, System.Globalization.CultureInfo.InvariantCulture) ? "invariant" : "other";
                var text = "none/" + format.ToString() + "/" + culture;
                var success = text.AsSpan().TryCopyTo(destination);
                written = success ? text.Length : 0;
                return success;
            }
            """;

        return $$"""
            [EquatableValue({{options}}, MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>, Axiotypic.IUtf8SpanSerializable<Sample>
            {
                public static int MaxSerializedByteLength => 11;

                public static bool IsValidValue(int value) => value > 0;

                {{formatter}}
            }
            """;
    }

    private string GetGeneratedSource(string declaration)
    {
        return Generate(declaration).NewCompilation.SyntaxTrees.Last().ToString();
    }

    public static TheoryData<string, string> ShortOverloads => new()
    {
        { "Parse(string)", "public static Self Parse(Text s) => FromValue(99);" },
        { "Parse(ReadOnlySpan<char>)", "public static Self Parse(CharSpan s) => FromValue(99);" },
        { "TryParse(string, out)", "public static bool TryParse(Text? s, out Self result) { result = FromValue(99); return true; }" },
        { "TryParse(ReadOnlySpan<char>, out)", "public static bool TryParse(CharSpan s, out Self result) { result = FromValue(99); return true; }" },
        { "TryFormat(Span<char>, out)", "public bool TryFormat(Span<char> destination, out int charsWritten) { charsWritten = -1; return true; }" },
    };

    [Theory]
    [MemberData(nameof(ShortOverloads))]
    public void A_short_overload_that_the_struct_declares_is_kept_and_the_others_are_generated(string signature, string member)
    {
        var type = GenerateAndLoad(GetShortOverloadSource(member));
        var result = type.MakeByRefType();
        var written = typeof(int).MakeByRefType();

        Assert.Equal(signature == "Parse(string)" ? 99 : 7, ParseString("Parse"));
        Assert.Equal(signature == "Parse(ReadOnlySpan<char>)" ? 99 : 7, ParseSpan("Parse"));
        Assert.Equal(signature == "TryParse(string, out)" ? 99 : 7, TryParseString("TryParse"));
        Assert.Equal(signature == "TryParse(ReadOnlySpan<char>, out)" ? 99 : 7, ParseSpan("TryParse"));

        // The overloads that take a provider never call the short ones.
        Assert.Equal(7, Number(Invoke(type, "Parse", [typeof(string), typeof(IFormatProvider)], null, "7", null)!));
        Assert.Equal(7, ParseString("ParseInvariant"));
        Assert.Equal(7, TryParseString("TryParseInvariant"));
        Assert.Equal(7, ParseSpan("ParseInvariant"));
        Assert.Equal(7, ParseSpan("TryParseInvariant"));
        Assert.NotNull(type.GetMethod("TryFormat", [typeof(Span<char>), written]));
        Assert.Equal("7", Create(type, 7).ToString());

        int ParseString(string name) => Number(Invoke(type, name, [typeof(string)], null, "7")!);

        int TryParseString(string name)
        {
            object?[] arguments = ["7", null];
            Assert.Equal(true, type.GetMethod(name, [typeof(string), result])!.Invoke(null, arguments));
            return Number(arguments[1]!);
        }

        // Reflection cannot pass a span, so the sample has a method for each call.
        int ParseSpan(string name) => (int)Invoke(type, "Call" + name, [typeof(string)], null, "7")!;

        static int Number(object value) => (int)value.GetType().GetMethod("ToValue", Type.EmptyTypes)!.Invoke(value, null)!;
    }

    // C# does not allow two members that differ only in these ways, so the generated overload would not compile.
    [Theory]
    [InlineData("private static Self Parse(CharSpan s) => FromValue(99);")]
    [InlineData("private Self Parse(CharSpan s) => this;")]
    [InlineData("private static int Parse(CharSpan characters) => 99;")]
    [InlineData("private static int Parse(Text text) => 99;")]
    [InlineData("private static bool TryParse(CharSpan s, ref Self result) => false;")]
    [InlineData("private bool TryParse(Text? s, out Self result) { result = this; return true; }")]
    [InlineData("private static bool TryFormat(Span<char> destination, ref int charsWritten) => false;")]
    public void A_member_that_occupies_a_short_signature_prevents_a_duplicate(string member)
    {
        var type = GenerateAndLoad(
            $$"""
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;
                {{member}}
            }
            """);

        Assert.Equal("7", Create(type, 7).ToString());
    }

    // These leave room for every generated overload.
    [Theory]
    [InlineData("public static Self Parse(CharSpan s, int radix) => FromValue(99);")]
    [InlineData("public static Self Parse<TText>(CharSpan s) => FromValue(99);")]
    [InlineData("public static Self Parse(ReadOnlySpan<byte> s, bool strict = true) => FromValue(99);")]
    [InlineData("public static Self Parse(ReadOnlySpan<byte> s) => FromValue(99);")]
    [InlineData("public static bool TryParse(CharSpan s, out int result) { result = 99; return true; }")]
    [InlineData("public static bool TryParse(Text? s, int result) => false;")]
    [InlineData("public bool TryFormat(Span<char> destination, out long charsWritten) { charsWritten = 99; return true; }")]
    public void A_member_with_another_signature_leaves_the_short_overloads_in_place(string member)
    {
        var type = GenerateAndLoad(GetShortOverloadSource(member));

        Assert.Equal(7, Invoke(type, "CallParse", [typeof(string)], null, "7"));
        Assert.Equal(7, Invoke(type, "CallTryParse", [typeof(string)], null, "7"));
        Assert.NotNull(type.GetMethod("Parse", [typeof(string)]));
        Assert.NotNull(type.GetMethod("TryParse", [typeof(string), type.MakeByRefType()]));
        Assert.NotNull(type.GetMethod("TryFormat", [typeof(Span<char>), typeof(int).MakeByRefType()]));
    }

    // An overload without a provider would have to choose between the member that the struct declares and its own.
    [Theory]
    [InlineData("static Self ISpanParsable<Self>.Parse(CharSpan s, Provider? provider) => FromValue(99);", typeof(ReadOnlySpan<char>), typeof(string))]
    [InlineData("public static Self Parse(CharSpan s, Provider? provider) => FromValue(99);", typeof(ReadOnlySpan<char>), typeof(string))]
    [InlineData("static Self IParsable<Self>.Parse(Text s, Provider? provider) => FromValue(99);", typeof(string), typeof(ReadOnlySpan<char>))]
    [InlineData("public static Self Parse(Text s, Provider? provider) => FromValue(99);", typeof(string), typeof(ReadOnlySpan<char>))]
    public void Declaring_the_overload_with_a_provider_leaves_the_short_one_to_the_struct(string member, Type declared, Type other)
    {
        var type = GenerateAndLoad(
            $$"""
            [EquatableValue(MaxSerializedCharLength = 11)]
            public readonly partial struct Sample : IEquatableValue<Sample, int>
            {
                public static bool IsValidValue(int value) => true;
                {{member}}
            }
            """);

        Assert.Null(type.GetMethod("Parse", [declared]));
        Assert.Null(type.GetMethod("ParseInvariant", [declared]));
        Assert.NotNull(type.GetMethod("Parse", [other]));
        Assert.NotNull(type.GetMethod("ParseInvariant", [other]));
    }

    [Fact]
    public void A_short_overload_in_another_part_of_the_struct_is_kept()
    {
        var type = GenerateAndLoad(
            GetShortOverloadSource("")
            + "public readonly partial struct Sample { public static Self Parse(CharSpan s) => FromValue(99); }");

        Assert.Equal(99, Invoke(type, "CallParse", [typeof(string)], null, "7"));
    }

    // Callers could already use these with one argument, so a generated overload would take those calls over.
    [Theory]
    [InlineData("public static Self Parse(CharSpan s, bool strict = true) => FromValue(strict ? 99 : 0);")]
    [InlineData("public static Self Parse(CharSpan s, System.Globalization.CultureInfo? culture = null, int radix = 10) => FromValue(99);")]
    [InlineData("public static Self Parse(CharSpan s, params int[] widths) => FromValue(99);")]
    [InlineData("public static Self Parse(in CharSpan s) => FromValue(99);")]
    [InlineData("public static Self Parse<T>(ReadOnlySpan<T> s) => FromValue(99);")]
    [InlineData("public static Self Parse<T>(ReadOnlySpan<T> s, bool strict = true) => FromValue(99);")]
    public void A_span_parser_that_can_be_called_with_one_argument_still_receives_those_calls(string member)
    {
        var type = GenerateAndLoad(GetShortOverloadSource(member));

        Assert.Equal(99, Invoke(type, "CallParse", [typeof(string)], null, "7"));
        Assert.NotNull(type.GetMethod("Parse", [typeof(ReadOnlySpan<char>), typeof(IFormatProvider)]));
    }

    [Theory]
    [InlineData("TryParse")]
    [InlineData("TryParseInvariant")]
    public void A_parser_for_a_more_specific_provider_cannot_make_the_generated_ones_accept_null(string name)
    {
        var type = GenerateAndLoad(GetShortOverloadSource(
            """
            public static bool TryParse(Text? s, System.Globalization.CultureInfo? culture, out Self result)
            {
                result = FromValue(99);
                return true;
            }
            """));
        var method = type.GetMethod(name, [typeof(string), type.MakeByRefType()])!;

        Assert.Equal(false, method.Invoke(null, [null, null]));
        object?[] arguments = ["7", null];
        Assert.Equal(true, method.Invoke(null, arguments));
        Assert.Equal(Create(type, 7), arguments[1]);
    }

    private static string GetShortOverloadSource(string member) =>
        $$"""
        [EquatableValue(MaxSerializedCharLength = 11)]
        public readonly partial struct Sample : IEquatableValue<Sample, int>
        {
            public static bool IsValidValue(int value) => true;
            public int ToValue() => (int)this;
            public static int CallParse(string text) => Parse(text.AsSpan()).ToValue();
            public static int CallParseInvariant(string text) => ParseInvariant(text.AsSpan()).ToValue();
            public static int CallTryParse(string text) => TryParse(text.AsSpan(), out Sample value) ? value.ToValue() : -1;
            public static int CallTryParseInvariant(string text) => TryParseInvariant(text.AsSpan(), out var value) ? value.ToValue() : -1;
            {{member}}
        }
        """;

    private Type GenerateAndLoad(string declaration)
    {
        return CompilationHelper.EmitAndLoad(Generate(declaration).NewCompilation).GetType("Members.Sample", throwOnError: true)!;
    }

    private SourceGenerationResult Generate(string declaration)
    {
        var compilation = CompilationHelper.CreateCompilation(
            """
            using System;
            using Axiotypic.Values;
            using CharSpan = System.ReadOnlySpan<char>;
            using Provider = System.IFormatProvider;
            using Self = Members.Sample;
            using Text = string;

            namespace Members;

            #nullable enable annotations

            """ + declaration,
            assemblyName: "Members" + Guid.NewGuid().ToString("N"));
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        WriteSyntax(result.NewCompilation.SyntaxTrees.Last());
        Assert.Empty(result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        return result;
    }

    private static object Create(Type type, int value)
    {
        return Invoke(type, "FromValue", [typeof(int)], null, value)!;
    }

    private static object? Invoke(Type type, string name, Type[] parameterTypes, object? instance, params object?[] arguments)
    {
        var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance, parameterTypes);
        Assert.NotNull(method);
        return method.Invoke(instance, arguments);
    }
}
