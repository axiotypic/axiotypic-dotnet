// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

internal sealed class SavTextOutput : SavOutputColumn
{
    private const int CellSize = SavDictionary.CellSize;

    private readonly Func<int, string?> _at;
    private readonly ReadOnlySeries<NaValue<string>>? _reasons;
    private readonly string[] _missing;
    private readonly Dictionary<string, Code> _codes;
    private readonly byte[] _joined;

    internal SavTextOutput(SpssVariable variable, ReadOnlySeries column, ReadOnlySeries<NaValue<string>>? reasons, Func<int, string?> at,
        IEnumerable<(string Value, string Label)> labels)
        : base(variable, column)
    {
        (_at, _reasons) = (at, reasons);
        string where = $"A code of '{MessageText.Describe(Name)}'";
        _codes = Join(variable, code => code.DataType == SeriesDataType.String
            ? Check(code.ToString(), SavDictionary.MaxWidth, where)
            : throw Reject($"{where} is not a text, but the column has texts."), labels.Select(label => (Check(label.Value, SavDictionary.MaxWidth, where), label.Label)));
        _missing = [.. _codes.Where(code => code.Value.IsMissing).Select(code => Check(code.Key, CellSize, $"A missing code of '{MessageText.Describe(Name)}'"))];
        if (variable.MissingRange is not null || _missing.Length > 3)
        {
            throw Reject($"'{MessageText.Describe(Name)}' has a range of missing codes, or more than three. SPSS allows up to three single "
                + "codes for a text.");
        }

        var format = Choose(variable, column, SavKind.Text, "A1");
        int width = Math.Max(format.TextWidth, _codes.Keys.Select(SavWriter.Utf8.GetByteCount).DefaultIfEmpty().Max());
        int? gap = null;
        int? empty = null;
        for (int row = 0; row < column.Length; row++)
        {
            string text = Value(row, out bool isGap);
            if (text.Length == 0)
            {
                _ = isGap ? gap ??= row : empty ??= row;
            }

            if (Problem(text, SavDictionary.MaxWidth, out int bytes) is { } problem)
            {
                throw RejectRow(row, problem);
            }

            width = Math.Max(width, bytes);
        }

        if (gap is not null && empty is not null)
        {
            throw Reject($"Column '{MessageText.Describe(Name)}' has a missing text in row {gap} and an empty one in row {empty}. SPSS stores both "
                + "as spaces. Replace one of them.");
        }

        Width = width;
        Format = format;
        _joined = new byte[width];
        ValueLabels = [.. _codes.Where(code => code.Value.Label is not null)
            .Select(code => (Pad(code.Key, Math.Max(width, CellSize)), code.Value.Label!))];
        Missing = [.. _missing.Select(code => Pad(code, CellSize))];
    }

    internal override void Write(int row, Span<byte> cells)
    {
        cells.Fill((byte)' ');
        var rest = _joined.AsSpan(0, SavWriter.Utf8.GetBytes(Value(row, out _), _joined));

        // Each part but the last holds 255 bytes, in 32 cells. The last byte of those cells is not used.
        while (rest.Length > SavDictionary.MaxPart)
        {
            rest[..SavDictionary.MaxPart].CopyTo(cells);
            rest = rest[SavDictionary.MaxPart..];
            cells = cells[(SavDictionary.MaxPart + 1)..];
        }

        rest.CopyTo(cells);
    }

    private static byte[] Pad(string text, int length)
    {
        byte[] bytes = new byte[length];
        bytes.AsSpan(SavWriter.Utf8.GetBytes(text, bytes)).Fill((byte)' ');
        return bytes;
    }

    // SPSS stores a missing text as spaces, unless a code says why it is missing.
    private string Value(int row, out bool isGap)
    {
        string? text = _at(row);
        string? reason = Reason(_reasons, row, text is null);
        isGap = text is null && reason is null;
        if (reason is not null)
        {
            return ToCode(row, reason);
        }

        return _reasons is null || text is null || !_missing.AsSpan().Contains(text)
            ? text ?? ""
            : throw RejectRow(row, $"has the value '{MessageText.Describe(text)}', which is a code for a missing answer.");
    }

    // A method of its own, so that only a row with a reason needs memory for the query.
    private string ToCode(int row, string reason) => Find(row, reason, _missing.Where(code => (_codes[code].Label ?? code) == reason));
}
