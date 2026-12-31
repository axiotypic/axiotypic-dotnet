// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// A whole file, in blocks. The constructor checks the data. See SavDictionary for the manual that describes the records.
internal sealed class SavOutput
{
    private const int CellSize = SavDictionary.CellSize;
    private const int BlockSize = 1 << 16;
    private const int MaxFileLabel = 64;
    private const int Bias = 100;

    private readonly SavOutputColumn[] _columns;
    private readonly int[] _firstCells;
    private readonly string? _label;
    private readonly int _weight;
    private readonly int _cells;
    private readonly int _rows;

    internal SavOutput(SpssDataset data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Variables.Count == 0)
        {
            throw SavOutputColumn.Reject("The frame has no columns, and SPSS needs at least one.");
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in data.Variables)
        {
            if (!used.Add(variable.Name))
            {
                throw SavOutputColumn.Reject($"Two columns have the name '{MessageText.Describe(variable.Name)}', apart from capital letters. "
                    + "SPSS does not tell them apart.");
            }
        }

        _rows = data.Frame.RowCount;
        _label = string.IsNullOrEmpty(data.Label) ? null : SavOutputColumn.Check(data.Label, MaxFileLabel, "The label of the file");
        _columns = [.. data.Variables.Select(variable => SavOutputColumn.Create(variable, data.Frame))];
        _firstCells = new int[_columns.Length];
        for (int i = 0; i < _columns.Length; i++)
        {
            _firstCells[i] = _cells;
            _cells = checked(_cells + _columns[i].Parts.Sum(SavDictionary.Cells));
            if (_columns[i].Name == data.WeightColumn)
            {
                _weight = _columns[i].Width == 0 ? _firstCells[i] + 1
                    : throw SavOutputColumn.Reject($"The column of weights, '{MessageText.Describe(data.WeightColumn)}', does not have numbers.");
            }
        }
    }

    // Each block is valid until the next one.
    internal IEnumerable<ReadOnlyMemory<byte>> Blocks(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var target = new SavWriter();
        WriteDictionary(target);
        byte[] row = new byte[_cells * CellSize];
        var cells = new SavCompressor(target);
        for (int i = 0; i < _rows; i++)
        {
            for (int column = 0; column < _columns.Length; column++)
            {
                int start = _firstCells[column] * CellSize;
                int end = column + 1 < _columns.Length ? _firstCells[column + 1] * CellSize : row.Length;
                _columns[column].Write(i, row.AsSpan(start..end));
                cells.Add(row.AsSpan(start..end), isText: _columns[column].Width > 0);
            }

            if (target.Length >= BlockSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return target.Written;
                target.Clear();
            }
        }

        cells.End();
        yield return target.Written;
    }

    private void WriteDictionary(SavWriter target)
    {
        string[] shortNames = SavNames.Shorten([.. _columns.Select(column => column.Name)], out var others);
        var now = TimeProvider.System.GetLocalNow();
        _ = target.Text("$FL2", 4).Text("@(#) SPSS DATA FILE Axiotypic.DataFrames.Spss", 60).Int32(2, _cells, 1, _weight, _rows).Double(Bias)
            .Text(now.ToString("dd MMM yy", CultureInfo.InvariantCulture), 9).Text(now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), 8)
            .Text(_label ?? "", MaxFileLabel).Bytes([0, 0, 0]);
        for (int i = 0; i < _columns.Length; i++)
        {
            WriteVariable(target, _columns[i], shortNames[i], others);
        }

        for (int i = 0; i < _columns.Length; i++)
        {
            if (_columns[i] is { Width: <= CellSize, ValueLabels.Count: > 0 } column)
            {
                WriteValueLabels(target, column.ValueLabels, _firstCells[i] + 1);
            }
        }

        // The version of this program, the kind of computer, the format of numbers, the order of bytes and UTF-8.
        _ = target.Extension(SavDictionary.IntegerInfo, sizeof(int), new SavWriter().Int32(1, 0, 0, -1, 1, 1, 2, Encoding.UTF8.CodePage))
            .Extension(SavDictionary.FloatInfo, sizeof(double), new SavWriter().Double(-double.MaxValue, double.MaxValue, SavDictionary.Lowest));
        var display = new SavWriter();
        foreach (var column in _columns)
        {
            foreach (int part in column.Parts)
            {
                // The width on the screen, and numbers on the right.
                _ = display.Int32((int)column.Level, Math.Clamp(part, 8, 40), part == 0 ? 1 : 0);
            }
        }

        _ = target.Extension(SavDictionary.Display, sizeof(int), display)
            .Extension(SavDictionary.LongNames, 1, Texts(string.Join('\t', _columns.Zip(shortNames, (column, name) => $"{name}={column.Name}"))));
        string widths = string.Concat(_columns.Zip(shortNames).Where(pair => pair.First.Width > SavDictionary.MaxPart)
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Second}={pair.First.Width:00000}\0\t")));
        if (widths.Length > 0)
        {
            _ = target.Extension(SavDictionary.LongTexts, 1, Texts(widths));
        }

        _ = target.Extension(SavDictionary.LongRowCount, sizeof(long), new SavWriter().Int64(1).Int64(_rows))
            .Extension(SavDictionary.EncodingName, 1, Texts("UTF-8"));
        WriteLongTextCodes(target);
        _ = target.Int32(999, 0);
    }

    private static void WriteVariable(SavWriter target, SavOutputColumn column, string shortName, SavNames others)
    {
        int[] parts = column.Parts;
        for (int part = 0; part < parts.Length; part++)
        {
            bool isFirst = part == 0;
            var missing = isFirst && column.Width <= CellSize ? column.Missing : [];
            int format = isFirst ? column.Format.Encode(parts[part]) : new SavFormat("A", SavKind.Text, 0, 0).Encode(parts[part]);
            _ = target.Int32(2, parts[part], isFirst && column.Label is not null ? 1 : 0, column.HasRange ? -missing.Count : missing.Count, format, format)
                .Text(isFirst ? shortName : others.Next(), CellSize);
            if (isFirst && column.Label is { } label)
            {
                int length = SavWriter.Utf8.GetByteCount(label);
                _ = target.Int32(length).Text(label, (length + 3) & ~3);
            }

            foreach (byte[] code in missing)
            {
                _ = target.Bytes(code);
            }

            for (int cell = 1; cell < SavDictionary.Cells(parts[part]); cell++)
            {
                _ = target.Int32(2, -1, 0, 0, 0, 0).Text("", CellSize);
            }
        }
    }

    private static void WriteValueLabels(SavWriter target, IReadOnlyList<(byte[] Value, string Label)> labels, int cell)
    {
        _ = target.Int32(3, labels.Count);
        foreach (var (value, label) in labels)
        {
            // With its length, the label fills cells of 8 bytes.
            int length = SavWriter.Utf8.GetByteCount(label);
            _ = target.Bytes(value).Bytes([(byte)length]).Text(label, ((length + CellSize) & ~(CellSize - 1)) - 1);
        }

        _ = target.Int32(4, 1, cell);
    }

    // The labels and missing codes of texts of more than 8 bytes.
    private void WriteLongTextCodes(SavWriter target)
    {
        var labels = new SavWriter();
        var missing = new SavWriter();
        foreach (var column in _columns.Where(column => column.Width > CellSize))
        {
            if (column.ValueLabels.Count > 0)
            {
                _ = Sized(labels, column.Name).Int32(column.Width, column.ValueLabels.Count);
                foreach (var (value, label) in column.ValueLabels)
                {
                    _ = Sized(labels.Int32(value.Length).Bytes(value), label);
                }
            }

            if (column.Missing.Count > 0)
            {
                _ = Sized(missing, column.Name).Bytes([(byte)column.Missing.Count]).Int32(CellSize);
                foreach (byte[] code in column.Missing)
                {
                    _ = missing.Bytes(code);
                }
            }
        }

        if (labels.Length > 0)
        {
            _ = target.Extension(SavDictionary.LongTextLabels, 1, labels);
        }

        if (missing.Length > 0)
        {
            _ = target.Extension(SavDictionary.LongTextMissing, 1, missing);
        }
    }

    private static SavWriter Texts(string text) => new SavWriter().Text(text, SavWriter.Utf8.GetByteCount(text));

    // The text, with its length before it.
    private static SavWriter Sized(SavWriter target, string text)
    {
        int length = SavWriter.Utf8.GetByteCount(text);
        return target.Int32(length).Text(text, length);
    }
}
