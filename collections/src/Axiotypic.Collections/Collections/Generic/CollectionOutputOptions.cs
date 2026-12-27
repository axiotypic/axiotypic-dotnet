// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Options that control the output produced by <see cref="CollectionWriter"/>.
/// </summary>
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
    /// <see cref="nint"/>, <see cref="Half"/> and <see cref="Int128"/>.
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

    private void EnsureNotReadOnly()
    {
        if (_isReadOnly)
        {
            ThrowHelper.ThrowInvalidOperationException("Cannot change the default options. Create a new instance instead.");
        }
    }
}
