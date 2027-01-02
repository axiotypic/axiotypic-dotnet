// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// One column. The parts say where in a row its bytes are. Only a text of more than 255 bytes has several.
internal sealed record SavColumn(SpssVariable Variable, SavKind Kind, Range[] Parts, SavCodes Codes);

// Everything before the first row. The PSPP developer manual describes the records:
// https://www.gnu.org/software/pspp/pspp-dev/html_node/System-File-Format.html
internal sealed class SavDictionary
{
    internal const int CellSize = 8;

    // The numbers of the extension records that we use. The others hold nothing that the reader returns.
    internal const int IntegerInfo = 3;
    internal const int FloatInfo = 4;
    internal const int Display = 11;
    internal const int LongNames = 13;
    internal const int LongTexts = 14;
    internal const int LongRowCount = 16;
    internal const int EncodingName = 20;
    internal const int LongTextLabels = 21;
    internal const int LongTextMissing = 22;

    // How SPSS stores a text of more than 255 bytes.
    internal const int MaxPart = 255;
    internal const int WidthPerPart = 252;
    internal const int MaxWidth = 32767;
    private const int MaxParts = (MaxWidth + WidthPerPart - 1) / WidthPerPart;

    // LOWEST in a range, for a file that we write or one that does not name its own number. The lowest number of all means
    // that there is no answer.
    internal static readonly double Lowest = Math.BitIncrement(-double.MaxValue);

    private readonly SavBytes _input;
    private readonly List<Record> _records = [];
    private readonly Dictionary<int, SavLabelSet> _labelsByCell = [];
    private readonly Dictionary<int, ReadOnlyMemory<byte>> _extensions = [];
    private readonly int _maxColumns;
    private readonly double _highest;
    private readonly double _lowest;
    private readonly int _weight;
    private readonly ReadOnlyMemory<byte> _label;
    private int _ends;

    internal SavDictionary(SavBytes input, SpssOptions options)
    {
        _input = input;
        _maxColumns = options.Limits.MaxColumns;
        (IsCompressed, _weight, RowCount, Bias, _label) = ReadHeader();
        ReadRecords();

        var integers = Extension(IntegerInfo, sizeof(int), 8);
        int code = integers.IsEmpty ? 0 : _input.ToInt32(integers.Span[(7 * sizeof(int))..]);
        // The machine floating-point record lists SYSMIS, HIGHEST and LOWEST, in that order.
        var floats = _input.Part(Extension(FloatInfo, sizeof(double), 3));
        (SystemMissing, _highest, _lowest) = floats.Remaining == 0
            ? (-double.MaxValue, double.MaxValue, Lowest)
            : (floats.Double(), floats.Double(), floats.Double());
        var rows = Extension(LongRowCount, sizeof(long), 2);
        if (!rows.IsEmpty && _input.ToInt64(rows.Span[sizeof(long)..]) is >= 0 and var count)
        {
            RowCount = (RowCount ?? count) == count
                ? count
                : throw new InvalidDataException($"The file gives two numbers of rows, {RowCount} and {count}.");
        }

        string name = Encoding.ASCII.GetString(SavText.Trim(Extension(EncodingName).Span));
        Text = SavText.Choose(options.Encoding, name.Length > 0 ? name : null, code);
        Label = Optional(_label, "The label of the file", mayBeCut: true);
        Columns = Join(options);
    }

    internal bool IsCompressed { get; }

    // A compressed file stores a small whole number as one byte, with this added to it.
    internal double Bias { get; }

    internal double SystemMissing { get; }

    internal long? RowCount { get; }

    internal SavText Text { get; }

    internal string? Label { get; }

    internal string? WeightColumn { get; private set; }

    internal SavColumn[] Columns { get; }

    // How many cells of 8 bytes a row has. A text can take several.
    internal int CellsPerRow { get; private set; }

    // Which cells of a row are text, including those that a long text leaves unused.
    internal bool[] TextCells()
    {
        var cells = new bool[CellsPerRow];
        foreach (var record in _records.Where(record => record.Width > 0))
        {
            cells.AsSpan(record.FirstCell, record.Cells).Fill(true);
        }

        return cells;
    }

