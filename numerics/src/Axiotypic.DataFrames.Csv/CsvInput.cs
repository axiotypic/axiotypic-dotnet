// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Csv;

// Buffers follow the schema. Input slots follow the file so diagnostics come out in source order.
internal sealed class CsvInput
{
    private readonly TextColumn?[] _slots;
    private readonly ImportSession _session;

    internal CsvInput(CsvRecords records, FrameSchema schema, CsvOptions options, bool report)
    {
        var header = records.Header();
        var bindings = InputColumns.Bind(schema, header.Count, i => header[i]);
        _slots = new TextColumn[header.Count];
        var buffers = new ColumnBuffer[bindings.Length];
        for (int i = 0; i < bindings.Length; i++)
        {
            var (field, ordinal) = bindings[i];
            var column = TextColumn.Create(field, ordinal, options.Tokens(schema.Fields[i].Name), options.Culture,
                options.Limits.MaxFieldLength);
            _slots[ordinal] = column;
            buffers[i] = column.Buffer;
        }

        _session = new(buffers, options.Limits, "csv", report);
    }

    internal ImportSession Session => _session;

    internal void Append(CsvRecords records, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _session.BeginRecord(records.StartLine);
        if (records.FieldCount != _slots.Length)
        {
            int first = Math.Min(records.FieldCount, _slots.Length);
            var missing = first < _slots.Length ? _slots[first] : null;
            _session.Check(missing?.Buffer, FrameImportReason.WrongFieldCount, first);
        }
        else
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var column = _slots[i];
                if (records.TooLong(i))
                {
                    _session.Check(column?.Buffer, FrameImportReason.FieldTooLong, i);
                }
                else if (column is not null)
                {
                    var error = column.Stage(records.Field(i), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    _session.Check(column.Buffer, error);
                }
            }
        }

        _session.Commit();
    }
}
