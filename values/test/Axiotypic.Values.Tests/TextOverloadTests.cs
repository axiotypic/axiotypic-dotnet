// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Axiotypic.Values.TestValues;
using Axiotypic.Values.Units;

namespace Axiotypic.Values;

/// <summary>
/// Checks that every value type that can be parsed has the overloads of <see cref="DateOnly"/>, and that they agree.
/// </summary>
public class TextOverloadTests
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    // Text that reads the same in every culture, and comes back unchanged when the value is formatted.
    private static readonly Dictionary<Type, string> s_examples = new()
    {
        [typeof(AgeInMonths)] = "2:6",
        [typeof(AlphaCode)] = "abc",
        [typeof(AlphaNumericCode)] = "abc123",
        [typeof(Code)] = "A 1",
        [typeof(ContainsPattern)] = "flower* AND petal*",
        [typeof(DateMonthOnly)] = "2026-03",
        [typeof(EmailAddress)] = "reader@example.org",
        [typeof(Etag)] = "\"abc\"",
        [typeof(Identifier)] = "sg_YTRBuEVPtNac6vF",
        [typeof(Label)] = "A label",
        [typeof(LikePattern)] = "abc%",
        [typeof(Tag)] = "abc",
        [typeof(UriAsciiPath)] = "abc/def",
#pragma warning disable CS0618 // The old name of UriSlug is still public.
        [typeof(UriPath)] = "abc-def",
#pragma warning restore CS0618
        [typeof(UriSlug)] = "abc-def",
        [typeof(YearDate)] = "2026-03-04",
        [typeof(Length)] = "25 mm",
        [typeof(Mass)] = "25g",
        [typeof(Volume)] = "25 mL",
        [typeof(UnitCode)] = "mg/dL",
    };

    private delegate bool TryParseString<T>(string? s, out T result);

    private delegate bool TryParseStringWithProvider<T>(string? s, IFormatProvider? provider, out T result);

    private delegate bool TryParseSpan<T>(ReadOnlySpan<char> s, out T result);

    private delegate bool TryParseSpanWithProvider<T>(ReadOnlySpan<char> s, IFormatProvider? provider, out T result);

    private delegate bool TryFormatShort<T>(ref T value, Span<char> destination, out int charsWritten);

    public static TheoryData<Type> Types => [.. s_examples.Keys];

    // A wrapper that gets every overload from the generator.
    public static TheoryData<Type, string> Examples
        => [.. s_examples.Select(static pair => (pair.Key, pair.Value)), (typeof(AddableInt32Value), "25")];

    [Fact]
    public void Every_type_that_can_be_parsed_is_checked()
    {
        var types = typeof(Tag).Assembly.GetExportedTypes().Where(static type => type.GetInterfaces().Any(static contract
            => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IParsable<>)));

        Assert.Equal(types.Select(static type => type.Name).Order(), s_examples.Keys.Select(static type => type.Name).Order());
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void Each_type_has_the_same_overloads_and_parameter_names(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var result = type.MakeByRefType();

        AssertMethod("Parse", PublicStatic, type, (typeof(string), "s"));
        AssertMethod("Parse", PublicStatic, type, (typeof(string), "s"), (typeof(IFormatProvider), "provider"));
        AssertMethod("Parse", PublicStatic, type, (typeof(ReadOnlySpan<char>), "s"));
        AssertMethod("Parse", PublicStatic, type, (typeof(ReadOnlySpan<char>), "s"), (typeof(IFormatProvider), "provider"));
        AssertMethod("TryParse", PublicStatic, typeof(bool), (typeof(string), "s"), (result, "result"));
        AssertMethod("TryParse", PublicStatic, typeof(bool),
            (typeof(string), "s"), (typeof(IFormatProvider), "provider"), (result, "result"));
        AssertMethod("TryParse", PublicStatic, typeof(bool), (typeof(ReadOnlySpan<char>), "s"), (result, "result"));
        AssertMethod("TryParse", PublicStatic, typeof(bool),
            (typeof(ReadOnlySpan<char>), "s"), (typeof(IFormatProvider), "provider"), (result, "result"));
        AssertMethod("TryFormat", PublicInstance, typeof(bool),
            (typeof(Span<char>), "destination"), (typeof(int).MakeByRefType(), "charsWritten"));
        AssertMethod("TryFormat", PublicInstance, typeof(bool),
            (typeof(Span<char>), "destination"), (typeof(int).MakeByRefType(), "charsWritten"),
            (typeof(ReadOnlySpan<char>), "format"), (typeof(IFormatProvider), "provider"));
        Assert.NotNull(type.GetMethod("ToString", PublicInstance, [typeof(string), typeof(IFormatProvider)]));

        void AssertMethod(string name, BindingFlags flags, Type returnType, params (Type Type, string Name)[] parameters)
        {
            var signature = $"{type.Name}.{name}({string.Join(", ", parameters.Select(static p => p.Type.Name))})";
            var method = type.GetMethod(name, flags, [.. parameters.Select(static parameter => parameter.Type)]);
            Assert.True(method is not null, $"{signature} is missing.");
            Assert.Equal(returnType, method.ReturnType);
            Assert.Equal(parameters.Select(static parameter => parameter.Name), method.GetParameters().Select(static p => p.Name));
        }
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void The_compiler_knows_that_null_is_never_read_or_equal(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var parsers = type.GetMethods(PublicStatic)
            .Where(static method => method.Name.StartsWith("TryParse", StringComparison.Ordinal)
                && method.GetParameters()[0].ParameterType == typeof(string)
                // These two document that null gives an empty path.
                && method.Name != "TryParseSanitized");
        Assert.NotEmpty(parsers);
        Assert.All(parsers, static method => AssertNotNullWhenTrue(method.GetParameters()[0]));

        // The compiler writes Equals(object) for a record struct and allows no other.
        var equals = type.GetMethod("Equals", PublicInstance, [typeof(object)])!;
        if (type.GetMethod("PrintMembers", BindingFlags.NonPublic | BindingFlags.Instance) is null)
        {
            AssertNotNullWhenTrue(equals.GetParameters()[0]);
        }

        static void AssertNotNullWhenTrue(ParameterInfo parameter)
        {
            var attribute = parameter.GetCustomAttribute<NotNullWhenAttribute>();
            Assert.True(attribute is { ReturnValue: true }, $"{parameter.Member} has no [NotNullWhen(true)].");
        }
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void Every_overload_agrees(Type type, string text)
    {
        _ = typeof(TextOverloadTests).GetMethod(nameof(AssertOverloadsAgree), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type)
            .Invoke(null, BindingFlags.DoNotWrapExceptions, null, [text], null);
    }

    // The README has a table of these. A type not listed here passes the format to a date or a number.
    [Theory]
    [InlineData(typeof(Code), "anything", "A 1")]
    [InlineData(typeof(ContainsPattern), "anything", "flower* AND petal*")]
    [InlineData(typeof(EmailAddress), "anything", "reader@example.org")]
    [InlineData(typeof(Label), "anything", "A label")]
    [InlineData(typeof(LikePattern), "anything", "abc%")]
    [InlineData(typeof(UnitCode), "anything", "mg/dL")]
    [InlineData(typeof(AgeInMonths), "anything", "2:6")]
    [InlineData(typeof(AlphaCode), "U", "ABC")]
    [InlineData(typeof(AlphaNumericCode), "U", "ABC123")]
    [InlineData(typeof(Etag), "U", "\"ABC\"")]
    [InlineData(typeof(Identifier), "U", "SG_YTRBUEVPTNAC6VF")]
    [InlineData(typeof(Tag), "U", "ABC")]
    [InlineData(typeof(UriAsciiPath), "U", "ABC/DEF")]
    [InlineData(typeof(UriSlug), "U", "ABC-DEF")]
    [InlineData(typeof(AlphaCode), "anything", null)]
    [InlineData(typeof(AlphaNumericCode), "anything", null)]
    [InlineData(typeof(Etag), "anything", null)]
    [InlineData(typeof(Identifier), "anything", null)]
    [InlineData(typeof(Tag), "anything", null)]
    [InlineData(typeof(UriAsciiPath), "anything", null)]
    [InlineData(typeof(UriSlug), "anything", null)]
    public void Each_text_type_ignores_applies_or_refuses_a_format(Type type, string format, string? expected)
    {
        ArgumentNullException.ThrowIfNull(type);
        var value = (ISpanFormattable)type.GetMethod("Parse", PublicStatic, [typeof(string), typeof(IFormatProvider)])!
            .Invoke(null, [s_examples[type], CultureInfo.InvariantCulture])!;
        var buffer = new char[64];
        if (expected is null)
        {
            _ = Assert.Throws<FormatException>(() => value.ToString(format, null));
            _ = Assert.Throws<FormatException>(() => value.TryFormat(buffer, out _, format, null));
            return;
        }

        Assert.Equal(expected, value.ToString(format, null));
        Assert.True(value.TryFormat(buffer, out var written, format, null));
        Assert.Equal(expected, buffer.AsSpan(0, written).ToString());
    }

    private static void AssertOverloadsAgree<T>(string text)
        where T : struct, ISpanFormattable, ISpanParsable<T>, IEquatable<T>
    {
        var invariant = CultureInfo.InvariantCulture;
        var expected = ParseAny<T>(text);
        Assert.NotEqual(default, expected);
        Assert.Equal(expected, ParseAnySpan<T>(text));
        Assert.Equal(expected, Static<Func<string, T>>("Parse")(text));
        Assert.Equal(expected, Static<Func<string, IFormatProvider?, T>>("Parse")(text, invariant));
        Assert.Equal(expected, Static<Func<ReadOnlySpan<char>, T>>("Parse")(text));
        Assert.Equal(expected, Static<Func<ReadOnlySpan<char>, IFormatProvider?, T>>("Parse")(text, invariant));
        Assert.True(Static<TryParseString<T>>("TryParse")(text, out var result));
        Assert.Equal(expected, result);
        Assert.True(Static<TryParseStringWithProvider<T>>("TryParse")(text, invariant, out result));
        Assert.Equal(expected, result);
        Assert.True(Static<TryParseSpan<T>>("TryParse")(text, out result));
        Assert.Equal(expected, result);
        Assert.True(Static<TryParseSpanWithProvider<T>>("TryParse")(text, invariant, out result));
        Assert.Equal(expected, result);

        _ = Assert.Throws<ArgumentNullException>("s", () => Static<Func<string, T>>("Parse")(null!));
        _ = Assert.Throws<ArgumentNullException>("s", () => Static<Func<string, IFormatProvider?, T>>("Parse")(null!, null));
        Assert.False(Static<TryParseString<T>>("TryParse")(null, out result));
        Assert.Equal(default, result);
        Assert.False(Static<TryParseStringWithProvider<T>>("TryParse")(null, null, out result));
        Assert.Equal(default, result);

        Assert.Equal(text, expected.ToString(null, invariant));
        Assert.Equal(text, $"{expected}");
        var tryFormat = typeof(T).GetMethod("TryFormat", PublicInstance, [typeof(Span<char>), typeof(int).MakeByRefType()])!
            .CreateDelegate<TryFormatShort<T>>();
        for (var length = 0; length <= text.Length + 1; length++)
        {
            var fits = length >= text.Length;
            Span<char> destination = new char[length];
            Assert.Equal(fits, expected.TryFormat(destination, out var written, default, invariant));
            Assert.Equal(fits ? text : "", destination[..written].ToString());

            destination.Clear();
            Assert.Equal(fits, tryFormat(ref expected, destination, out written));
            Assert.Equal(fits ? text : "", destination[..written].ToString());
        }

        static TDelegate Static<TDelegate>(string name) where TDelegate : Delegate
        {
            Type[] parameters = [.. typeof(TDelegate).GetMethod("Invoke")!.GetParameters().Select(static p => p.ParameterType)];
            return typeof(T).GetMethod(name, BindingFlags.Public | BindingFlags.Static, parameters)!.CreateDelegate<TDelegate>();
        }
    }

    private static T ParseAny<T>(string text) where T : IParsable<T>
    {
        return T.Parse(text, CultureInfo.InvariantCulture);
    }

    private static T ParseAnySpan<T>(ReadOnlySpan<char> text) where T : ISpanParsable<T>
    {
        return T.Parse(text, CultureInfo.InvariantCulture);
    }
}
