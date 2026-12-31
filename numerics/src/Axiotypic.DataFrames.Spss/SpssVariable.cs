// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>What an SPSS file says about one column. The reader fills it, and the writer uses it.</summary>
public sealed class SpssVariable
{
    // The reader's list makes each code on demand, because many columns can share a long set of labels.
    private readonly IReadOnlyList<SpssCode> _codes;

    /// <summary>Describes a column to write. Set the properties that you need. The writer chooses the format if you set
    /// none.</summary>
    /// <param name="name">The name of the column in the frame.</param>
    public SpssVariable(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
        _codes = [];
    }

    /// <summary>Copies a description, so that you can change some of its properties.</summary>
    public SpssVariable(SpssVariable variable)
    {
        ArgumentNullException.ThrowIfNull(variable);
        Name = variable.Name;
        Label = variable.Label;
        Level = variable.Level;
        Display = variable.Display;
        _codes = variable._codes;
        HasDuplicateLabels = variable.HasDuplicateLabels;
        MissingRange = variable.MissingRange;
        ReasonColumn = variable.ReasonColumn;
    }

    internal SpssVariable(string name, string? label, SpssMeasurementLevel level, SavFormat format, SavCodes codes, string? reasonColumn)
    {
        Name = name;
        Label = label;
        Level = level;
        Display = format;
        _codes = codes.All;
        MissingRange = codes.Range;
        HasDuplicateLabels = codes.HasDuplicateLabels;
        ReasonColumn = reasonColumn;
    }

    /// <summary>Gets the name, which is also the name of the column in the frame.</summary>
    public string Name
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            field = value;
        }
    }

    /// <summary>Gets the question or description, or null if there is none. SPSS calls this the variable label.</summary>
    public string? Label { get; init; }

    /// <summary>Gets the measurement level.</summary>
    public SpssMeasurementLevel Level { get; init; }

    /// <summary>Gets the display format, such as F8.2 or DATE11. If a file gives none that is valid, this is F8.2 for a
    /// number, or A and the width in bytes for a text. It is empty only in a description of your own that does not set it. The
    /// writer then chooses one.</summary>
    /// <exception cref="ArgumentException">SPSS has no such format.</exception>
    public string Format
    {
        get => Display?.ToString() ?? "";
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            Display = value.Length == 0 ? null : SavFormat.Parse(value, nameof(value));
        }
    }

    /// <summary>Gets whether the numbers are a time of day or a length of time, in seconds.</summary>
    public bool IsTime => Display is { Kind: SavKind.Time };

    /// <summary>Gets every code that has a label or is declared as missing. From a file, those with a label come first, in
    /// file order. A code that is missing only because it is in <see cref="MissingRange"/> is here only if it has a
    /// label.</summary>
    public IReadOnlyList<SpssCode> Codes
    {
        get => _codes;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _codes = [.. value];
            HasDuplicateLabels = Repeats(_codes);
        }
    }

    /// <summary>Gets the range of numbers declared as missing, or null if there is none.</summary>
    public SpssMissingRange? MissingRange { get; init; }

    /// <summary>Gets whether two codes have the same label. The column in the frame then has no labels, because a frame
    /// allows a label only once. <see cref="Codes"/> has them all.</summary>
    public bool HasDuplicateLabels { get; private init; }

    /// <summary>Gets the name of the column of reasons, or null if there is none.</summary>
    public string? ReasonColumn { get; init; }

    internal SavFormat? Display { get; private init; }

    private static bool Repeats(IReadOnlyList<SpssCode> codes)
    {
        var labels = new HashSet<string>(StringComparer.Ordinal);
        return codes.Any(code => code.Label is { } label && !labels.Add(label));
    }
}
