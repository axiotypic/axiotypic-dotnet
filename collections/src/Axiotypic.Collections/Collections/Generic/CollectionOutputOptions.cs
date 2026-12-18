// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Options that control the output produced by <see cref="CollectionWriter"/>.
/// </summary>
public class CollectionOutputOptions
{
    /// <summary>
    /// The default options instance.
    /// </summary>
    public static readonly CollectionOutputOptions Default = new();

    /// <summary>
    /// Gets or sets the initial capacity of the underlying string buffer used during writing.
    /// </summary>
    public int InitialOutputCapacity { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of elements to include in the output. Must be non-negative.
    /// </summary>
    public int MaximumCount
    {
        get;
        set
        {
            if (value < 0)
            {
                throw new ArgumentException($"{nameof(value)} must be equal to or greater than 0.", nameof(value));
            }

            field = value;
        }
    } = int.MaxValue;

    /// <summary>
    /// Gets or sets whether to quote elements whose declared type is neither a numeric primitive nor decimal.
    /// </summary>
    public bool QuoteNonNumericValues { get; set; } = true;
}
