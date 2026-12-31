// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values;

/// <summary>
/// Helpers for parsing <see cref="IValue{TValue, T}"/> instances from text.
/// </summary>
/// <remarks>
/// <para>
/// To parse a value, call <c>Parse</c> or <c>TryParse</c> with one type argument. Both call the <c>TryParse</c> method that
/// the value type declares for the same kind of text, even if it is an explicit implementation. They therefore accept the
/// same text and return the same value, including any trimming or other rule that the type adds.
/// </para>
/// <para>
/// To write the <c>TryParse</c> method of a value type, call <c>TryParseUnderlying</c>. It parses the underlying type and
/// checks the result, and never calls the value type's own parsers.
/// </para>
/// </remarks>
public static class ValueParser
{
    private const string UseTryParse =
        "This method ignores any TryParse that the value type declares, so it can disagree with Parse. To parse a value, call "
        + "TryParse<TValue>(s, provider, out result). Inside the value type's own TryParse, call "
        + "TryParseUnderlying<TValue, T>(s, provider, out result).";

    private const string UseTryParseWithProvider =
        "This method ignores any TryParse that the value type declares, so it can disagree with Parse. To parse a value, call "
        + "TryParse<TValue>(s, null, out result). Inside the value type's own TryParse, call "
        + "TryParseUnderlying<TValue, T>(s, null, out result).";

    private const string UseTryParseUtf8 =
        "This method ignores any UTF-8 TryParse that the value type declares. To parse a value type that implements "
        + "IUtf8SpanParsable<TValue>, call TryParse<TValue>(utf8Text, provider, out result). Inside the value type's own "
        + "TryParse, or if only the underlying type can read UTF-8, call "
        + "TryParseUnderlying<TValue, T>(utf8Text, provider, out result).";

