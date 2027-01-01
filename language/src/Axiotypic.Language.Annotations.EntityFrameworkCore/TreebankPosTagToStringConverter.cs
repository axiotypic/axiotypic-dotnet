// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="TreebankPosTag"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class TreebankPosTagToStringConverter : ValueConverter<TreebankPosTag, string>
{
    /// <summary>
    /// Gets the default <see cref="TreebankPosTagToStringConverter"/> instance.
    /// </summary>
    public static readonly TreebankPosTagToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TreebankPosTagToStringConverter"/> class.
    /// </summary>
    public TreebankPosTagToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="TreebankPosTag"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized.</exception>
    public static string ConvertTo(TreebankPosTag value)
    {
        UninitializedValue.ThrowIfDefault(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="TreebankPosTag"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static TreebankPosTag ConvertFrom(string value)
    {
        return TreebankPosTag.ParseInvariant(value);
    }
}
