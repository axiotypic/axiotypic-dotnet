// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values;

/// <summary>
/// Helpers for parsing <see cref="IValue{TValue, T}"/> instances from text.
/// </summary>
public static class ValueParser
{
    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified character span
    /// using the current culture format provider.
    /// </summary>
    public static bool TryParse<TValue, T>(
        ReadOnlySpan<char> s,
        out TValue result)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TryParse<TValue, T>(s, null, out result);
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified character span,
    /// throwing a <see cref="FormatException"/> if the input cannot be parsed.
    /// </summary>
    public static TValue Parse<TValue, T>(ReadOnlySpan<char> s, IFormatProvider? provider)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        if (TValue.TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<TValue>($"Invalid {typeof(TValue).Name} value.");
    }

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified character span
    /// using the supplied format provider.
    /// </summary>
    public static bool TryParse<TValue, T>(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        if (IsTooLong<TValue, T>(s.Length))
        {
            result = default;
            return false;
        }

        if (T.TryParse(s, provider, out var valueResult) && TValue.TryFromValue(valueResult, out result))
        {
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified string,
    /// throwing a <see cref="FormatException"/> if the input cannot be parsed.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    public static TValue Parse<TValue, T>(string s, IFormatProvider? provider)
        where T : IEquatable<T>, IParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        ArgumentNullException.ThrowIfNull(s);

        if (TryParseText<TValue>(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<TValue>($"Invalid {typeof(TValue).Name} value.");

        // On IValue, the span overload hides the string overload inherited from IParsable.
        static bool TryParseText<TSelf>(string text, IFormatProvider? formatProvider, out TSelf value)
            where TSelf : struct, IParsable<TSelf> => TSelf.TryParse(text, formatProvider, out value);
    }

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified string using the supplied format provider,
    /// without copying the string if <typeparamref name="T"/> can keep it.
    /// </summary>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <typeparam name="T">The underlying type, whose <see cref="IParsable{TSelf}"/> method for strings reads
    /// <paramref name="s"/>.</typeparam>
    /// <param name="s">The text to parse. With an underlying type of <see cref="CharSequence"/> or <see cref="string"/>,
    /// the result refers to this string.</param>
    /// <param name="provider">The format provider for the underlying type, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if <paramref name="s"/> is a valid <typeparamref name="TValue"/>, or
    /// <see langword="false"/> if it is not valid or is <see langword="null"/>.</returns>
    public static bool TryParseString<TValue, T>(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, IParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        if (s is not null
            && !IsTooLong<TValue, T>(s.Length)
            && T.TryParse(s, provider, out var valueResult)
            && TValue.TryFromValue(valueResult, out result))
        {
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified UTF-8 byte span.
    /// </summary>
    public static bool TryParse<TValue, T>(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, IUtf8SpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        if (typeof(T) == typeof(AsciiString)
            && TValue.MaxSerializedCharLength > 0
            && utf8Text.Length > TValue.MaxSerializedCharLength)
        {
            result = default;
            return false;
        }

        if (T.TryParse(utf8Text, provider, out var valueResult) && TValue.TryFromValue(valueResult, out result))
        {
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified UTF-8 byte span,
    /// throwing a <see cref="FormatException"/> if the input cannot be parsed.
    /// </summary>
    public static TValue Parse<TValue>(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider)
        where TValue : struct, IUtf8SpanParsable<TValue>
    {
        if (TValue.TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<TValue>($"Invalid {typeof(TValue).Name} value.");
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified UTF-8 byte span,
    /// throwing a <see cref="FormatException"/> if the input cannot be parsed.
    /// </summary>
    public static TValue Parse<TValue, T>(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider)
        where T : IEquatable<T>, IUtf8SpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        if (TryParse<TValue, T>(utf8Text, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<TValue>($"Invalid {typeof(TValue).Name} value.");
    }

    // These underlying types hold the characters of the text, so text above the limit cannot be a valid value.
    private static bool IsTooLong<TValue, T>(int length)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return (typeof(T) == typeof(AsciiString) || typeof(T) == typeof(CharSequence) || typeof(T) == typeof(string))
            && TValue.MaxSerializedCharLength > 0
            && length > TValue.MaxSerializedCharLength;
    }
}
