// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Reflection;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

/// <summary>
/// Checks generic code that requires one capability from a wrapper, for generated wrappers and for a hand-written one that
/// implements the .NET interfaces explicitly.
/// </summary>
public class GenericContractTests
{
    [Fact]
    public void Parsing_reaches_the_parser_of_the_type()
    {
        // Points trims a string and does not trim a span, so this text shows which parser ran.
        Assert.Equal(new Points(7), Parse<Points>(" 7 pt "));
        Assert.Equal(new Points(7), ParseWrapper<Points, int>(" 7 pt "));
        Assert.Equal(new Points(7), ValueParser.Parse<Points>(" 7 pt ", CultureInfo.InvariantCulture));
        Assert.Throws<FormatException>(() => ParseSpan<Points>(" 7 pt "));
        Assert.Equal(new Points(7), ParseSpan<Points>("7 pt"));

        Assert.Throws<FormatException>(() => Parse<Points>("7"));
        Assert.Throws<FormatException>(() => ParseSpan<Points>("7"));
        Assert.Throws<FormatException>(() => ParseWrapper<Points, int>("7"));

        Assert.Equal(AddableInt32Value.FromValue(-7), Parse<AddableInt32Value>("-7"));
        Assert.Equal(UInt16Value.FromValue(7), ParseSpan<UInt16Value>("7"));
        Assert.Throws<FormatException>(() => Parse<UInt16Value>("-7"));

        // The underlying int accepts zero, and the wrapper does not.
        Assert.Throws<FormatException>(() => Parse<OneBasedIndex>("0"));
    }

    // C# prefers the methods of ISpanParsable to those of IParsable, which it inherits, and a string converts to a span. The
    // README tells callers to call the string parser through IParsable or ValueParser instead.
    [Fact]
    public void A_string_reaches_the_span_parser_if_a_method_requires_IValue()
    {
        Assert.Equal(new Points(7), ParseDirectly<Points, int>("7 pt"));
        Assert.Throws<FormatException>(() => ParseDirectly<Points, int>(" 7 pt "));
        Assert.False(TryParseDirectly<Points, int>(" 7 pt "));
        Assert.True(ValueParser.TryParse<Points>(" 7 pt ", CultureInfo.InvariantCulture, out var points));
        Assert.Equal(new Points(7), points);

        static TValue ParseDirectly<TValue, T>(string text)
            where TValue : struct, IValue<TValue, T>
            where T : IEquatable<T>
            => TValue.Parse(text, CultureInfo.InvariantCulture);

        static bool TryParseDirectly<TValue, T>(string text)
            where TValue : struct, IValue<TValue, T>
            where T : IEquatable<T>
            => TValue.TryParse(text, CultureInfo.InvariantCulture, out _);
    }

    [Fact]
    public void Formatting_reaches_the_formatter_of_the_type()
    {
        Assert.Equal("007 pt", Format(new Points(7), "D3"));
        Assert.Equal("007 pt", FormatSpan(new Points(7), "D3"));
        Assert.Equal("007 pt", FormatWrapper<Points, int>(new Points(7), "D3"));

        Assert.Equal("-007", Format(AddableInt32Value.FromValue(-7), "D3"));
        Assert.Equal("007", FormatSpan(UInt16Value.FromValue(7), "D3"));
    }

    [Fact]
    public void Equality_needs_only_IEquatable()
    {
        Assert.True(AreEqual(new Points(7), new Points(7)));
        Assert.False(AreEqual(AddableInt32Value.FromValue(7), AddableInt32Value.FromValue(-7)));
        Assert.True(AreEqual(UInt16Value.FromValue(7), UInt16Value.FromValue(7)));

        // Code that requires the contract of the generator can still compare wrappers.
        Assert.True(AreEqualValues<UInt16Value, ushort>(UInt16Value.FromValue(7), UInt16Value.FromValue(7)));

        static bool AreEqual<T>(T left, T right) where T : IEquatable<T> => left.Equals(right);

        static bool AreEqualValues<TValue, T>(TValue left, TValue right)
            where TValue : struct, IEquatableValue<TValue, T>
            where T : IEquatable<T>, IEqualityOperators<T, T, bool>, ISpanFormattable, ISpanParsable<T>
            => left == right && left.Equals(right);
    }

    [Fact]
    public void Sums_and_averages_accept_a_wrapper_whose_only_operator_is_addition()
    {
        Points[] values = [new(2), new(3), new(5)];

        foreach (var source in (IEnumerable<Points>[])[values, values.ToList(), values.Where(_ => true)])
        {
            Assert.Equal(new Points(10), source.Sum<Points, int>());
            Assert.Equal(10, source.SumPrimitives<Points, int>());
            Assert.Equal(3, source.AveragePrimitives<Points, int, long>());
        }

        Assert.Equal(new Points(10), ValueCollectionExtensions.Sum<Points, int>(values.AsSpan()));
        Assert.Equal(10, ValueCollectionExtensions.SumPrimitives<Points, int>(values.AsSpan()));
        Assert.Equal(3, ValueCollectionExtensions.AveragePrimitives<Points, int>(values));

        // Each amount is valid, and their sum is not.
        Assert.Throws<InvalidCastException>(() => new Points[] { new(600), new(600) }.Sum<Points, int>());
    }

