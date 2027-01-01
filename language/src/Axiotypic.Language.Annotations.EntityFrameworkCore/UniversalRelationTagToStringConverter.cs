// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="UniversalRelationTag"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class UniversalRelationTagToStringConverter : ValueConverter<UniversalRelationTag, string>
{
    /// <summary>
    /// Gets the default <see cref="UniversalRelationTagToStringConverter"/> instance.
    /// </summary>
    public static readonly UniversalRelationTagToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="UniversalRelationTagToStringConverter"/> class.
    /// </summary>
    public UniversalRelationTagToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="UniversalRelationTag"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized.</exception>
    public static string ConvertTo(UniversalRelationTag value)
    {
        UninitializedValue.ThrowIfDefault(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="UniversalRelationTag"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static UniversalRelationTag ConvertFrom(string value)
    {
        return UniversalRelationTag.ParseInvariant(value);
    }
}
