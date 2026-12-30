// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text.Unicode;

namespace Axiotypic.DataFrames.Import;

// Buffers follow the layout. Fields are read by position, so that problems come out in the order of the file.
internal sealed class FixedWidthInput
{
    private readonly FixedWidthLayout _layout;
    private readonly (FixedWidthField Field, TextColumn Column)[] _fields;

    // Each byte of UTF-8 gives at most one UTF-16 code unit.
    private readonly char[] _text;
    private long _line;

    internal FixedWidthInput(FixedWidthLayout layout, FrameImportOptions options, bool report)
    {
        if (layout.Fields.IsEmpty)
        {
            throw new ArgumentException("The layout has no fields.", nameof(layout));
        }

        options.Validate(layout.Fields.Length);
        _layout = layout;
        _fields = [.. layout.Fields.Select(field => (field, TextColumn.Create(FieldTypes.Resolve(field.Column), ordinal: null,
            field.Missing, CultureInfo.InvariantCulture, options.MaxFieldLength)))];
        Session = new([.. _fields.Select(static field => field.Column.Buffer)], options, "fixed-width", report);
        Array.Sort(_fields, static (left, right) =>
            (left.Field.Start, left.Field.Width).CompareTo((right.Field.Start, right.Field.Width)));
        _text = new char[_fields.Max(static field => field.Field.Width)];
    }

    internal ImportSession Session { get; }

    internal void Append(FixedWidthRecords records, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Session.BeginRecord(_layout.HasLineEndings ? ++_line : null);
        if (records.Length != _layout.RecordLength)
        {
            int position = (int)Math.Min(records.Length, _layout.RecordLength) + 1;
            Session.Check(FindColumn(position), FrameImportReason.WrongRecordLength, position: position);
        }
        else if (!_layout.HasLineEndings && records.Bytes.IndexOfAny((byte)'\r', (byte)'\n') is >= 0 and var index)
        {
            // The file has lines after all, or a stray one. Every later record would start in the wrong place and could still
            // look valid.
            Session.Stop(FindColumn(index + 1), FrameImportReason.WrongRecordLength, index + 1,
                $"has a line ending at position {index + 1}, but the layout says that the file has none. The import stopped, because "
                + "later records would start in the wrong place.");
        }
        else
        {
            foreach (var (field, column) in _fields)
            {
                var error = Stage(column, records.Bytes.Slice(field.Start - 1, field.Width), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                Session.Check(column.Buffer, error, position: field.Start);
            }
        }

        Session.Commit();
    }

    // The first field that reaches a position, or null if there is none.
    private ColumnBuffer? FindColumn(int position) => Array.Find(_fields, field => field.Field.End >= position).Column?.Buffer;

    private FrameImportReason? Stage(TextColumn column, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var status = Utf8.ToUtf16(bytes.Trim((byte)' '), _text, out _, out int length, replaceInvalidSequences: false);
        return status == OperationStatus.Done
            ? column.Stage(_text.AsSpan(0, length), cancellationToken)
            : FrameImportReason.InvalidFormat;
    }
}
