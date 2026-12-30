// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>One code of a variable, such as 98 for "Don't know".</summary>
public readonly record struct SpssCode
{
    /// <summary>Describes a code. The value converts from a number or a text.</summary>
    /// <param name="value">The number, text or date in the column.</param>
    /// <param name="label">What the code means, or null for a code without a label.</param>
    /// <param name="isMissing">Whether the code stands for a missing answer.</param>
    public SpssCode(SeriesValue value, string? label = null, bool isMissing = false)
    {
        Value = value;
        Label = label;
        IsMissing = isMissing;
    }

    /// <summary>Gets the number, text or date. A code of a date column that is not a date stays a number, which counts the
    /// seconds from the start of 14 October 1582.</summary>
    public SeriesValue Value { get; }

    /// <summary>Gets the label, or null if the file gives none.</summary>
    public string? Label { get; }

    /// <summary>Gets whether the file declares this code as missing, by itself or in a range.</summary>
    public bool IsMissing { get; }
}
