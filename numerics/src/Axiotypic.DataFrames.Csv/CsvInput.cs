// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Csv;

// Buffers follow the schema. Input slots follow the file so diagnostics come out in source order.
internal sealed class CsvInput
{
    private readonly CsvColumn?[] _slots;
    private readonly ImportSession _session;

    internal CsvInput(CsvRecords records, FrameSchema schema, CsvOptions options, bool report)
    {
        var header = records.Header();
        var bindings = InputColumns.Bind(schema, header.Count, i => header[i]);
        _slots = new CsvColumn[header.Count];
        var buffers = new ColumnBuffer[bindings.Length];
        for (int i = 0; i < bindings.Length; i++)
        {
            var (field, ordinal) = bindings[i];
            var column = field.Accept(new ColumnReader(options, ordinal));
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

    private sealed class ColumnReader(CsvOptions options, int ordinal) : IFieldVisitor<CsvColumn>
    {
        public CsvColumn Visit<TSource, T>(ImportField<TSource, T> field) where T : IEquatable<T>
        {
            var input = field.CreateInput(options.Limits.MaxFieldLength, ordinal);
            var tokens = options.Tokens(field.Name);
            // A custom converter sees the original input and decides what the frame keeps.
            return input switch
            {
                FieldInput<string, T> text when !field.HasConversion => Pooled(text, new CsvTextPool().Parse),
                FieldInput<NaValue<string>, T> optional when !field.HasConversion =>
                    Pooled(optional, new CsvTextPool().ParseOptional),
                _ => new CsvColumn<TSource, T>(input, CsvCodecs.Get<TSource>().Parse, tokens, options.Culture),
            };

            CsvColumn Pooled<TText>(FieldInput<TText, T> text, Func<ReadOnlySpan<char>, CultureInfo, TText> parse)
            {
                text.Buffer.GrowInBlocks();
                return new CsvColumn<TText, T>(text, parse, tokens, options.Culture);
            }
        }
    }

    private abstract class CsvColumn(ColumnBuffer buffer)
    {
        internal ColumnBuffer Buffer { get; } = buffer;
        internal abstract FrameImportReason? Stage(ReadOnlySpan<char> text, CancellationToken cancellationToken);
    }

    private sealed class CsvColumn<TSource, T>(FieldInput<TSource, T> input, Func<ReadOnlySpan<char>, CultureInfo, TSource> parse,
        ImmutableArray<string> tokens, CultureInfo culture) : CsvColumn(input.Buffer) where T : IEquatable<T>
    {
        internal override FrameImportReason? Stage(ReadOnlySpan<char> text, CancellationToken cancellationToken)
        {
            if (CsvOptions.IsMissing(text, tokens))
            {
                return input.Buffer.Missing();
            }

            TSource value;
            try
            {
                value = parse(text, culture);
            }
            catch (FormatException)
            {
                return FrameImportReason.InvalidFormat;
            }
            catch (OverflowException)
            {
                return FrameImportReason.OutOfRange;
            }

            return input.Stage(value, cancellationToken);
        }
    }
}
