// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Values.Generators.Tests;

/// <summary>
/// Checks that <see cref="ValueParser"/> gives the same answer from <c>Parse</c> and <c>TryParse</c>, for wrappers built
/// with this generator and for wrappers with the calls that version 0.27.0 wrote.
/// </summary>
public sealed class ValueParserAgreementTests
{
    // Each method returns the result of TryParse and of Parse, then how often each one validated a value.
    private const string Caller =
        """

        public static class Caller
        {
            public static object?[] Chars(string text, IFormatProvider? provider)
            {
                Sample.Checks = 0;
                var ok = ValueParser.TryParse<Sample>(text.AsSpan(), provider, out var tried);
                var tryChecks = Sample.Checks;
                return [ok, tried, Run(() => ValueParser.Parse<Sample>(text.AsSpan(), provider)),
                    Run(() => ValueParser.Parse<Sample, Underlying>(text.AsSpan(), provider)), tryChecks, Sample.Checks];
            }

            public static object?[] String(string? text, IFormatProvider? provider)
            {
                Sample.Checks = 0;
                var ok = ValueParser.TryParse<Sample>(text, provider, out var tried);
                var tryChecks = Sample.Checks;
                return [ok, tried, Run(() => ValueParser.Parse<Sample>(text!, provider)),
                    Run(() => ValueParser.Parse<Sample, Underlying>(text!, provider)), tryChecks, Sample.Checks];
            }
        #if UTF8

            public static object?[] Utf8(string text, IFormatProvider? provider)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(text);
                Sample.Checks = 0;
                var ok = ValueParser.TryParse<Sample>(bytes, provider, out var tried);
                var tryChecks = Sample.Checks;
                return [ok, tried, Run(() => ValueParser.Parse<Sample>(bytes, provider)),
                    Run(() => Sample.Parse(bytes, provider)), tryChecks, Sample.Checks];
            }
        #endif

            private static object Run(Func<Sample> parse)
            {
                try
                {
                    return parse();
                }
                catch (Exception exception)
                {
                    return exception.GetType();
                }
            }
        }
        """;

    public static TheoryData<bool, string> Declarations => new()
    {
        { false, "public static bool " },
        { false, "explicit" },
        { true, "public static bool " },
        { true, "explicit" },
    };

    [Theory]
    [MemberData(nameof(Declarations))]
    public void A_declared_parser_for_spans_decides_what_both_methods_accept(bool legacy, string declaration)
    {
        var method = declaration == "explicit" ? "static bool ISpanParsable<Sample>." : declaration;
        var caller = Load(
            legacy,
            "Axiotypic.CharSequence",
            $$"""
            {{method}}TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Sample result)
            {
                if (s.SequenceEqual("no"))
                {
                    result = new(new("no"), true);
                    return false;
                }

                return ValueParser.TryParseUnderlying<Sample, Underlying>(s.Trim(), provider, out result);
            }
            """);

        // The type limits text to three characters, after its parser trims it.
        foreach (var representation in (string[])["Chars", "String"])
        {
            AssertBothGive("a", caller, representation, " a ", provider: null);
            AssertBothGive("abc", caller, representation, "   abc   ", provider: null);
            AssertBothReject(caller, representation, " abcd ", checks: 0, provider: null);
            AssertBothReject(caller, representation, "no", checks: 0, provider: null);
            AssertBothReject(caller, representation, " ! ", checks: 1, provider: null);
        }

        AssertBothRejectNull(caller);
    }

    [Theory]
    [MemberData(nameof(Declarations))]
    public void A_declared_parser_for_strings_decides_what_both_methods_accept(bool legacy, string declaration)
    {
        var method = declaration == "explicit" ? "static bool IParsable<Sample>." : declaration;
        var caller = Load(
            legacy,
            "Axiotypic.CharSequence",
            $$"""
            {{method}}TryParse(string? s, IFormatProvider? provider, out Sample result)
            {
                if (s is null)
                {
                    result = new(new("nil"), true);
                    return true;
                }

                return ValueParser.TryParseUnderlying<Sample, Underlying>(s.Trim(), provider, out result);
            }
            """);

        AssertBothGive("a", caller, "String", " a ", provider: null);
        AssertBothReject(caller, "String", " abcd ", checks: 0, provider: null);
        AssertBothRejectNull(caller);

        // The generated parser for spans has no reason to trim.
        AssertBothGive(" a ", caller, "Chars", " a ", provider: null);
    }