    private const string UseParseUtf8 =
        "This method ignores any UTF-8 TryParse that the value type declares. If the value type implements "
        + "IUtf8SpanParsable<TValue>, call Parse<TValue>(utf8Text, provider). If only the underlying type can read UTF-8, call "
        + "TryParseUnderlying<TValue, T>(utf8Text, provider, out result) and throw FormatException if it returns false.";

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified character span with the type's own parser.
    /// </summary>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">The format provider to pass to the type's parser, or <see langword="null"/>.</param>
    /// <returns>The value that <see cref="TryParse{TValue}(ReadOnlySpan{char}, IFormatProvider?, out TValue)"/> gives for
    /// the same arguments.</returns>
    /// <exception cref="FormatException">The type's parser rejects <paramref name="s"/>.</exception>
    public static TValue Parse<TValue>(ReadOnlySpan<char> s, IFormatProvider? provider)
        where TValue : struct, ISpanParsable<TValue>
    {
        return TValue.TryParse(s, provider, out var result) ? result : ThrowInvalid<TValue>();
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified string with the type's own parser.
    /// </summary>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">The format provider to pass to the type's parser, or <see langword="null"/>.</param>
    /// <returns>The value that <see cref="TryParse{TValue}(string?, IFormatProvider?, out TValue)"/> gives for the same
    /// arguments.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The type's parser rejects <paramref name="s"/>.</exception>
    public static TValue Parse<TValue>(string s, IFormatProvider? provider)
        where TValue : struct, IParsable<TValue>
    {
        ArgumentNullException.ThrowIfNull(s);

        return TValue.TryParse(s, provider, out var result) ? result : ThrowInvalid<TValue>();
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified UTF-8 byte span with the type's own parser.
    /// </summary>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <param name="utf8Text">The UTF-8 text to parse.</param>
    /// <param name="provider">The format provider to pass to the type's parser, or <see langword="null"/>.</param>
    /// <returns>The value that <see cref="TryParse{TValue}(ReadOnlySpan{byte}, IFormatProvider?, out TValue)"/> gives for
    /// the same arguments.</returns>
    /// <exception cref="FormatException">The type's parser rejects <paramref name="utf8Text"/>.</exception>
    public static TValue Parse<TValue>(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
        where TValue : struct, IUtf8SpanParsable<TValue>
    {
        return TValue.TryParse(utf8Text, provider, out var result) ? result : ThrowInvalid<TValue>();
    }

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified character span with the type's own parser.
    /// </summary>
    /// <remarks>
    /// Do not call this from the type's own <c>TryParse</c>, because it would call itself without end. Call
    /// <see cref="TryParseUnderlying{TValue, T}(ReadOnlySpan{char}, IFormatProvider?, out TValue)"/> there.
    /// </remarks>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">The format provider to pass to the type's parser, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if the type's parser accepts <paramref name="s"/>.</returns>
    public static bool TryParse<TValue>(ReadOnlySpan<char> s, IFormatProvider? provider, out TValue result)
        where TValue : struct, ISpanParsable<TValue>
    {
        return TValue.TryParse(s, provider, out result) || Fail(out result);
    }

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified string with the type's own parser.
    /// </summary>
    /// <remarks>
    /// Do not call this from the type's own <c>TryParse</c>, because it would call itself without end. Call
    /// <see cref="TryParseUnderlying{TValue, T}(string?, IFormatProvider?, out TValue)"/> there.
    /// </remarks>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">The format provider to pass to the type's parser, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if the type's parser accepts <paramref name="s"/>, or <see langword="false"/> if it
    /// does not or <paramref name="s"/> is <see langword="null"/>.</returns>
    public static bool TryParse<TValue>([NotNullWhen(true)] string? s, IFormatProvider? provider, out TValue result)
        where TValue : struct, IParsable<TValue>
    {
        // Parse throws for null, so a parser that accepts null must not make this succeed.
        return (s is not null && TValue.TryParse(s, provider, out result)) || Fail(out result);
    }

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the specified UTF-8 byte span with the type's own parser.
    /// </summary>
    /// <remarks>
    /// Do not call this from the type's own <c>TryParse</c>, because it would call itself without end. Call
    /// <see cref="TryParseUnderlying{TValue, T}(ReadOnlySpan{byte}, IFormatProvider?, out TValue)"/> there.
    /// </remarks>
    /// <typeparam name="TValue">The value type to parse.</typeparam>
    /// <param name="utf8Text">The UTF-8 text to parse.</param>
    /// <param name="provider">The format provider to pass to the type's parser, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if the type's parser accepts <paramref name="utf8Text"/>.</returns>
    public static bool TryParse<TValue>(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out TValue result)
        where TValue : struct, IUtf8SpanParsable<TValue>
    {
        return TValue.TryParse(utf8Text, provider, out result) || Fail(out result);
    }

    /// <summary>
    /// Attempts to parse the underlying type from the specified character span and convert the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    /// <remarks>
    /// Use this to write the <c>TryParse</c> method of a value type. If the underlying type holds the text itself, this
    /// rejects text longer than <c>MaxSerializedCharLength</c> before parsing it.
    /// </remarks>
    /// <typeparam name="TValue">The value type to create.</typeparam>
    /// <typeparam name="T">The underlying type, which reads <paramref name="s"/>.</typeparam>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">The format provider for the underlying type, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if <typeparamref name="T"/> can read <paramref name="s"/> and
    /// <typeparamref name="TValue"/> accepts the result.</returns>
    public static bool TryParseUnderlying<TValue, T>(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return (!IsTooLong<TValue, T>(s.Length)
                && T.TryParse(s, provider, out var value)
                && TValue.TryFromValue(value, out result))
            || Fail(out result);
    }

    /// <summary>
    /// Attempts to parse the underlying type from the specified string and convert the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/> and without copying the
    /// string if <typeparamref name="T"/> can keep it.
    /// </summary>
    /// <remarks>
    /// Use this to write the <c>TryParse</c> method of a value type. If the underlying type holds the text itself, this
    /// rejects text longer than <c>MaxSerializedCharLength</c> before parsing it.
    /// </remarks>
    /// <typeparam name="TValue">The value type to create.</typeparam>
    /// <typeparam name="T">The underlying type, whose <see cref="IParsable{TSelf}"/> method for strings reads
    /// <paramref name="s"/>.</typeparam>
    /// <param name="s">The text to parse. With an underlying type of <see cref="CharSequence"/> or <see cref="string"/>,
    /// the result refers to this string.</param>
    /// <param name="provider">The format provider for the underlying type, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if <typeparamref name="T"/> can read <paramref name="s"/> and
    /// <typeparamref name="TValue"/> accepts the result, or <see langword="false"/> if not or if <paramref name="s"/> is
    /// <see langword="null"/>.</returns>
    public static bool TryParseUnderlying<TValue, T>(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, IParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return (s is not null
                && !IsTooLong<TValue, T>(s.Length)
                && T.TryParse(s, provider, out var value)
                && TValue.TryFromValue(value, out result))
            || Fail(out result);
    }

    /// <summary>
    /// Attempts to parse the underlying type from the specified UTF-8 byte span and convert the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    /// <remarks>
    /// Use this to write the UTF-8 <c>TryParse</c> method of a value type. If the underlying type is
    /// <see cref="AsciiString"/>, this rejects text longer than <c>MaxSerializedCharLength</c> before parsing it.
    /// </remarks>
    /// <typeparam name="TValue">The value type to create.</typeparam>
    /// <typeparam name="T">The underlying type, which reads <paramref name="utf8Text"/>.</typeparam>
    /// <param name="utf8Text">The UTF-8 text to parse.</param>
    /// <param name="provider">The format provider for the underlying type, or <see langword="null"/>.</param>
    /// <param name="result">The parsed value, or the default value if parsing fails.</param>
    /// <returns><see langword="true"/> if <typeparamref name="T"/> can read <paramref name="utf8Text"/> and
    /// <typeparamref name="TValue"/> accepts the result.</returns>
    public static bool TryParseUnderlying<TValue, T>(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, IUtf8SpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        // Only ASCII text has as many bytes as characters.
        return (!(typeof(T) == typeof(AsciiString) && IsTooLong<TValue, T>(utf8Text.Length))
                && T.TryParse(utf8Text, provider, out var value)
                && TValue.TryFromValue(value, out result))
            || Fail(out result);
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified character span with the type's own parser,
    /// as <see cref="Parse{TValue}(ReadOnlySpan{char}, IFormatProvider?)"/> does.
    /// </summary>
    /// <exception cref="FormatException">The type's parser rejects <paramref name="s"/>.</exception>
    public static TValue Parse<TValue, T>(ReadOnlySpan<char> s, IFormatProvider? provider)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return Parse<TValue>(s, provider);
    }

    /// <summary>
    /// Parses a <typeparamref name="TValue"/> from the specified string with the type's own parser,
    /// as <see cref="Parse{TValue}(string, IFormatProvider?)"/> does.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The type's parser rejects <paramref name="s"/>.</exception>
    public static TValue Parse<TValue, T>(string s, IFormatProvider? provider)
        where T : IEquatable<T>, IParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return Parse<TValue>(s, provider);
    }

    // Assemblies built with version 0.27.0 or earlier call the methods below from the TryParse that the generator wrote for
    // each value type. If these methods called the value type's own TryParse, those assemblies would overflow the stack.

    /// <summary>
    /// Attempts to parse the underlying type from the specified character span with the current culture and convert the
    /// result to a <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    [Obsolete(UseTryParseWithProvider)]
    public static bool TryParse<TValue, T>(
        ReadOnlySpan<char> s,
        out TValue result)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TryParseUnderlying<TValue, T>(s, null, out result);
    }

    /// <summary>
    /// Attempts to parse the underlying type from the specified character span and convert the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    [Obsolete(UseTryParse)]
    public static bool TryParse<TValue, T>(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, ISpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TryParseUnderlying<TValue, T>(s, provider, out result);
    }

    /// <summary>
    /// Attempts to parse the underlying type from the specified string and convert the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    [Obsolete(UseTryParse)]
    public static bool TryParseString<TValue, T>(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, IParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TryParseUnderlying<TValue, T>(s, provider, out result);
    }

    /// <summary>
    /// Attempts to parse the underlying type from the specified UTF-8 byte span and convert the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    [Obsolete(UseTryParseUtf8)]
    public static bool TryParse<TValue, T>(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider,
        out TValue result)
        where T : IEquatable<T>, IUtf8SpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TryParseUnderlying<TValue, T>(utf8Text, provider, out result);
    }

    /// <summary>
    /// Parses the underlying type from the specified UTF-8 byte span and converts the result to a
    /// <typeparamref name="TValue"/>, without calling the parsers of <typeparamref name="TValue"/>.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="utf8Text"/> cannot be parsed.</exception>
    [Obsolete(UseParseUtf8)]
    public static TValue Parse<TValue, T>(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider)
        where T : IEquatable<T>, IUtf8SpanParsable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TryParseUnderlying<TValue, T>(utf8Text, provider, out var result) ? result : ThrowInvalid<TValue>();
    }

    private static TValue ThrowInvalid<TValue>()
    {
        return ThrowHelper.ThrowFormatException<TValue>($"Invalid {typeof(TValue).Name} value.");
    }

    // A parser that fails can still leave a value in its out parameter.
    private static bool Fail<TValue>(out TValue result)
        where TValue : struct
    {
        result = default;
        return false;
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
