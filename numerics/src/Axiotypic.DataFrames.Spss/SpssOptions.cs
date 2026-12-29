// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Spss;

/// <summary>Settings for reading an SPSS file.</summary>
public sealed record SpssOptions
{
    /// <summary>Gets the encoding to use in place of the one that the file names, or null to use the file's. Set this if
    /// letters come out wrong, or if the file has letters outside ASCII and names no encoding.</summary>
    public Encoding? Encoding { get; init; }

    /// <summary>Gets whether to read a file that gives neither its number of rows nor an end mark. The default is false,
    /// because such a file looks complete even if it was cut short after a whole row.</summary>
    public bool AllowUnknownRowCount { get; init; }

    /// <summary>Gets whether to drop the time of day from a column that SPSS shows as a date alone. The default is false, and
    /// the reader then refuses a value with a time, because a <see cref="DateOnly"/> would lose it. This does not change a
    /// column that SPSS shows as a date with a time.</summary>
    public bool DropTimeFromDates { get; init; }

    /// <summary>Gets the limits on rows, columns and the length of a text, and the optional source label. The reader stops
    /// at the first value that does not fit, so <see cref="FrameImportOptions.MaxIssues"/> has no effect.</summary>
    public FrameImportOptions Limits { get; init; } = new();

    /// <summary>Gets the maximum size of the file in bytes. Defaults to one GiB. The reader holds the file in one array,
    /// so it cannot read a file of more than about two GiB even if this is larger.</summary>
    public long MaxBytes { get; init; } = 1L << 30;

    internal static SpssOptions Default { get; } = new();

    internal SpssOptions Validate()
    {
        ArgumentNullException.ThrowIfNull(Limits);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxBytes);
        Limits.Validate(1);
        if (Encoding is not null && !SavText.ExtendsAscii(Encoding))
        {
            throw new ArgumentException($"SPSS files need an encoding that extends ASCII, not {Encoding.WebName}.");
        }

        return this;
    }
}
