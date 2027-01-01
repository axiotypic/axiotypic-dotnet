// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="UniversalPosTag"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class UniversalPosTagToStringConverter : ValueConverter<UniversalPosTag, string>
{
    /// <summary>
    /// Gets the default <see cref="UniversalPosTagToStringConverter"/> instance.
    /// </summary>
    public static readonly UniversalPosTagToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="UniversalPosTagToStringConverter"/> class.
    /// </summary>
    public UniversalPosTagToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="UniversalPosTag"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized.</exception>
    public static string ConvertTo(UniversalPosTag value)
    {
        UninitializedValue.ThrowIfDefault(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="UniversalPosTag"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static UniversalPosTag ConvertFrom(string value)
    {
        return UniversalPosTag.ParseInvariant(value);
    }
}