    private (bool IsCompressed, int Weight, long? Rows, double Bias, ReadOnlyMemory<byte> Label) ReadHeader()
    {
        var start = _input.Rest.Span;
        if (start.Length >= 17 && start[8..17].SequenceEqual("ENCRYPTED"u8))
        {
            throw new NotSupportedException("The file is encrypted. Save it without a password.");
        }

        if (start.StartsWith("$FL3"u8))
        {
            throw new NotSupportedException("This is a .zsav file. Save it as .sav.");
        }

        if (!start.StartsWith("$FL2"u8))
        {
            throw new InvalidDataException("This is not an SPSS data file (.sav).");
        }

        _ = _input.Take(4 + 60); // The name of the program that wrote the file follows the mark.
        var layout = _input.Take(sizeof(int)).Span;
        _input.IsBigEndian = _input.ToInt32(layout) is not (2 or 3);
        if (_input.ToInt32(layout) is not (2 or 3))
        {
            throw new InvalidDataException("The header has an unknown layout.");
        }

        _ = _input.Int32(); // The number of cells in a row. Some programs write a wrong one.
        int compression = _input.Int32();
        if (compression is not (0 or 1))
        {
            throw new InvalidDataException($"The header has an unknown compression, {compression}.");
        }

        int weight = _input.Int32();
        int rows = _input.Int32();
        double bias = _input.Double();
        if (!double.IsFinite(bias))
        {
            throw new InvalidDataException("The header has a compression bias that is not a finite number.");
        }

        _ = _input.Take(9 + 8); // The date and the time of writing.
        var label = _input.Take(64);
        _ = _input.Take(3);
        return (compression == 1, weight, rows >= 0 ? rows : null, bias, label);
    }

    private void ReadRecords()
    {
        while (true)
        {
            int type = _input.Int32();
            switch (type)
            {
                case 2:
                    ReadVariable();
                    break;
                case 3:
                    ReadValueLabels();
                    break;
                case 6: // Notes, in lines of 80 bytes.
                    _ = _input.Take(80L * _input.Int32());
                    break;
                case 7:
                    ReadExtension();
                    break;
                case 999:
                    _ = _input.Int32();
                    return;
                default:
                    throw new InvalidDataException($"The file has an unknown record type, {type}.");
            }
        }
    }

    private void ReadVariable()
    {
        int width = _input.Int32();
        int hasLabel = _input.Int32();
        int missing = _input.Int32();
        int format = _input.Int32();
        _ = _input.Int32(); // The format for writing the value to a text file.
        var name = _input.Take(8);
        ReadOnlyMemory<byte> label = default;
        if (hasLabel == 1)
        {
            int length = _input.Int32();
            label = _input.Take(length);
            _ = _input.Take(-length & 3); // Up to a multiple of 4.
        }

        // A negative number means a range, which only a number can have.
        if (hasLabel is not (0 or 1) || missing is < -3 or -1 or > 3 || (missing < 0 && width != 0))
        {
            throw new InvalidDataException("A variable record is not valid.");
        }

        var codes = _input.Take(CellSize * Math.Abs(missing));

        // A text of more than 8 bytes has an empty record for each further cell.
        int expected = _records.Count == 0 ? 0 : _records[^1].FirstCell + _records[^1].Cells;
        if (width == -1 && CellsPerRow < expected)
        {
            CellsPerRow++;
        }
        else if (width is >= 0 and <= MaxPart && CellsPerRow == expected)
        {
            _records.Add(new(name, label, width, format, CellsPerRow, codes, missing < 0));
            CellsPerRow++;
        }
        else
        {
            throw new InvalidDataException("A variable record has a width that is not valid.");
        }

        // Stop here if the columns are certain to exceed the limit, before a hostile file fills the memory. A number ends a
        // column, and so does a text that is too short to have another part after it.
        _ends += width is >= 0 and < MaxPart ? 1 : 0;
        if (_ends > _maxColumns || _records.Count > (long)_maxColumns * MaxParts)
        {
            throw TooManyColumns();
        }
    }

    private InvalidDataException TooManyColumns() => new($"The file exceeds the limit of {_maxColumns} columns.");

    private void ReadValueLabels()
    {
        int count = ReadLabelCount(_input);
        var labels = new List<(ReadOnlyMemory<byte>, ReadOnlyMemory<byte>)>();
        for (int i = 0; i < count; i++)
        {
            var value = _input.Take(CellSize);
            int length = _input.Take(1).Span[0];
            labels.Add((value, _input.Take(length)));
            _ = _input.Take(-(length + 1) & 7); // With its length, up to a multiple of 8.
        }

        if (_input.Int32() != 4)
        {
            throw new InvalidDataException("The value labels do not say which variables they belong to.");
        }

        var set = new SavLabelSet(labels);
        var cells = _input.Take((long)sizeof(int) * _input.Int32()).Span;
        for (; !cells.IsEmpty; cells = cells[sizeof(int)..])
        {
            int cell = _input.ToInt32(cells) - 1;
            if (cell < 0 || cell >= CellsPerRow)
            {
                throw UnknownVariable();
            }

            if (!_labelsByCell.TryAdd(cell, set))
            {
                throw LabeledTwice();
            }
        }
    }

