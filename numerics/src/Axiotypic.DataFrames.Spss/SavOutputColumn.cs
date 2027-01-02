// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// One variable to write. The constructors check every value, so that a column that does not fit is an error before the first
// byte.
internal abstract class SavOutputColumn
{
    // SPSS documents 120 bytes for the label of a value. Its files have room for 255, but SPSS need not show them all.
    private const int MaxValueLabel = 120;
    private const int MaxLabel = 256;

    private protected SavOutputColumn(SpssVariable variable, ReadOnlySeries column)
    {
        Name = variable.Name;
        if (SavNames.Problem(Name) is { } problem)
        {
            throw Reject($"The name '{MessageText.Describe(Name)}' {problem}, so SPSS does not allow it. Rename the column.");
        }

        Label = string.IsNullOrEmpty(variable.Label) ? null : Check(variable.Label, MaxLabel, $"The label of '{MessageText.Describe(Name)}'");
        Level = variable.Level != SpssMeasurementLevel.Unknown || !column.IsCategorical ? variable.Level
            : column.IsOrdinal ? SpssMeasurementLevel.Ordinal : SpssMeasurementLevel.Nominal;
    }

    internal string Name { get; }

    internal string? Label { get; }

    internal SpssMeasurementLevel Level { get; }

    // The bytes of a text, or 0 for a number.
    internal int Width { get; private protected init; }

    internal SavFormat Format { get; private protected init; }

    // SPSS stores a long text as several variables. These are their widths.
    internal int[] Parts => Width <= SavDictionary.MaxPart ? [Width]
        : [.. Enumerable.Repeat(SavDictionary.MaxPart, (Width - 1) / SavDictionary.WidthPerPart),
            ((Width - 1) % SavDictionary.WidthPerPart) + 1];

    // Each value with a label, as the file holds it. That is a cell of 8 bytes, or all bytes of a longer text.
    internal IReadOnlyList<(byte[] Value, string Label)> ValueLabels { get; private protected init; } = [];

    // The missing codes, in cells of 8 bytes. If there is a range, its ends come first.
    internal IReadOnlyList<byte[]> Missing { get; private protected init; } = [];

    internal virtual bool HasRange => false;

    // Fills the cells of this column in one row.
    internal abstract void Write(int row, Span<byte> cells);

    internal static SavOutputColumn Create(SpssVariable variable, ReadOnlyDataFrame frame)
    {
        var column = frame[variable.Name]!;
        var reasons = variable.ReasonColumn is { } name ? (ReadOnlySeries<NaValue<string>>)frame[name]! : null;
        return column switch
        {
            ReadOnlySeries<string> texts => new SavTextOutput(variable, column, reasons, row => texts[row],
                texts.HasValueLabels ? texts.ValueLabels.Select(label => (label.Value, label.Label)) : []),
            ReadOnlySeries<NaValue<string>> texts => new SavTextOutput(variable, column, reasons, row => texts[row].IsNa ? null : texts[row].Value,
                texts.HasValueLabels ? texts.ValueLabels.Select(label => (label.Value.Value, label.Label)) : []),
            _ when SavNumbers.Of(column) is { } numbers => new SavNumberOutput(variable, column, reasons, numbers),
            _ => throw Reject($"Column '{MessageText.Describe(variable.Name)}' has the type {column.ItemType.Name}, which SPSS does not have. "
                + "Convert it to a number, a text, a DateOnly or a DateTime."),
        };
    }

    internal static ArgumentException Reject(string message) => new(message);

    // Returns the text if the file keeps all of it.
    internal static string Check(string text, int maxBytes, string where) =>
        Problem(text, maxBytes, out _) is { } problem ? throw Reject($"{where} {problem}") : text;

    // Null if the file keeps all of the text.
    private protected static string? Problem(string text, int maxBytes, out int count)
    {
        count = 0;
        if (text is [.., ' ' or '\0'])
        {
            return "ends with a space, and SPSS does not keep spaces at the end. Remove them first.";
        }

        try
        {
            count = SavWriter.Utf8.GetByteCount(text);
        }
        catch (EncoderFallbackException)
        {
            return "has half of a surrogate pair, which is not a letter.";
        }

        return count <= maxBytes ? null : $"has {count} bytes in UTF-8. SPSS allows {maxBytes}.";
    }

    private protected ArgumentException RejectRow(int row, string problem) =>
        Reject($"Row {row}, column '{MessageText.Describe(Name)}' {problem}");

    private protected SavFormat Choose(SpssVariable variable, ReadOnlySeries column, SavKind kind, string preferred)
    {
        var format = variable.Display ?? SavFormat.Parse(preferred, nameof(preferred));
        return format.Kind == kind || (kind == SavKind.Number && format.Kind == SavKind.Time)
            ? format
            : throw Reject($"The format {format} of '{MessageText.Describe(Name)}' does not fit its type in the frame, {column.ItemType.Name}. "
                + "Set another format, or none.");
    }

    // The codes in the description, and the labels of the column in the frame.
    private protected Dictionary<T, Code> Join<T>(SpssVariable variable, Func<SeriesValue, T> convert, IEnumerable<(T Value, string Label)> labels)
        where T : notnull
    {
        string where = $"The label of a code of '{MessageText.Describe(Name)}'";
        var codes = new Dictionary<T, Code>();
        foreach (var code in variable.Codes)
        {
            string? label = string.IsNullOrEmpty(code.Label) ? null : Check(code.Label, MaxValueLabel, where);
            var value = convert(code.Value);
            if (!codes.TryAdd(value, new(label, code.IsMissing)))
            {
                throw Reject($"The description of '{MessageText.Describe(Name)}' has the code '{MessageText.Describe(value)}' twice.");
            }
        }

        foreach (var (value, label) in labels.Where(label => label.Label.Length > 0))
        {
            var code = codes.GetValueOrDefault(value);
            if (code.Label is not null && code.Label != label)
            {
                throw Reject($"The code '{MessageText.Describe(value)}' of '{MessageText.Describe(Name)}' has one label in the frame, "
                    + $"'{MessageText.Describe(label)}', and another in its description, '{MessageText.Describe(code.Label)}'.");
            }

            codes[value] = new(Check(label, MaxValueLabel, where), code.IsMissing);
        }

        return codes;
    }

    // The code that a reason stands for. The reader gives the label, or the code itself if it has none.
    private protected T Find<T>(int row, string reason, IEnumerable<T> codes) => codes.Take(2).ToArray() switch
    {
        [var code] => code,
        [] => throw RejectRow(row, $"has the reason '{MessageText.Describe(reason)}', which is not a missing code in its description, or the "
            + "label of one."),
        _ => throw RejectRow(row, $"has the reason '{MessageText.Describe(reason)}', which fits more than one missing code. To keep these codes "
            + $"apart, read the file with {nameof(SpssMissingCodeHandling)}.{nameof(SpssMissingCodeHandling.Keep)}."),
    };

    private protected string? Reason(ReadOnlySeries<NaValue<string>>? reasons, int row, bool isMissing) =>
        reasons is null || reasons[row].IsNa ? null
        : isMissing ? reasons[row].Value
        : throw RejectRow(row, "has both a value and a reason for a missing value.");

    [StructLayout(LayoutKind.Auto)]
    private protected readonly record struct Code(string? Label, bool IsMissing);
}
