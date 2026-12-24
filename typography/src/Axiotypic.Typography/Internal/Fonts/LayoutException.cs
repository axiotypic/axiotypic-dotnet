// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>
/// A layout table that cannot be read or run. The code that knows the table or the lookup catches it and calls
/// <see cref="In"/>, so it never reaches a caller of the library.
/// </summary>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "The runner always turns it into a TypographyException.")]
internal sealed class LayoutException : Exception
{
    private readonly bool _isDamaged;

    private LayoutException(string problem, bool isDamaged) : base(problem)
    {
        _isDamaged = isDamaged;
    }

    /// <summary>The data breaks the rules of the format. The problem is the rest of a sentence about the lookup.</summary>
    public static LayoutException Damaged(string problem)
    {
        return new(problem, isDamaged: true);
    }

    /// <summary>The data asks for something that the library does not do.</summary>
    public static LayoutException Unsupported(string problem)
    {
        return new(problem, isDamaged: false);
    }

    /// <summary>An offset or a length goes past the end of the table.</summary>
    public static LayoutException TooShort()
    {
        return Damaged("refers to data outside the table");
    }

    /// <summary>A glyph or a class has a number that is past the end of the list it selects from.</summary>
    public static LayoutException MissingEntry()
    {
        return Damaged("has no data for one of its glyphs");
    }

    /// <summary>A rule has nothing to match.</summary>
    public static LayoutException EmptySequence()
    {
        return Damaged("has a rule for a sequence of no glyphs");
    }

    /// <summary>A subtable is in a format that did not exist when the library was written.</summary>
    public static LayoutException UnsupportedFormat(int format)
    {
        return Unsupported($"uses format {format}");
    }

    /// <summary>Makes the exception for the caller of the library.</summary>
    /// <param name="place">The start of the sentence, such as the name of the table.</param>
    public TypographyException In(string place)
    {
        var reason = $"{place} {Message}.";
        return _isDamaged ? FontError.Damaged(reason) : FontError.UnsupportedLookup(reason);
    }
}
