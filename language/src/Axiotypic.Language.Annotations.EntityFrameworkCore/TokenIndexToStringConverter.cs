// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="TokenIndex"/> values to and from <see cref="string"/>.
/// </summary>
/// <remarks>
/// The database sorts and compares the stored values as text, so <c>10</c> can come before <c>2</c>.
/// </remarks>
public sealed class TokenIndexToStringConverter : ValueConverter<TokenIndex, string>
{
    /// <summary>
    /// Gets the default <see cref="TokenIndexToStringConverter"/> instance.
    /// </summary>
    public static readonly TokenIndexToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TokenIndexToStringConverter"/> class.
    /// </summary>
    public TokenIndexToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="TokenIndex"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized.</exception>
    public static string ConvertTo(TokenIndex value)
    {
        UninitializedValue.ThrowIfDefault(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="TokenIndex"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static TokenIndex ConvertFrom(string value)
    {
        return TokenIndex.ParseInvariant(value);
    }
}
