// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Csv;

internal sealed class CsvSampler
{
    private readonly int _maxRecords;
    private CsvColumnPreview[] _columns = [];
    private ImmutableArray<string>[] _tokens = [];
    private int _count;

    internal CsvSampler(int maxRecords, CsvOptions options)
    {
        Options = options.Validate(null);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRecords);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxRecords, Options.Limits.MaxRows);
        _maxRecords = maxRecords;
    }

    internal CsvOptions Options { get; }
    internal bool NeedsRecord => _count < _maxRecords;

    internal void Header(CsvRecords records)
    {
        var names = records.Header();
        _columns = new CsvColumnPreview[names.Count];
        _tokens = new ImmutableArray<string>[names.Count];
        for (int i = 0; i < names.Count; i++)
        {
            _columns[i] = new CsvColumnPreview(names[i]);
            _tokens[i] = Options.Tokens(names[i]);
        }
    }

    internal void Add(CsvRecords records)
    {
        if (records.FieldCount != _columns.Length)
        {
            throw new InvalidDataException($"Invalid width in the sample on line {records.StartLine}.");
        }

        for (int i = 0; i < _columns.Length; i++)
        {
            var column = _columns[i];
            if (records.TooLong(i))
            {
                throw new InvalidDataException($"Overlong field in the sample on line {records.StartLine}.");
            }

            var value = records.Field(i);
            if (TextColumn.IsMissing(value, _tokens[i]))
            {
                column.MissingCount++;
                continue;
            }

            if (column.HasConflicts)
            {
                continue;
            }

            var observed = Infer(value);
            if (column.SuggestedType is not { } previous || previous == observed)
            {
                column.SuggestedType = observed;
            }
            else if (IsNumeric(previous) && IsNumeric(observed))
            {
                column.SuggestedType = typeof(decimal);
            }
            else
            {
                column.SuggestedType = typeof(string);
                column.HasConflicts = true;
            }
        }

        _count++;
    }

    internal CsvPreview Result() => new(_count, _columns);

    private static bool IsNumeric(Type type) => type == typeof(long) || type == typeof(decimal);

    private Type Infer(ReadOnlySpan<char> value)
    {
        if (value.Length == 0 || value.Contains('\0'))
        {
            return typeof(string);
        }

        // A code can have a sign, such as -001, and loses its zeros as a number. Look for the first digit, because the
        // sign of a culture can be longer than one character.
        int digit = value.IndexOfAnyInRange('0', '9');
        if (digit >= 0 && digit + 1 < value.Length && value[digit] == '0' && char.IsAsciiDigit(value[digit + 1]))
        {
            return typeof(string);
        }

        if (long.TryParse(value, NumberStyles.AllowLeadingSign, Options.Culture, out _))
        {
            return typeof(long);
        }

        if (bool.TryParse(value, out _))
        {
            return typeof(bool);
        }

        if (decimal.TryParse(value, NumberStyles.Float, Options.Culture, out _))
        {
            try
            {
                TextDecimal.Parse(value, Options.Culture);
                return typeof(decimal);
            }
            catch (Exception error) when (error is FormatException or OverflowException)
            {
                // Keep text when the runtime parser would round a value or accept a different syntax.
            }
        }

        return typeof(string);
    }
}