    private static int ReadLabelCount(SavBytes input) => input.Int32() is >= 0 and var count
        ? count : throw new InvalidDataException("The number of value labels is negative.");

    private static InvalidDataException UnknownVariable() => new("The file refers to a variable that it does not have.");

    private static InvalidDataException LabeledTwice() => new("The file has two sets of value labels for one variable.");

    private void ReadExtension()
    {
        int subtype = _input.Int32();
        int size = _input.Int32();
        int count = _input.Int32();
        var data = _input.Take(size < 0 || count < 0 ? -1 : (long)size * count);
        if (subtype is IntegerInfo or FloatInfo or Display or LongNames or LongTexts or LongRowCount or EncodingName
                or LongTextLabels or LongTextMissing
            && !_extensions.TryAdd(subtype, data))
        {
            throw new InvalidDataException($"The file has two extension records of type {subtype}.");
        }
    }

    // The record, or nothing if the file has none or it has the wrong length.
    private ReadOnlyMemory<byte> Extension(int subtype, int size = 1, int count = 0)
    {
        _ = _extensions.TryGetValue(subtype, out var data);
        return count == 0 || data.Length == size * count ? data : default;
    }

    private SavColumn[] Join(SpssOptions options)
    {
        var names = Pairs(LongNames, "\t"u8);
        var widths = Pairs(LongTexts, "\0\t"u8);
        var levels = Levels();
        var longLabels = ReadLongTextLabels();
        var longMissing = ReadLongTextMissing();
        var columns = new List<SavColumn>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        int joined = 0;
        int withLabels = 0;
        int withMissing = 0;
        for (int i = 0; i < _records.Count;)
        {
            var record = _records[i];
            string shortName = Text.Decode(SavText.Trim(record.Name.Span), "The name of a variable");
            string name = names.GetValueOrDefault(shortName, shortName);
            string where = $"The label of '{MessageText.Describe(name)}'";
            Range[] parts = [record.Bytes(record.Width == 0 ? CellSize : record.Width)];
            int width = record.Width;
            int next = i + 1;
            if (widths.TryGetValue(shortName, out string? text))
            {
                (width, next, parts) = JoinText(i, text);
                joined++;
            }

            if (columns.Count == _maxColumns)
            {
                throw TooManyColumns();
            }

            if (name.Length == 0 || !used.Add(name))
            {
                throw new InvalidDataException($"The file has two variables with the name '{MessageText.Describe(name)}', or one with no name.");
            }

            var format = SavFormat.Decode(record.Format, width);

            // Older versions of SPSS allow 120 bytes in a label. Later ones, and other programs, allow 255 or 256.
            string? label = Optional(record.Label, where, mayBeCut: record.Label.Length is 120 or >= 255);
            withLabels += _labelsByCell.TryGetValue(record.FirstCell, out var labels) ? 1 : 0;
            if (record.Width > 0 && longLabels.TryGetValue(name, out var others))
            {
                labels = labels is null ? others : throw LabeledTwice();
                withLabels++;
            }

            ReadOnlyMemory<byte>[] missing = [];
            if (record.Width > 0 && longMissing.TryGetValue(name, out var found))
            {
                missing = found;
                withMissing++;
            }

            SavCodes codes = record.Width > 0
                ? TextCodes(record, labels, missing, name)
                : NumberCodes(record, format.Kind, labels, name);
            string? reasons = codes.HasMissing && options.MissingCodeHandling == SpssMissingCodeHandling.AddReasons ? name + options.ReasonSuffix : null;
            columns.Add(new(new(name, label, levels[i], format, codes, reasons), format.Kind, parts, codes));
            if (_weight != 0 && record.FirstCell == _weight - 1 && record.Width == 0)
            {
                WeightColumn = name;
            }

            i = next;
        }

        if (columns.Count == 0 || CellsPerRow != _records[^1].FirstCell + _records[^1].Cells)
        {
            throw new InvalidDataException("The file has no variables, or the last one is not complete.");
        }

        if (joined != widths.Count || withLabels != _labelsByCell.Count + longLabels.Count || withMissing != longMissing.Count
            || (_weight != 0 && WeightColumn is null))
        {
            throw UnknownVariable();
        }

        foreach (var column in columns)
        {
            if (column.Variable.ReasonColumn is { } reasons && used.Contains(reasons))
            {
                throw new ArgumentException(
                    $"The column of reasons for '{MessageText.Describe(column.Variable.Name)}' would have the name of a variable, "
                    + $"'{MessageText.Describe(reasons)}'. Set {nameof(SpssOptions)}.{nameof(SpssOptions.ReasonSuffix)}.", nameof(options));
            }
        }

        return [.. columns];
    }

