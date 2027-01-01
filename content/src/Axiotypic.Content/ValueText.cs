// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;

namespace Axiotypic.Content;

/// <summary>Values as text, in the culture of the caller and never in the culture of the machine.</summary>
internal static class ValueText
{
    /// <summary>From here up, a rounded number has an exponent, because so many digits are hard to read.</summary>
    private const double FirstWithExponent = 1E15;

    /// <summary>
    /// The text that the provider's own <see cref="ICustomFormatter"/> gives, as one run, or <see langword="null"/> if it leaves the
    /// value to the usual text. It can hold what somebody else wrote, so it does not keep direction marks.
    /// </summary>
    /// <remarks>
    /// The formatter gets the provider itself and not <see cref="Complete"/>. Many compare it with themselves and do nothing if it is
    /// another object.
    /// </remarks>
    public static RichText? Custom(object value, string? format, IFormatProvider provider) =>
        GetCustomFormatter(provider)?.Format(string.IsNullOrEmpty(format) ? null : format, value, provider) is { } text
            ? RichText.FromString(text)
            : null;

    /// <summary>The text from <see cref="Of"/>, with the direction marks that .NET put there.</summary>
    public static RichText Usual(object value, string? format, IFormatProvider provider)
    {
        // A complex number asks the custom formatter for its parts. Put them together here as .NET does, because only a part from
        // .NET keeps its marks.
        return value is Complex number && GetCustomFormatter(provider) is not null
            ? "<" + Part(number.Real) + "; " + Part(number.Imaginary) + ">"
            : Mark(value, Of(value, format, provider));

        RichText Part(double part) => Custom(part, format, provider) ?? Mark(part, Of(part, format, provider));
    }

    /// <summary>The text of a value that does not describe itself, without asking an <see cref="ICustomFormatter"/> for it.</summary>
    public static string Of(object? value, string? format, IFormatProvider provider) => value switch
    {
        null => "",
        string text => text,
        DateTime date when string.IsNullOrEmpty(format) => Date(date, provider, showsTime: date.TimeOfDay.Ticks > 0),
        DateOnly date when string.IsNullOrEmpty(format) && IsInvariant(provider) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time when string.IsNullOrEmpty(format) && IsInvariant(provider) => time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        // The offset is part of the value, so the time stays even at midnight.
        DateTimeOffset date when string.IsNullOrEmpty(format) && IsInvariant(provider) =>
            date.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(format, Complete(provider)),
        _ => value.ToString() ?? "",
    };

