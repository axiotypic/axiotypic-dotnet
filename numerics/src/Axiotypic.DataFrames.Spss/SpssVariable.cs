// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>What the file says about one column.</summary>
public sealed class SpssVariable
{
    internal SpssVariable(string name, string? label, SpssMeasurementLevel level, SavFormat format)
    {
        Name = name;
        Label = label;
        Level = level;
        Format = format.ToString();
        IsTime = format.Kind == SavKind.Time;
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
}