    // The codes keep copies, because the caller can hold them for longer than the bytes of the file.
    private SavTextCodes TextCodes(in Record record, SavLabelSet? labels, ReadOnlyMemory<byte>[] others, string name)
    {
        string where = $"A code of '{MessageText.Describe(name)}'";
        var missing = new List<(byte[], string)>();
        for (int i = 0; i < record.Missing.Length; i += CellSize)
        {
            Add(record.Missing.Span.Slice(i, CellSize));
        }

        foreach (var other in others)
        {
            Add(other.Span);
        }

        return new(labels?.Texts(Text, where), [.. missing]);

        void Add(ReadOnlySpan<byte> code) => missing.Add((SavText.Trim(code).ToArray(), Text.DecodeField(code, where)));
    }

    private SavNumberCodes NumberCodes(in Record record, SavKind kind, SavLabelSet? labels, string name)
    {
        var cells = record.Missing.Span;
        SpssMissingRange? range = null;
        if (record.HasRange)
        {
            // The ends of the range come first, and then perhaps one more code.
            double low = _input.ToDouble(cells);
            double high = _input.ToDouble(cells[CellSize..]);
            cells = cells[(2 * CellSize)..];
            // SPSS 21 and later can use SYSMIS for LOWEST. Only the ends of a range have this meaning.
            low = low == _lowest || low == SystemMissing ? double.NegativeInfinity : low;
            high = high == _highest ? double.PositiveInfinity : high;
            if (!(low <= high)) // Also rejects NaN at either end.
            {
                throw new InvalidDataException($"The range of missing codes of '{MessageText.Describe(name)}' is not valid.");
            }

            range = new(low, high);
        }

        double[] missing = new double[cells.Length / CellSize];
        for (int i = 0; i < missing.Length; i++)
        {
            missing[i] = ToNumber(cells[(i * CellSize)..]);
        }

        return new(kind, labels?.Numbers(Text, ToNumber, $"A code of '{MessageText.Describe(name)}'"), missing, range);
    }

    // A code can be the number that stands for no answer. The frame has NaN there.
    private double ToNumber(ReadOnlySpan<byte> cell) => _input.ToDouble(cell) is var value && value == SystemMissing ? double.NaN : value;

    // For each variable: its name, its width and its labels. Each text has its length before it.
    private Dictionary<string, SavLabelSet> ReadLongTextLabels()
    {
        var sets = new Dictionary<string, SavLabelSet>(StringComparer.Ordinal);
        var record = _input.Part(Extension(LongTextLabels));
        while (record.Remaining > 0)
        {
            string name = ReadName(record);
            _ = record.Int32();
            int count = ReadLabelCount(record);
            var labels = new List<(ReadOnlyMemory<byte>, ReadOnlyMemory<byte>)>();
            for (int i = 0; i < count; i++)
            {
                labels.Add((record.Take(record.Int32()), record.Take(record.Int32())));
            }

            if (!sets.TryAdd(name, new(labels)))
            {
                throw LabeledTwice();
            }
        }

        return sets;
    }

