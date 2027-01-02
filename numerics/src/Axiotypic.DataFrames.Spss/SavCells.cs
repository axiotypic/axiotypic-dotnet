// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// Turns the bytes of one column into values.
internal abstract class SavCells
{
    private readonly string _name;
    private readonly string? _reasonName;
    private readonly NaValue<string>[]? _reasons;

    private SavCells(string name, string? reasonName, int rows)
    {
        _name = name;
        _reasonName = reasonName;
        _reasons = reasonName is null ? null : new NaValue<string>[rows];
    }

    internal abstract void Set(int row, ReadOnlySpan<byte> bytes);

    // The column, and the column of reasons if there is one.
    internal IEnumerable<ReadOnlySeries> ToSeries() => _reasons is null
        ? [ToSeries(_name)]
        : [ToSeries(_name), ReadOnlySeries.Create(_reasons, _reasonName)];

    private protected abstract ReadOnlySeries ToSeries(string name);

    internal static SavCells Create(SavColumn column, int index, int rows, SavBytes input, SavDictionary dictionary,
        SpssOptions options)
    {
        string name = column.Variable.Name;
        string source = options.Limits.Source ?? "spss";
        bool omitsCodes = options.MissingCodeHandling != SpssMissingCodeHandling.Keep && column.Codes.HasMissing;
        if (column.Codes is SavTextCodes texts)
        {
            return omitsCodes
                ? new Text<NaValue<string>>(column, rows, dictionary.Text, options.Limits.MaxFieldLength, RejectText, texts, value => value)
                : new Text<string>(column, rows, dictionary.Text, options.Limits.MaxFieldLength, RejectText, null, value => value);
        }

        var codes = (SavNumberCodes)column.Codes;
        return column.Kind switch
        {
            SavKind.Date => Numbers(NaValue<DateOnly>.Na, Date, value => SavTime.ToDate(value) ?? NaValue<DateOnly>.Na),
            SavKind.DateTime => Numbers(NaValue<DateTime>.Na, DateAndTime, value => SavTime.ToDateTime(value) ?? NaValue<DateTime>.Na),
            _ => Numbers(double.NaN, (_, value) => value, value => value),
        };

        // A code is compared as a number, before the conversion. So 99 can be a code in a column of dates.
        Numbers<T> Numbers<T>(T missing, Func<int, double, T> convert, Func<double, T> convertCode) where T : IEquatable<T> =>
            new(column, rows, input, dictionary.SystemMissing, omitsCodes ? codes : null, missing, convert, codes.OnFrame(convertCode));

        NaValue<DateOnly> Date(int row, double seconds)
        {
            var (midnight, hasTime) = SavTime.Split(seconds);
            var day = SavTime.ToDateTime(midnight) ?? throw Reject(row, typeof(DateOnly), FrameImportReason.OutOfRange);
            return options.DropTimeFromDates || !hasTime
                ? DateOnly.FromDateTime(day)
                : throw Reject(row, typeof(DateOnly), FrameImportReason.InvalidFormat);
        }

        NaValue<DateTime> DateAndTime(int row, double seconds) =>
            SavTime.ToDateTime(seconds) ?? throw Reject(row, typeof(DateTime), FrameImportReason.OutOfRange);

        FrameImportException RejectText(int row, FrameImportReason reason) => Reject(row, typeof(string), reason);

        FrameImportException Reject(int row, Type type, FrameImportReason reason) =>
            new(new FrameImportIssue(source, row, index, name, type, reason));
    }

    // The codes are null if the caller keeps them or there are none.
    private sealed class Numbers<T>(SavColumn column, int rows, SavBytes input, double systemMissing, SavNumberCodes? codes,
        T missing, Func<int, double, T> convert, ReadOnlyValueLabelCollection<T>? labels)
        : SavCells(column.Variable.Name, column.Variable.ReasonColumn, rows)
        where T : IEquatable<T>
    {
        private readonly T[] _values = new T[rows];
        private readonly Range _cell = column.Parts[0];

        internal override void Set(int row, ReadOnlySpan<byte> bytes)
        {
            double value = input.ToDouble(bytes[_cell]);
            if (value == systemMissing || double.IsNaN(value))
            {
                _values[row] = missing;
            }
            else if (codes is not null && codes.IsMissing(value))
            {
                _values[row] = missing;
                // OmitReasons skips formatting and caching the numbers in a missing range.
                _reasons?[row] = codes.Reason(value);
            }
            else
            {
                _values[row] = convert(row, value);
            }
        }

        private protected override ReadOnlySeries ToSeries(string name) => ReadOnlySeries.Create(_values, name, valueLabels: labels);
    }

