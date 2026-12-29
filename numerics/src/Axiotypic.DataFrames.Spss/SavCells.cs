// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// Turns the bytes of one column into values.
internal abstract class SavCells
{
    internal abstract void Set(int row, ReadOnlySpan<byte> bytes);

    internal abstract ReadOnlySeries ToSeries();

    internal static SavCells Create(SavColumn column, int index, int rows, SavBytes input, SavDictionary dictionary,
        SpssOptions options)
    {
        string name = column.Variable.Name;
        string source = options.Limits.Source ?? "spss";
        return column.Kind switch
        {
            SavKind.Text => new Text(name, column.Parts, rows, dictionary.Text, options.Limits.MaxFieldLength,
                (row, reason) => Reject(row, typeof(string), reason)),
            SavKind.Date => new Numbers<NaValue<DateOnly>>(name, rows, Value(Date)),
            SavKind.DateTime => new Numbers<NaValue<DateTime>>(name, rows, Value(DateAndTime)),
            _ => new Numbers<double>(name, rows, Value((_, value) => value)),
        };

        Func<int, ReadOnlySpan<byte>, T> Value<T>(Func<int, double, T> convert)
        {
            var cell = column.Parts[0];
            double missing = dictionary.SystemMissing;
            return (row, bytes) =>
            {
                double value = input.ToDouble(bytes[cell]);
                return convert(row, value == missing ? double.NaN : value);
            };
        }

        NaValue<DateOnly> Date(int row, double seconds)
        {
            if (double.IsNaN(seconds))
            {
                return NaValue<DateOnly>.Na;
            }

            var (midnight, hasTime) = SavTime.Split(seconds);
            var day = SavTime.ToDateTime(midnight) ?? throw Reject(row, typeof(DateOnly), FrameImportReason.OutOfRange);
            return options.DropTimeFromDates || !hasTime
                ? DateOnly.FromDateTime(day)
                : throw Reject(row, typeof(DateOnly), FrameImportReason.InvalidFormat);
        }

        NaValue<DateTime> DateAndTime(int row, double seconds) => double.IsNaN(seconds)
            ? NaValue<DateTime>.Na
            : SavTime.ToDateTime(seconds) ?? throw Reject(row, typeof(DateTime), FrameImportReason.OutOfRange);

        FrameImportException Reject(int row, Type type, FrameImportReason reason) =>
            new(new FrameImportIssue(source, row, index, name, type, reason));
    }

    private sealed class Numbers<T>(string name, int rows, Func<int, ReadOnlySpan<byte>, T> read) : SavCells
        where T : IEquatable<T>
    {
        private readonly T[] _values = new T[rows];

        internal override void Set(int row, ReadOnlySpan<byte> bytes) => _values[row] = read(row, bytes);

        internal override ReadOnlySeries ToSeries() => ReadOnlySeries.Create(_values, name);
    }

    private sealed class Text(string name, Range[] parts, int rows, SavText text, int maxLength,
        Func<int, FrameImportReason, Exception> reject) : SavCells
    {
        private readonly string[] _values = new string[rows];

        // Join the parts before decoding, because a letter can be split between two.
        private readonly byte[] _joined = parts.Length == 1 ? [] : new byte[parts.Sum(part => part.End.Value - part.Start.Value)];

        internal override void Set(int row, ReadOnlySpan<byte> bytes)
        {
            var value = parts.Length == 1 ? bytes[parts[0]] : Join(bytes);
            var trimmed = SavText.Trim(value);
            string decoded = text.TryDecode(trimmed, isFull: trimmed.Length == value.Length)
                ?? throw text.Invalid($"Row {row}, column '{MessageText.Describe(name)}'");
            _values[row] = decoded.Length <= maxLength ? decoded : throw reject(row, FrameImportReason.FieldTooLong);
        }

        internal override ReadOnlySeries ToSeries() => ReadOnlySeries.Create(_values, name);

        private ReadOnlySpan<byte> Join(ReadOnlySpan<byte> bytes)
        {
            int length = 0;
            foreach (var part in parts)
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
    // SPSS counts seconds from the start of 14 October 1582, the day before the Gregorian calendar began.
    private static readonly DateTime Start = new(1582, 10, 14, 0, 0, 0, DateTimeKind.Unspecified);

    // The start of the day that holds this time. Rounding to ticks could move a time just before midnight to the next day,
    // but a remainder is exact.
    internal static (double Midnight, bool HasTime) Split(double seconds)
    {
        const double Day = 24 * 60 * 60;
        double time = seconds % Day;
        return (seconds - time - (time < 0 ? Day : 0), time != 0);
    }

    // Null if .NET has no such date.
    internal static DateTime? ToDateTime(double seconds)
    {
        double whole = Math.Floor(seconds);
        if (!(whole >= (DateTime.MinValue - Start).TotalSeconds && whole <= (DateTime.MaxValue - Start).TotalSeconds))
        {
            return null;
        }

        // Convert the fraction by itself, because the whole number of ticks can exceed what a double holds exactly.
        long ticks = Start.Ticks + ((long)whole * TimeSpan.TicksPerSecond)
            + (long)Math.Round((seconds - whole) * TimeSpan.TicksPerSecond);
        return ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks) : null;
    }
}