    // For each variable: its name, the number of codes, their length and the codes.
    private Dictionary<string, ReadOnlyMemory<byte>[]> ReadLongTextMissing()
    {
        var sets = new Dictionary<string, ReadOnlyMemory<byte>[]>(StringComparer.Ordinal);
        var record = _input.Part(Extension(LongTextMissing));
        while (record.Remaining > 0)
        {
            string name = ReadName(record);
            int count = record.Take(1).Span[0];
            int length = record.Int32();
            if (count is 0 or > 3)
            {
                throw new InvalidDataException($"'{MessageText.Describe(name)}' has {count} missing codes. A text can have up to 3.");
            }

            var codes = new ReadOnlyMemory<byte>[count];
            for (int i = 0; i < count; i++)
            {
                // Old versions of PSPP repeat the length before each code.
                if (i > 0 && record.Remaining >= sizeof(int) && record.ToInt32(record.Rest.Span) == length)
                {
                    _ = record.Int32();
                }

                codes[i] = record.Take(length);
            }

            if (!sets.TryAdd(name, codes))
            {
                throw new InvalidDataException($"The file declares the missing codes of '{MessageText.Describe(name)}' twice.");
            }
        }

        return sets;
    }

    private string ReadName(SavBytes record) => Text.Decode(SavText.Trim(record.Take(record.Int32()).Span), "The name of a variable");

    // SPSS stores a text of more than 255 bytes as several variables of up to 255. There is one for each 252 bytes of the
    // width, but the bytes fill all 255 of each, so the last can be unused.
    private (int Width, int Next, Range[] Parts) JoinText(int first, string text)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int width)
            || width is <= MaxPart or > MaxWidth
            || first + Parts(width) > _records.Count)
        {
            throw new InvalidDataException("A long text has a width that is not valid.");
        }

        int next = first + Parts(width);
        var parts = new List<Range>();
        int left = width;
        for (int i = first; i < next; i++)
        {
            // Every part but the last is full. Some versions of SPSS make the last one wider, up to the end of its last cell.
            var record = _records[i];
            int expected = i < next - 1 ? MaxPart : width - ((next - 1 - first) * WidthPerPart);
            if (record.Width < expected || record.Cells != Cells(expected))
            {
                throw new InvalidDataException("A long text has a part that is not valid.");
            }

            int length = Math.Min(left, expected);
            if (length > 0)
            {
                parts.Add(record.Bytes(length));
                left -= length;
            }
        }

        return (width, next, [.. parts]);

        static int Parts(int width) => (width + WidthPerPart - 1) / WidthPerPart;
    }

    // Each record gives a level, perhaps a width on the screen, and an alignment.
    private SpssMeasurementLevel[] Levels()
    {
        var levels = new SpssMeasurementLevel[_records.Count];
        var data = Extension(Display).Span;
        int size = data.Length / sizeof(int) / Math.Max(1, _records.Count);
        if (size is 2 or 3 && data.Length == size * sizeof(int) * _records.Count)
        {
            for (int i = 0; i < levels.Length; i++)
            {
                int level = _input.ToInt32(data.Slice(i * size * sizeof(int), sizeof(int)));
                levels[i] = level is >= 1 and <= 3 ? (SpssMeasurementLevel)level : SpssMeasurementLevel.Unknown;
            }
        }

        return levels;
    }

    // Reads NAME=VALUE, with a separator between the pairs and perhaps after the last.
    private Dictionary<string, string> Pairs(int subtype, ReadOnlySpan<byte> separator)
    {
        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);

        // Trim the end only once. A check for each pair would scan a long run of spaces there again and again.
        var data = SavText.Trim(Extension(subtype).Span);
        while (!data.IsEmpty)
        {
            int end = data.IndexOf(separator);
            var pair = SavText.Trim(end < 0 ? data : data[..end]);
            int sign = pair.IndexOf((byte)'=');
            if (sign < 0 || !pairs.TryAdd(Text.Decode(pair[..sign], "The name of a variable"),
                Text.Decode(pair[(sign + 1)..], "The name of a variable")))
            {
                throw new InvalidDataException("The file has a list of names that is not valid.");
            }

            data = end < 0 ? default : data[(end + separator.Length)..];
        }

        return pairs;
    }

    // Null if the field holds only padding.
    private string? Optional(ReadOnlyMemory<byte> field, string where, bool mayBeCut)
    {
        var bytes = SavText.Trim(field.Span);
        return bytes.IsEmpty ? null : Text.Decode(bytes, where, isFull: mayBeCut && bytes.Length == field.Length);
    }

    internal static int Cells(int width) => Math.Max(1, (width + CellSize - 1) / CellSize);

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Record(ReadOnlyMemory<byte> Name, ReadOnlyMemory<byte> Label, int Width, int Format, int FirstCell,
        ReadOnlyMemory<byte> Missing, bool HasRange)
    {
        internal int Cells => Cells(Width);

        internal Range Bytes(int length) => (FirstCell * CellSize)..((FirstCell * CellSize) + length);
    }
}
