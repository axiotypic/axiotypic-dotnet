// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="TokenText"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class TokenTextToStringConverter : ValueConverter<TokenText, string>
{
    /// <summary>
    /// Gets the default <see cref="TokenTextToStringConverter"/> instance.
    /// </summary>
    public static readonly TokenTextToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TokenTextToStringConverter"/> class.
    /// </summary>
    public TokenTextToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="TokenText"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized.</exception>
    public static string ConvertTo(TokenText value)
    {
        UninitializedValue.ThrowIfDefault(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="TokenText"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static TokenText ConvertFrom(string value)
    {
        return TokenText.ParseInvariant(value);
    }
}