    [Fact]
    public void Sums_of_signed_and_unsigned_values_are_checked()
    {
        AddableInt32Value[] signed = [AddableInt32Value.FromValue(5), AddableInt32Value.FromValue(-7)];
        UInt16Value[] unsigned = [UInt16Value.FromValue(ushort.MaxValue), UInt16Value.FromValue(1)];

        Assert.Equal(AddableInt32Value.FromValue(-2), SumAddable<AddableInt32Value, int>(signed));
        Assert.Throws<OverflowException>(() => SumAddable<UInt16Value, ushort>(unsigned));
        Assert.Throws<OverflowException>(() => SumAddable<UInt16Value, ushort>(unsigned.Where(_ => true)));

        // Generic code written for the wider contract still compiles.
        static TValue SumAddable<TValue, T>(IEnumerable<TValue> values)
            where TValue : struct, IAddableValue<TValue, T>
            where T : struct, INumber<T>
            => values.Sum<TValue, T>();
    }

    // If an interface declares a member that it also inherits, the interface that a caller names decides which one runs.
    [Fact]
    public void No_interface_hides_a_member_that_it_inherits()
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        var hidden =
            from contract in typeof(IValue<,>).Assembly.GetExportedTypes()
            where contract.IsInterface
            from method in contract.GetMethods(Declared)
            from inherited in contract.GetInterfaces().SelectMany(static parent => parent.GetMethods(Declared))
            where method.Name == inherited.Name
                && method.GetParameters().Select(static parameter => parameter.ParameterType)
                    .SequenceEqual(inherited.GetParameters().Select(static parameter => parameter.ParameterType))
            select $"{contract.Name}.{method}";

        Assert.Empty(hidden);
    }

    private static T Parse<T>(string text) where T : IParsable<T> => T.Parse(text, CultureInfo.InvariantCulture);

    private static T ParseSpan<T>(ReadOnlySpan<char> text) where T : ISpanParsable<T> => T.Parse(text, CultureInfo.InvariantCulture);

    private static TValue ParseWrapper<TValue, T>(string text)
        where TValue : struct, IValue<TValue, T>
        where T : IEquatable<T>
        => Parse<TValue>(text);

    private static string Format<T>(T value, string? format) where T : IFormattable =>
        value.ToString(format, CultureInfo.InvariantCulture);

    private static string FormatSpan<T>(T value, string? format) where T : ISpanFormattable
    {
        Span<char> buffer = stackalloc char[32];
        Assert.True(value.TryFormat(buffer, out var written, format, CultureInfo.InvariantCulture));
        return buffer[..written].ToString();
    }

    private static string FormatWrapper<TValue, T>(TValue value, string? format)
        where TValue : struct, IValue<TValue, T>
        where T : IEquatable<T>
        => value.ToString(format, CultureInfo.InvariantCulture);

    // Stands for a type in another library. Its text differs from that of the underlying int, its string parser trims and its
    // span parser does not, and it supports addition only.
    private readonly record struct Points(int Amount) : IValue<Points, int>, IAdditionOperators<Points, Points, Points>
    {
        private const string Unit = " pt";

        public static int MaxSerializedCharLength => 16;

        public static bool IsValidValue(int value) => value is >= 0 and <= 1000;

        public static bool TryFromValue(int value, out Points result)
        {
            result = new(value);
            return IsValidValue(value);
        }

        public static Points operator +(Points left, Points right) => new(checked(left.Amount + right.Amount));

        static int IConvertibleTo<Points, int>.ConvertTo(Points value) => value.Amount;

        static explicit ITryConvertibleFrom<Points, int>.operator Points(int value) => new(value);

        static Points IParsable<Points>.Parse(string s, IFormatProvider? provider) => Read(s.Trim(), provider);

        static bool IParsable<Points>.TryParse(string? s, IFormatProvider? provider, out Points result) =>
            TryRead(s?.Trim(), provider, out result);

        static Points ISpanParsable<Points>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Read(s, provider);

        static bool ISpanParsable<Points>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Points result) =>
            TryRead(s, provider, out result);

        string IFormattable.ToString(string? format, IFormatProvider? formatProvider) =>
            Amount.ToString(format, formatProvider) + Unit;

        bool ISpanFormattable.TryFormat(
            Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        {
            var text = Amount.ToString(format.ToString(), provider) + Unit;
            charsWritten = text.TryCopyTo(destination) ? text.Length : 0;
            return charsWritten > 0;
        }

        private static Points Read(ReadOnlySpan<char> s, IFormatProvider? provider) =>
            TryRead(s, provider, out var result) ? result : throw new FormatException();

        private static bool TryRead(ReadOnlySpan<char> s, IFormatProvider? provider, out Points result)
        {
            result = default;
            return s.EndsWith(Unit, StringComparison.Ordinal)
                && int.TryParse(s[..^Unit.Length], NumberStyles.None, provider, out var amount)
                && TryFromValue(amount, out result);
        }
    }
}
