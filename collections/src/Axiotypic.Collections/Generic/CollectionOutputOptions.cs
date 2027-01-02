// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Options that control the output produced by <see cref="CollectionWriter"/>.
/// </summary>
/// <remarks>
/// The options apply to the items of the collection that you pass to the writer. An item that is itself a collection is
/// formatted by its own <see cref="object.ToString"/>, which does not see them.
/// </remarks>
public class CollectionOutputOptions
{
    /// <summary>
    /// The default options. Every caller shares this instance, so its properties cannot be set.
    /// </summary>
    public static readonly CollectionOutputOptions Default = new(isReadOnly: true);

    private readonly bool _isReadOnly;

    /// <summary>
    /// Initializes a new <see cref="CollectionOutputOptions"/> with the default values.
    /// </summary>
    public CollectionOutputOptions()
    {
    }

    private CollectionOutputOptions(bool isReadOnly)
    {
        _isReadOnly = isReadOnly;
    }

    /// <summary>
    /// Gets or sets the initial capacity, in characters, of the buffer used during writing. Values of 1024 or less
    /// have no effect, because the writer starts with a buffer of that size.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public int InitialOutputCapacity
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets how many items or entries to write. Zero skips enumeration. This does not limit the length
    /// of an individual item or the total output.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public int MaximumCount
    {
        get;
        set
        {
            EnsureNotReadOnly();
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = int.MaxValue;

    /// <summary>
    /// Gets or sets whether to quote items whose declared type is not numeric.
    /// </summary>
    /// <remarks>
    /// The numeric types are <see cref="byte"/>, <see cref="sbyte"/>, <see cref="short"/>, <see cref="ushort"/>,
    /// <see cref="int"/>, <see cref="uint"/>, <see cref="long"/>, <see cref="ulong"/>, <see cref="float"/>,
    /// <see cref="double"/> and <see cref="decimal"/>. All others are quoted, including nullable numbers,
    /// <see cref="nint"/>, <see cref="Half"/> and <see cref="Int128"/>, unless <see cref="RecognizeAllNumericTypes"/>
    /// is <see langword="true"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public bool QuoteNonNumericValues
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    } = true;

    /// <summary>
    /// Gets or sets whether every .NET number type and its nullable form count as numeric, so that
    /// <see cref="QuoteNonNumericValues"/> leaves them unquoted. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// This adds <see cref="nint"/>, <see cref="nuint"/>, <see cref="Int128"/>, <see cref="UInt128"/>,
    /// <see cref="BigInteger"/>, <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="NFloat"/>,
    /// <see cref="Decimal32"/>, <see cref="Decimal64"/>, <see cref="Decimal128"/>, <see cref="Complex"/> and
    /// <see cref="Complex{T}"/>, and the nullable form of each numeric type. Only the declared type counts. Enums,
    /// <see cref="char"/>, and numbers in a collection of <see cref="object"/> stay quoted.
    /// <para>
    /// Also set <see cref="NullText"/> to text that is not empty, such as <c>"null"</c>. Otherwise a missing number writes
    /// nothing, and a collection that holds only one looks empty.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public bool RecognizeAllNumericTypes
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets the provider that formats the items, such as <see cref="CultureInfo.InvariantCulture"/>. The default,
    /// <see langword="null"/>, uses the current culture.
    /// </summary>
    /// <remarks>
    /// A comma always separates the items. If a culture also uses a comma as its decimal separator, unquoted numbers run
    /// together: 1.5 and 2.5 become <c>[1,5,2,5]</c>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public IFormatProvider? FormatProvider
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets the text to write, without quotes or escapes, for a null item, key or value. The default,
    /// <see langword="null"/>, writes it in the same way as an empty string.
    /// </summary>
    /// <remarks>
    /// With <c>"null"</c>, a missing string is <c>null</c> and an empty one is <c>""</c>. Without
    /// <see cref="QuoteNonNumericValues"/>, a missing string looks the same as a string that holds this text.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public string? NullText
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets whether to escape the text of items that are not numeric. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// A backslash goes before each quote and backslash. Line feeds, carriage returns and tabs become <c>\n</c>,
    /// <c>\r</c> and <c>\t</c>. Other control characters, line and paragraph separators, characters that change the
    /// direction of text, and unpaired surrogates become <c>\u</c> and four hexadecimal digits. This applies with or
    /// without <see cref="QuoteNonNumericValues"/>. The result is for display and is not always valid JSON.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public bool EscapeText
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets whether to end the output with a marker if <see cref="MaximumCount"/> may have left items out. The
    /// default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// For an array, a collection type from <see cref="System.Collections.Generic"/>, or a list, value set or value
    /// dictionary from this library, the marker says how many items are left, as in <c>[1,2,... (3 more)]</c>. There is no
    /// marker if none are left.
    /// <para>
    /// For any other sequence that reaches the limit, the marker is <c>... (limit reached)</c>. This includes the result of
    /// a LINQ query, a class derived from one of those types, and a wrapper around another collection. It may have no more
    /// items. The writer does not look, because even the count of a lazy collection can evaluate items past the limit.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Default"/>.</exception>
    public bool ShowTruncation
    {
        get;
        set
        {
            EnsureNotReadOnly();
            field = value;
        }
    }

    private void EnsureNotReadOnly()
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowInvalidOperationException("Cannot change the default options. Create a new instance instead.");
        }
    }
}