    /// <summary>
    /// A date without a format. The invariant culture writes 8 December as 12/08/2026, which many readers take for 12 August, so
    /// use the ISO form there.
    /// </summary>
    public static string Date(DateTime date, IFormatProvider provider, bool showsTime) =>
        IsInvariant(provider)
            ? date.ToString(showsTime ? "yyyy-MM-dd HH:mm:ss.FFFFFFF" : "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : date.ToString(showsTime ? "G" : "d", Complete(provider));

    /// <summary>
    /// A <see cref="double"/>, <see cref="float"/> or <see cref="Half"/> with a limited number of significant digits. No digit
    /// before the decimal point is lost below 1E+15.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="digits">The most significant digits, or <see langword="null"/> for all.</param>
    /// <param name="provider">The culture.</param>
    /// <param name="lostDigits">Whether the text stands for another number than the value.</param>
    public static string Rounded(object value, int? digits, IFormatProvider provider, out bool lostDigits)
    {
        // The digits in the last place are the fewest that tell every number of the type from its neighbors.
        var (exact, shortest, enough) = value switch
        {
            float number => (number, Read(number.ToString(CultureInfo.InvariantCulture)), 9),
            Half number => ((double)number, Read(number.ToString(CultureInfo.InvariantCulture)), 5),
            _ => ((double)value, (double)value, 17),
        };

        lostDigits = false;
        var culture = Complete(provider);
        if (digits < enough && double.IsFinite(exact))
        {
            // The format G would give 1E+06 for 999999.7. So write a whole number if it has this many digits already.
            var size = Math.Abs(exact);
            var format = size < FirstWithExponent && size >= Math.Pow(10, digits.Value - 1)
                ? "F0" : string.Create(CultureInfo.InvariantCulture, $"E{digits - 1}");
            var rounded = Read(exact.ToString(format, CultureInfo.InvariantCulture));
            // Close to the largest number of all, rounding can give infinity. Such a number keeps its digits.
            if (double.IsFinite(rounded) && (value is not float || float.IsFinite((float)rounded)))
            {
                lostDigits = value switch
                {
                    float number => (float)rounded != number,
                    Half number => (Half)rounded != number,
                    _ => rounded != exact,
                };
                var shown = lostDigits ? rounded : shortest;
                // Without a format, .NET writes 1E+15 with all its zeros.
                return Math.Abs(shown) >= FirstWithExponent ? shown.ToString(string.Create(CultureInfo.InvariantCulture, $"G{digits}"), culture) : shown.ToString(culture);
            }
        }

        return shortest.ToString(culture);

        static double Read(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }

    /// <summary>Whether a value is a number, which goes to the end of its cell.</summary>
    public static bool IsNumber(object value) => value
        is sbyte or byte or short or ushort or int or uint or long or ulong or Int128 or UInt128 or nint or nuint
        or Half or float or double or decimal or BigInteger or Decimal32 or Decimal64 or Decimal128;

    /// <summary>
    /// The text of a value, which keeps its direction marks if .NET made it from a number or a date. The text of any other type
    /// can hold what somebody else wrote.
    /// </summary>
    public static RichText Mark(object value, string text) => RichText.FromRuns(
        IsNumber(value) || value is Complex or DateTime or DateOnly or TimeOnly or DateTimeOffset or TimeSpan
            ? TextRun.Formatted(text)
            : new TextRun(text));

    /// <summary>Whether dates have no form of their own here: in the invariant culture, or if the provider has only numbers.</summary>
    private static bool IsInvariant(IFormatProvider provider) =>
        provider.GetFormat(typeof(DateTimeFormatInfo)) is not DateTimeFormatInfo dates
        || (provider is CultureInfo { Name: "" } && dates.ShortDatePattern == DateTimeFormatInfo.InvariantInfo.ShortDatePattern)
        || dates == DateTimeFormatInfo.InvariantInfo;

    /// <summary>
    /// .NET uses the culture of the machine for a kind of format that a provider lacks. Dates and numbers each need one, so fill
    /// the gap with the invariant culture.
    /// </summary>
    private static IFormatProvider Complete(IFormatProvider provider) => GetCustomFormatter(provider) switch
    {
        { } custom => new CompleteProvider(provider, new PartFormatter(custom, provider, declined: [])),
        null when provider is CultureInfo => provider,
        null => new CompleteProvider(provider, parts: null),
    };

    private static ICustomFormatter? GetCustomFormatter(IFormatProvider provider) =>
        provider.GetFormat(typeof(ICustomFormatter)) as ICustomFormatter;

    /// <param name="provider">The provider of the caller.</param>
    /// <param name="parts">What a value gets if it asks for a custom formatter, or <see langword="null"/> for none.</param>
    private sealed class CompleteProvider(IFormatProvider provider, PartFormatter? parts) : IFormatProvider
    {
        public object? GetFormat(Type? formatType) =>
            formatType == typeof(ICustomFormatter) ? parts : provider.GetFormat(formatType) ?? CultureInfo.InvariantCulture.GetFormat(formatType);
    }

    /// <summary>
    /// The custom formatter of the caller, for a value that asks for it in its own <c>ToString</c> to write its parts. An
    /// interpolated string in .NET shows nothing if a custom formatter gives <see langword="null"/>, so this gives the usual text.
    /// </summary>
    /// <param name="custom">The custom formatter of the caller.</param>
    /// <param name="provider">The provider of the caller.</param>
    /// <param name="declined">The types of the values around this part that the custom formatter left to their usual text.</param>
    private sealed class PartFormatter(ICustomFormatter custom, IFormatProvider provider, ImmutableHashSet<Type> declined) : ICustomFormatter
    {
        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => arg is null
            ? ""
            : custom.Format(format, arg, provider)
                ?? (arg is IFormattable formattable ? formattable.ToString(format, new CompleteProvider(provider, Inside(arg.GetType()))) : arg.ToString())
                ?? "";

        // The value can hold others, so they go to the custom formatter too. But a value can also pass itself here. So there is no
        // custom formatter for the parts of a type that comes up again, or the two would call each other forever.
        private PartFormatter? Inside(Type type) =>
            declined.Contains(type) ? null : new PartFormatter(custom, provider, declined.Add(type));
    }
}
