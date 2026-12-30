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
        if (FindWrongLength(records) is { } position)
        {
            var cut = Array.Find(_fields, field => field.Field.End >= position).Column;
            Session.Check(cut?.Buffer, FrameImportReason.WrongRecordLength, position: position);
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

    // The first position where the record differs from the layout, or null if it has the right length.
    private int? FindWrongLength(FixedWidthRecords records)
    {
        if (records.Length != _layout.RecordLength)
        {
            return (int)Math.Min(records.Length, _layout.RecordLength) + 1;
        }

        // A line ending inside a record means that the file has lines after all, and every later record would be wrong.
        int lineEnding = _layout.HasLineEndings ? -1 : records.Bytes.IndexOfAny((byte)'\r', (byte)'\n');
        return lineEnding < 0 ? null : lineEnding + 1;
    }

    private FrameImportReason? Stage(TextColumn column, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var status = Utf8.ToUtf16(bytes.Trim((byte)' '), _text, out _, out int length, replaceInvalidSequences: false);
        return status == OperationStatus.Done
            ? column.Stage(_text.AsSpan(0, length), cancellationToken)
            : FrameImportReason.InvalidFormat;
    }
}
