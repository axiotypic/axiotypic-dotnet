// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

/// <summary>Limits for a single import. Row and column limits apply to the input, including rejected rows and unused fields.</summary>
public sealed class FrameImportOptions
{
    /// <summary>Gets the caller's diagnostic label. Use a short name without secrets.
    /// The default is "records", "reader", "csv" or "spss", depending on the source.</summary>
    public string? Source { get; init; }

    /// <summary>Gets the maximum number of input records. Exceeding it stops the read.</summary>
    public int MaxRows { get; init; } = 10_000_000;

    /// <summary>Gets the maximum width of the source and the schema. Exceeding it stops the read.</summary>
    public int MaxColumns { get; init; } = 4096;

    /// <summary>Gets the maximum length of a selected string or any decoded CSV field in UTF-16 code units. A longer data field rejects its row.</summary>
    public int MaxFieldLength { get; init; } = 1_048_576;

    /// <summary>Gets the number of issues to retain. Zero keeps only the counts and accepted positions.</summary>
    public int MaxIssues { get; init; } = 32;

    internal static FrameImportOptions Default { get; } = new();

    internal void Validate(int width)
    {
        if (Source is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(Source, nameof(Source));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(MaxRows, nameof(MaxRows));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxRows, Array.MaxLength, nameof(MaxRows));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxColumns, nameof(MaxColumns));
        ArgumentOutOfRangeException.ThrowIfNegative(MaxFieldLength, nameof(MaxFieldLength));
        ArgumentOutOfRangeException.ThrowIfNegative(MaxIssues, nameof(MaxIssues));
        if (width <= 0 || width > MaxColumns)
        {
            throw new ArgumentException($"Expected between 1 and {MaxColumns} columns, received {width}.");
        }
    }
}
