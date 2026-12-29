// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>What the file says about one column.</summary>
public sealed class SpssVariable
{
    internal SpssVariable(string name, string? label, SpssMeasurementLevel level, SavFormat format, SavCodes codes, string? reasonColumn)
    {
        Name = name;
        Label = label;
        Level = level;
        Format = format.ToString();
        IsTime = format.Kind == SavKind.Time;
        Codes = codes.All;
        MissingRange = codes.Range;
        HasDuplicateLabels = codes.HasDuplicateLabels;
        ReasonColumn = reasonColumn;
    }

    /// <summary>Gets the name, which is also the name of the column in the frame.</summary>
    public string Name { get; }

    /// <summary>Gets the question or description, or null if there is none. SPSS calls this the variable label.</summary>
    public string? Label { get; }

    /// <summary>Gets the measurement level.</summary>
    public SpssMeasurementLevel Level { get; }

    /// <summary>Gets the display format, such as F8.2 or DATE11. If the file gives none that is valid, this is F8.2 for a
    /// number, or A and the width in bytes for a text.</summary>
    public string Format { get; }

    /// <summary>Gets whether the numbers are a time of day or a length of time, in seconds.</summary>
    public bool IsTime { get; }

    /// <summary>Gets every code that has a label or is declared as missing. Those with a label come first, in file order. A
    /// code that is missing only because it is in <see cref="MissingRange"/> is here only if it has a label.</summary>
    public IReadOnlyList<SpssCode> Codes { get; }

    /// <summary>Gets the range of numbers declared as missing, or null if there is none.</summary>
    public SpssMissingRange? MissingRange { get; }

    /// <summary>Gets whether two codes have the same label. The column in the frame then has no labels, because a frame
    /// allows a label only once. <see cref="Codes"/> has them all.</summary>
    public bool HasDuplicateLabels { get; }

    /// <summary>Gets the name of the column of reasons, or null if there is none.</summary>
    public string? ReasonColumn { get; }
}
