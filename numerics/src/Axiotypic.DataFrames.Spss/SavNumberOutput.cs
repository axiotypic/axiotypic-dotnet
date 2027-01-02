// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

internal sealed class SavNumberOutput : SavOutputColumn
{
    // 15 October 1582, the first day of the Gregorian calendar. SPSS has no date before it.
    private const double FirstDay = 24 * 60 * 60;

    private readonly Func<int, double?> _at;
    private readonly SavKind _kind;
    private readonly ReadOnlySeries<NaValue<string>>? _reasons;
    private readonly Dictionary<string, double> _codeByReason = new(StringComparer.Ordinal);
    private readonly Dictionary<double, Code> _codes;
    private readonly SpssMissingRange? _range;
    private readonly double[] _missing;

    internal SavNumberOutput(SpssVariable variable, ReadOnlySeries column, ReadOnlySeries<NaValue<string>>? reasons, SavNumbers numbers)
        : base(variable, column)
    {
        (_at, _kind, _reasons) = (numbers.At, numbers.Kind, reasons);
        Format = Choose(variable, column, _kind, numbers.DefaultFormat);
        if (variable.MissingRange is { } range)
        {
            // The file uses finite values for LOWEST and HIGHEST. Check and match the range that it will store.
            double low = Math.Max(range.Low, SavDictionary.Lowest);
            double high = Math.Min(range.High, double.MaxValue);
            if (!(low <= high))
            {
                throw Reject($"The range of missing codes of '{MessageText.Describe(Name)}' does not go from a lower to a higher number that SPSS can store.");
            }

            _range = new(low, high);
        }

        _codes = Join(variable, code => CheckCode(SavNumbers.OfCode(code)), numbers.Labels.Select(label => (CheckCode(label.Value), label.Label)));
        _missing = [.. _codes.Where(code => code.Value.IsMissing && !IsInRange(code.Key)).Select(code => code.Key)];
        if (_missing.Length > (_range is null ? 3 : 1))
        {
            throw Reject($"'{MessageText.Describe(Name)}' has {_missing.Length} missing codes{(_range is null ? "" : " outside its range")}. "
                + "SPSS allows three, or a range and one more.");
        }

        ValueLabels = [.. _codes.Where(code => code.Value.Label is not null).Select(code => (ToCell(code.Key), code.Value.Label!))];

        double[] ends = _range is { } limits ? [limits.Low, limits.High] : [];
        Missing = [.. ends.Concat(_missing).Select(ToCell)];
        for (int row = 0; row < column.Length; row++)
        {
            _ = Value(row);
        }
    }

    internal override bool HasRange => _range is not null;

    internal override void Write(int row, Span<byte> cells) => WriteCell(cells, Value(row));

    private static byte[] ToCell(double value)
    {
        byte[] cell = new byte[SavDictionary.CellSize];
        WriteCell(cell, value);
        return cell;
    }

    private static void WriteCell(Span<byte> cell, double value) =>
        BinaryPrimitives.WriteDoubleLittleEndian(cell, double.IsNaN(value) ? -double.MaxValue : value);

    private double Value(int row)
    {
        double value = _at(row) ?? throw RejectRow(row, _kind == SavKind.DateTime
            ? "has a time that rounds past 31 December 9999 in SPSS."
            : "has a number with more digits than SPSS can store. Convert the column to double to write the nearest number.");
        if (Reason(_reasons, row, double.IsNaN(value)) is { } reason)
        {
            return ToCode(row, reason);
        }

        if (IsReserved(value))
        {
            throw RejectRow(row, "is infinite, or the lowest number, which means a missing value in SPSS.");
        }

        if (_kind is SavKind.Date or SavKind.DateTime && value < FirstDay)
        {
            throw RejectRow(row, "has a date before 15 October 1582, which SPSS does not allow.");
        }

        return _reasons is null || !(IsInRange(value) || _missing.AsSpan().Contains(value))
            ? value
            : throw RejectRow(row, $"has the value {SavTime.Describe(_kind, value)}, which is a code for a missing answer.");
    }

    private double ToCode(int row, string reason)
    {
        if (!_codeByReason.TryGetValue(reason, out double value))
        {
            // A system-missing value can have a label, but the reader never gives it a reason.
            var known = _codes.Where(code => !double.IsNaN(code.Key) && (code.Value.IsMissing || IsInRange(code.Key))
                && (code.Value.Label ?? SavTime.Describe(_kind, code.Key)) == reason).Select(code => code.Key);
            value = Find(row, reason, known.Concat(Parse(reason).Where(code => IsInRange(code) && !_codes.ContainsKey(code))));
            _codeByReason.Add(reason, value);
        }

        return value;
    }

    // The opposite of SavTime.Describe, for a code in the range that has no label.
    private IEnumerable<double> Parse(string reason)
    {
        if (_kind is SavKind.Date && DateOnly.TryParseExact(reason, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            yield return SavTime.ToSeconds(date);
        }
        else if (_kind is SavKind.DateTime && DateTime.TryParseExact(reason, "yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var time))
        {
            if (SavTime.ToSeconds(time) is { } seconds)
            {
                yield return seconds;
            }
        }
        else if (double.TryParse(reason, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            yield return number;
        }
    }

    private bool IsInRange(double value) => _range is { } range && value >= range.Low && value <= range.High;

    private static bool IsReserved(double value) => double.IsInfinity(value) || value == -double.MaxValue;

    private double CheckCode(double? code) => code is { } value && !IsReserved(value)
        ? value
        : throw Reject($"A code of '{MessageText.Describe(Name)}' is not a number or a date that SPSS can store.");
}
