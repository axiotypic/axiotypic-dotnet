// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Csv;

internal sealed class CsvOutput
{
    private static readonly UTF8Encoding s_utf8 = new(false, true);
    private readonly ArrayBufferWriter<byte> _buffer = new();
    private readonly CsvOptions _options;
    private readonly string _delimiter;
    private readonly FrameSchema _schema;
    private readonly string[] _header;
    private readonly Func<int, string>[] _columns;
    private readonly int _rows;
    private long _remaining;
    private int _row = -1;
    private int _column;

    internal CsvOutput(IReadOnlyDataFrame frame, FrameSchema schema, CsvOptions options)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(schema);
        _options = options.Validate(schema);
        _schema = schema;
        _remaining = _options.MaxBytes;
        _delimiter = _options.Delimiter.ToString();
        var binding = frame.Bind(schema);
        _rows = binding.RowCount;
        if (_rows > _options.Limits.MaxRows)
        {
            throw new InvalidOperationException("The frame exceeds the CSV row limit.");
        }

        var visitor = new ColumnWriter(binding, _options);
        var names = new HashSet<string>(StringComparer.Ordinal);
        _columns = new Func<int, string>[schema.Fields.Count];
        _header = new string[_columns.Length];
        for (int i = 0; i < _columns.Length; i++)
        {
            var column = schema.Fields[i];
            var field = FieldTypes.Resolve(column);
            _header[i] = field.SourceName ?? column.Name;
            if (field.Ordinal is { } ordinal && ordinal != i)
            {
                throw new ArgumentException(
                    $"Field '{MessageText.Describe(column.Name)}' requests ordinal {ordinal} "
                    + $"but would be written at {i}.",
                    nameof(schema));
            }

            if (!names.Add(_header[i]))
            {
                throw new ArgumentException(
                    $"Duplicate output header '{MessageText.Describe(_header[i])}'.", nameof(schema));
            }

            _columns[i] = field.Accept(visitor);
        }
    }

    internal ReadOnlyMemory<byte> Bytes => _buffer.WrittenMemory;

    internal bool NextBlock(CancellationToken cancellationToken = default)
    {
        _buffer.ResetWrittenCount();
        while (_row < _rows && _buffer.WrittenCount < 16384)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_column != 0)
            {
                Encode(_delimiter);
            }

            // Pause between fields so even very wide records need only one block plus the current field.
            WriteField(_row < 0 ? _header[_column] : _columns[_column](_row));
            _column++;
            if (_column == _columns.Length)
            {
                Encode("\r\n");
                _column = 0;
                _row++;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return _buffer.WrittenCount != 0;
    }

    private void WriteField(string text)
    {
        if (text.Length > _options.Limits.MaxFieldLength)
        {
            throw new InvalidOperationException($"{Place()} exceeds the CSV length limit.");
        }

        if (text.Length > 0 && !char.IsWhiteSpace(text[0]) && !char.IsWhiteSpace(text[^1]) && text[0] != '\uFEFF'
            && !text.Contains(_options.Delimiter, StringComparison.Ordinal) && !text.AsSpan().ContainsAny('"', '\r', '\n'))
        {
            Encode(text);
            return;
        }

        Encode("\"");
        var rest = text.AsSpan();
        int index;
        while ((index = rest.IndexOf('"')) >= 0)
        {
            Encode(rest[..index]);
            Encode("\"\"");
            rest = rest[(index + 1)..];
        }

        Encode(rest);
        Encode("\"");
    }

    private void Encode(ReadOnlySpan<char> text)
    {
        int length;
        try
        {
            length = s_utf8.GetByteCount(text);
        }
        catch (EncoderFallbackException error)
        {
            throw new InvalidOperationException(
                $"{Place()} has a lone surrogate character, which UTF-8 cannot hold.", error);
        }

        if (length > _remaining)
        {
            throw new InvalidOperationException("The output exceeds the CSV byte limit.");
        }

        _remaining -= length;
        _buffer.Advance(s_utf8.GetBytes(text, _buffer.GetSpan(length)));
    }

    private string Place()
    {
        string name = MessageText.Describe(_schema.Fields[_column].Name);
        return _row < 0 ? $"The header of column '{name}'" : $"Record {_row}, column '{name}'";
    }

    private sealed class ColumnWriter(FrameBinding binding, CsvOptions options) : IFieldVisitor<Func<int, string>>
    {
        public Func<int, string> Visit<TSource, T>(ImportField<TSource, T> field) where T : IEquatable<T>
        {
            if (field.HasConversion)
            {
                throw new ArgumentException(
                    $"Use an output field without a read conversion for '{MessageText.Describe(field.Name)}'.",
                    nameof(field));
            }

            var rules = field.Rules;
            var series = binding.Column(rules.Column);
            var tokens = options.Tokens(field.Name);
            var codec = TextCodecs.Get<T>();
            return row =>
            {
                var value = series[row];
                if (CategorySet.IsMissing(value))
                {
                    if (tokens.IsEmpty || !rules.AllowsNull || !CategorySet.IsMissing(rules.Missing))
                    {
                        throw new InvalidOperationException(
                            $"Record {row}, column '{MessageText.Describe(field.Name)}' requires a missing token "
                            + "and a rule that preserves missing values.");
                    }

                    return tokens[0];
                }

                if (rules.Categories is { } levels && !levels.Contains(value))
                {
                    throw new InvalidOperationException(
                        $"Record {row}, column '{MessageText.Describe(field.Name)}' is outside the declared "
                        + "categories.");
                }

                string text = codec.Format(value, options.Culture);
                if (tokens.Contains(text))
                {
                    throw new InvalidOperationException(
                        $"Record {row}, column '{MessageText.Describe(field.Name)}' collides with a missing token.");
                }

                return text;
            };
        }
    }
}