    [Theory]
    [MemberData(nameof(Declarations))]
    public void A_declared_parser_for_Utf8_decides_what_both_methods_accept(bool legacy, string declaration)
    {
        var method = declaration == "explicit" ? "static bool IUtf8SpanParsable<Sample>." : declaration;
        var caller = Load(
            legacy,
            "Axiotypic.AsciiString",
            $$"""
            public static int MaxSerializedByteLength => 3;

            {{method}}TryParse(ReadOnlySpan<byte> s, IFormatProvider? provider, out Sample result)
                => ValueParser.TryParseUnderlying<Sample, Underlying>(s.Trim((byte)' '), provider, out result);
            """,
            utf8: true);

        AssertBothGive("a", caller, "Utf8", " a ", provider: null);
        AssertBothGive("abc", caller, "Utf8", "   abc   ", provider: null);
        AssertBothReject(caller, "Utf8", " abcd ", checks: 0, provider: null);
        AssertBothReject(caller, "Utf8", " ! ", checks: 1, provider: null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Generated_parsers_agree_and_receive_the_provider(bool legacy)
    {
        var comma = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = " " };
        var caller = Load(legacy, "decimal", "public static int MaxSerializedByteLength => 3;", utf8: true);

        foreach (var representation in (string[])["Chars", "String", "Utf8"])
        {
            AssertBothGive("1.5", caller, representation, "1,5", comma);
            AssertBothReject(caller, representation, "1.5", checks: 0, comma);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Generated_parsers_for_strings_keep_the_string(bool legacy)
    {
        var caller = Load(legacy, "Axiotypic.CharSequence", "");
        var text = new string('a', 3);

        Assert.All(Call(caller, "String", text, null).AsSpan(1, 3).ToArray(), value => Assert.Same(text, value!.ToString()));
    }

    private static void AssertBothGive(
        string expected, Type caller, string representation, string text, IFormatProvider? provider)
    {
        var results = Call(caller, representation, text, provider);

        Assert.Equal(true, results[0]);
        Assert.Equal(expected, ((IFormattable)results[1]!).ToString(null, CultureInfo.InvariantCulture));
        Assert.Equal(results[1], results[2]);
        Assert.Equal(results[1], results[3]);
        AssertChecks(1, results);
    }

    private static void AssertBothReject(
        Type caller, string representation, string text, int checks, IFormatProvider? provider)
    {
        var results = Call(caller, representation, text, provider);

        Assert.Equal(false, results[0]);
        Assert.Equal(Activator.CreateInstance(results[1]!.GetType()), results[1]);
        Assert.Equal(typeof(FormatException), results[2]);
        Assert.Equal(typeof(FormatException), results[3]);
        AssertChecks(checks, results);
    }

    private static void AssertBothRejectNull(Type caller)
    {
        var results = Call(caller, "String", null, null);

        Assert.Equal(false, results[0]);
        Assert.Equal(Activator.CreateInstance(results[1]!.GetType()), results[1]);
        Assert.Equal(typeof(ArgumentNullException), results[2]);
        Assert.Equal(typeof(ArgumentNullException), results[3]);
        AssertChecks(0, results);
    }

    private static void AssertChecks(int each, object?[] results)
    {
        Assert.Equal(each, results[4]);
        Assert.Equal(3 * each, results[5]);
    }

    private static object?[] Call(Type caller, string representation, string? text, IFormatProvider? provider)
    {
        return (object?[])caller.GetMethod(representation)!.Invoke(null, [text, provider])!;
    }

    private static Type Load(bool legacy, string underlying, string members, bool utf8 = false)
    {
        var source =
            (utf8 ? "#define UTF8\n" : "") +
            $$"""
            using System;
            using Axiotypic;
            using Axiotypic.Values;
            using Underlying = {{underlying}};

            #nullable enable

            namespace Members;

            [EquatableValue(MaxSerializedCharLength = 3)]
            public readonly partial struct Sample : IEquatableValue<Sample, Underlying>{{(utf8 ? ", IUtf8SpanSerializable<Sample>" : "")}}
            {
                public static int Checks { get; set; }

                public static bool IsValidValue(Underlying value)
                {
                    Checks++;
                    return value.ToString() != "!";
                }

                {{members}}
            }

            """ + Caller;
        var compilation = CompilationHelper.CreateCompilation(source, assemblyName: "Members" + Guid.NewGuid().ToString("N"));
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);
        Assert.Empty(result.Diagnostics);

        var generated = legacy ? UseLegacyCalls(result.NewCompilation) : result.NewCompilation;
        Assert.Equal(legacy, generated.GetDiagnostics(TestContext.Current.CancellationToken).Any(static diagnostic => diagnostic.Id == "CS0618"));

        return CompilationHelper.EmitAndLoad(generated).GetType("Members.Caller", throwOnError: true)!;
    }

    // Version 0.27.0 generated and documented these names, so a wrapper built with it refers to the same methods.
    private static Compilation UseLegacyCalls(Compilation compilation)
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            var text = tree.ToString()
                .Replace("return global::Axiotypic.Values.ValueParser.TryParseUnderlying<", "return global::Axiotypic.Values.ValueParser.TryParseString<", StringComparison.Ordinal)
                .Replace("ValueParser.TryParseUnderlying<", "ValueParser.TryParse<", StringComparison.Ordinal);
            compilation = compilation.ReplaceSyntaxTree(
                tree, CSharpSyntaxTree.ParseText(text, (CSharpParseOptions)tree.Options, tree.FilePath));
        }

        return compilation;
    }
}
