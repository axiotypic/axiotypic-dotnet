// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

internal sealed record TextCodec<T>(Func<ReadOnlySpan<char>, CultureInfo, T> Parse, Func<T, CultureInfo, string> Format);

// Each supported scalar and its NA counterpart have a closed, typed codec even under Native AOT.
internal static class TextCodecs
{
    private static readonly Dictionary<Type, object> s_codecs = Create();

    internal static TextCodec<T> Get<T>() =>
        s_codecs.TryGetValue(typeof(T), out object? codec) ? (TextCodec<T>)codec
        : throw new ArgumentException($"No text format is defined for {typeof(T)}. Use a converter from string.");

    private static Dictionary<Type, object> Create()
    {
        var codecs = new Dictionary<Type, object>();
        Integer<sbyte>();
        Integer<byte>();
        Integer<short>();
        Integer<ushort>();
        Integer<int>();
        Integer<uint>();
        Integer<long>();
        Integer<ulong>();
        Integer<Int128>();
        Integer<UInt128>();
        Float<Half>();
        Float<float>();
        Float<double>();
        Value<string>(static (s, _) => s.ToString(), static (s, _) => s);
        Value<char>(static (s, _) => s.Length == 1 ? s[0] : throw new FormatException(), static (c, _) => c.ToString());
        Value<bool>(static (s, _) => bool.Parse(ScalarText(s)), static (b, _) => b ? "true" : "false");
        Value<decimal>(TextDecimal.Parse, static (d, culture) => d.ToString(culture));
        Value<DateOnly>(static (s, _) => DateOnly.ParseExact(ScalarText(s), "O", CultureInfo.InvariantCulture),
            static (d, _) => d.ToString("O", CultureInfo.InvariantCulture));
        Value<DateTime>(ParseDateTime, FormatDateTime);
        Value<DateTimeOffset>(ParseOffset,
            static (d, _) => d.ToString("O", CultureInfo.InvariantCulture));
        Pair<DateTime64, NaInt<DateTime64>>(
            static (s, _) => DateTime64.Parse(ScalarText(s), CultureInfo.InvariantCulture), static (d, _) => d.ToString(),
            static d => NaInt<DateTime64>.TryFromValue(d, out var value) ? value : throw new OverflowException(),
            static d => (DateTime64)d);
        return codecs;

        void Pair<T, TNa>(Func<ReadOnlySpan<char>, CultureInfo, T> parse, Func<T, CultureInfo, string> format,
            Func<T, TNa> wrap, Func<TNa, T> unwrap)
        {
            codecs.Add(typeof(T), new TextCodec<T>(parse, format));
            codecs.Add(typeof(TNa), new TextCodec<TNa>((text, culture) => wrap(parse(text, culture)),
                (value, culture) => format(unwrap(value), culture)));
        }

        void Value<T>(Func<ReadOnlySpan<char>, CultureInfo, T> parse, Func<T, CultureInfo, string> format)
            where T : IEquatable<T>, IComparable<T>, ISpanParsable<T> =>
            Pair<T, NaValue<T>>(parse, format, static value => value, static value => value.Value);

        void Integer<T>() where T : struct, IBinaryInteger<T>, IMinMaxValue<T> =>
            Pair<T, NaInt<T>>(static (text, culture) => T.Parse(ScalarText(text), NumberStyles.AllowLeadingSign, culture),
                static (value, culture) => value.ToString(null, culture),
                static value => NaInt<T>.TryFromValue(value, out var result) ? result : throw new OverflowException(),
                static value => (T)value);

        void Float<T>() where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
            Pair<T, NaFloat<T>>(ParseFloat<T>, static (value, culture) => value.ToString("R", culture),
                NaFloat<T>.FromValue, static value => value);
    }

    private static T ParseFloat<T>(ReadOnlySpan<char> text, CultureInfo culture) where T : struct, IFloatingPointIeee754<T>
    {
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        var value = T.Parse(ScalarText(text), styles, culture);
        if (T.IsNaN(value))
        {
            // NaN is missing in a frame. Only an explicit token may create it from text.
            throw new FormatException();
        }

        if (T.IsInfinity(value) && !text.SequenceEqual(value.ToString("R", culture)))
        {
            throw new OverflowException();
        }

        return value;
    }

    // Some runtime parsers ignore a trailing NUL. Text and character columns retain it as data.
    private static ReadOnlySpan<char> ScalarText(ReadOnlySpan<char> text) =>
        text.Contains('\0') ? throw new FormatException() : text;

    private static DateTimeOffset ParseOffset(ReadOnlySpan<char> text, CultureInfo _)
    {
        // ParseExact with "O" otherwise supplies the machine's local offset when the input has none.
        if (!text.EndsWith("Z", StringComparison.Ordinal) && (text.Length < 6 || text[^6] is not ('+' or '-')))
        {
            throw new FormatException();
        }

        return DateTimeOffset.ParseExact(ScalarText(text), "O", CultureInfo.InvariantCulture);
    }

    private static DateTime ParseDateTime(ReadOnlySpan<char> text, CultureInfo _)
    {
        var value = DateTime.ParseExact(ScalarText(text), "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return value.Kind == DateTimeKind.Local ? throw new FormatException() : value;
    }

    private static string FormatDateTime(DateTime value, CultureInfo _)
    {
        if (value.Kind == DateTimeKind.Local)
        {
            throw new InvalidOperationException("Use DateTimeOffset or convert local dates to UTC before writing text.");
        }

        return value.ToString("O", CultureInfo.InvariantCulture);
    }
}
