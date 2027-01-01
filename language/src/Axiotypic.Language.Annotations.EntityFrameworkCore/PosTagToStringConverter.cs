// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="PosTag"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class PosTagToStringConverter : ValueConverter<PosTag, string>
{
    /// <summary>
    /// Gets the default <see cref="PosTagToStringConverter"/> instance.
    /// </summary>
    public static readonly PosTagToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="PosTagToStringConverter"/> class.
    /// </summary>
    public PosTagToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="PosTag"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized.</exception>
    public static string ConvertTo(PosTag value)
    {
        UninitializedValue.ThrowIfDefault(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="PosTag"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static PosTag ConvertFrom(string value)
    {
        return PosTag.ParseInvariant(value);
    }
}
