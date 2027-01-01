// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>A provider with a custom formatter.</summary>
/// <param name="format">
/// Gives the text for a format and a value. A <see langword="null"/> asks for the usual text, as in <c>string.Format</c>.
/// </param>
/// <param name="culture">Gives the numbers and dates, if the provider has any.</param>
internal sealed class CustomProvider(Func<string?, object?, string?> format, CultureInfo? culture = null) : IFormatProvider, ICustomFormatter
{
    public object? GetFormat(Type? formatType) => formatType == typeof(ICustomFormatter) ? this : culture?.GetFormat(formatType);

    /// <summary>It does nothing for another provider, as in the examples of Microsoft.</summary>
    public string Format(string? itemFormat, object? arg, IFormatProvider? formatProvider) =>
        Equals(formatProvider) ? format(itemFormat, arg)! : null!;
}