    private sealed class Text<T>(SavColumn column, int rows, SavText text, int maxLength,
        Func<int, FrameImportReason, Exception> reject, SavTextCodes? codes, Func<string, T> convert)
        : SavCells(column.Variable.Name, column.Variable.ReasonColumn, rows)
        where T : IEquatable<T>
    {
        private readonly T[] _values = new T[rows];
        private readonly Range[] _parts = column.Parts;

        // Join the parts before decoding, because a letter can be split between two.
        private readonly byte[] _joined = column.Parts.Length == 1 ? [] : new byte[column.Parts.Sum(part => part.End.Value - part.Start.Value)];

        internal override void Set(int row, ReadOnlySpan<byte> bytes)
        {
            var value = _parts.Length == 1 ? bytes[_parts[0]] : Join(bytes);
            var trimmed = SavText.Trim(value);
            if (codes?.Reason(trimmed) is { } reason)
            {
                // The array holds missing values from the start.
                _reasons?[row] = reason;
                return;
            }

            string decoded = text.TryDecode(trimmed, isFull: trimmed.Length == value.Length)
                ?? throw text.Invalid($"Row {row}, column '{MessageText.Describe(column.Variable.Name)}'");
            _values[row] = decoded.Length <= maxLength ? convert(decoded) : throw reject(row, FrameImportReason.FieldTooLong);
        }

        private protected override ReadOnlySeries ToSeries(string name) =>
            ReadOnlySeries.Create(_values, name, valueLabels: ((SavTextCodes)column.Codes).OnFrame(convert));

        private ReadOnlySpan<byte> Join(ReadOnlySpan<byte> bytes)
        {
            int length = 0;
            foreach (var part in _parts)
            {
                bytes[part].CopyTo(_joined.AsSpan(length));
                length += part.End.Value - part.Start.Value;
            }

            return _joined;
        }
    }
}

internal static class SavTime
{
    private const double Day = 24 * 60 * 60;

    // SPSS counts seconds from the start of 14 October 1582, the day before the Gregorian calendar began.
    private static readonly DateTime Start = new(1582, 10, 14, 0, 0, 0, DateTimeKind.Unspecified);

    // The first second of year 10000. The last 152 ticks of year 9999 round up to this second.
    private static readonly long End = (DateTime.MaxValue.Ticks + 1 - Start.Ticks) / TimeSpan.TicksPerSecond;

    internal static double? ToSeconds(DateTime time)
    {
        var (seconds, ticks) = Math.DivRem(time.Ticks - Start.Ticks, TimeSpan.TicksPerSecond);
        double rounded = seconds + ((double)ticks / TimeSpan.TicksPerSecond);
        return rounded < End ? rounded : null;
    }

    internal static double ToSeconds(DateOnly date) => (date.DayNumber - DateOnly.FromDateTime(Start).DayNumber) * Day;

    // The start of the day that holds this time. Rounding to ticks could move a time just before midnight to the next day,
    // but a remainder is exact.
    internal static (double Midnight, bool HasTime) Split(double seconds)
    {
        double time = seconds % Day;
        return (seconds - time - (time < 0 ? Day : 0), time != 0);
    }

    // Null if .NET has no such date.
    internal static DateTime? ToDateTime(double seconds)
    {
        double whole = Math.Floor(seconds);
        if (!(whole >= (DateTime.MinValue - Start).TotalSeconds && whole < End))
        {
            return null;
        }

        // Convert the fraction by itself, because the whole number of ticks can exceed what a double holds exactly.
        long ticks = Start.Ticks + ((long)whole * TimeSpan.TicksPerSecond)
            + (long)Math.Round((seconds - whole) * TimeSpan.TicksPerSecond);
        return ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks) : null;
    }

    // Null if this is not the start of a day that .NET has.
    internal static DateOnly? ToDate(double seconds) =>
        Split(seconds) is (var midnight, false) && ToDateTime(midnight) is { } day ? DateOnly.FromDateTime(day) : null;

    // A code of a column of dates can be a number that is not a date.
    internal static SeriesValue ToValue(SavKind kind, double number) => kind switch
    {
        SavKind.Date when ToDate(number) is { } date => SeriesValue.FromDateOnly(date),
        SavKind.DateTime when ToDateTime(number) is { } time => SeriesValue.FromDateTime(time),
        _ => SeriesValue.FromFloat64(number),
    };

    internal static string Describe(SavKind kind, double number) => kind switch
    {
        SavKind.Date when ToDate(number) is { } date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        SavKind.DateTime when ToDateTime(number) is { } time =>
            time.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        _ => number.ToString(CultureInfo.InvariantCulture),
    };
}
