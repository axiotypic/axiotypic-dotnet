// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The facts about a study's rows that a replay must match.</summary>
/// <remarks>
/// <para>
/// Each fingerprint starts with its rule name, followed by a SHA-256 hash of a list of values. A new rule needs a new name so two hashes
/// from different rules never look like two different studies.
/// </para>
/// <para>
/// All integers are little-endian. A count is 4 bytes. Text is its number of UTF-16 code units in 4 bytes and then those
/// units. A binary floating-point number is the 8 bytes of a double, with one form for zero.
/// </para>
/// <para>
/// A double can round a 64-bit integer or a decimal. The hash of the rows therefore has the digits of each whole number and
/// decimal as text. The hash of the cells has doubles for every type, because the check of a grid compares those.
/// </para>
/// </remarks>
internal sealed record StudyFingerprint(int RowCount, string Rows, string? ObservedCells)
{
    private const string RowRule = "rows-v1";
    private const string CellRule = "observed-cells-v1";

    private static readonly SearchValues<char> s_digits = SearchValues.Create("0123456789abcdef");

    /// <summary>Defers hashing until a check or a run needs it. All runs on one binding share the result.</summary>
    public static Lazy<StudyFingerprint> For(AnalysisPlan plan, StudyData data) =>
        new(() => new StudyFingerprint(data.RowCount, OfRows(plan, data), OfObservedCells(plan, data)));

    /// <summary>Whether two plans hash the same columns of a study in the same way.</summary>
    public static bool HasSameColumns(AnalysisPlan first, AnalysisPlan second)
    {
        return Columns(first).SequenceEqual(Columns(second));

        static IEnumerable<(string Name, bool IsNumber)> Columns(AnalysisPlan plan) => plan.Description.Inputs
            .Select(input => (input.Name, input is PlanNumber))
            .Prepend((plan.Sample!.KeyColumn, false))
            .Append((plan.Description.Response.Successes.Name, true))
            .Append((plan.Description.Response.Trials.Name, true));
    }

    /// <summary>Hashes the rows as an earlier plan did, for a study that was checked against another plan.</summary>
    /// <returns>The hash, or null if a column of the earlier plan is missing, has a missing label or has another type.</returns>
    public static string? FindRows(AnalysisPlan plan, StudyData data)
    {
        var response = plan.Description.Response;
        return IsComplete(plan.Sample!.KeyColumn, values => SavedKeyType.TryReadLabels(values)) &&
            plan.Description.Inputs.All(input => input is PlanNumber number
                ? IsComplete(input.Name, values => number.TryRead(values)) && Digits(data, input.Name)?.Contains(null) != true
                : IsComplete(input.Name, values => SavedKeyType.TryReadLabels(values))) &&
            IsComplete(response.Successes.Name, values => response.Successes.TryRead(values)) &&
            IsComplete(response.Trials.Name, values => response.Trials.TryRead(values)) ? OfRows(plan, data) : null;

        bool IsComplete(string column, Func<ReadOnlySeries, Array?> read) =>
            data.Find(column).ToArray() is [{ Values: { } values }] && read(values) is { } found && (found as string?[])?.Contains(null) != true;
    }

    /// <summary>Hashes the names of the columns, and then the key, the inputs, the successes and the trials of each row.</summary>
    private static string OfRows(AnalysisPlan plan, StudyData data)
    {
        var formula = plan.Description;
        var keys = Labels(data, plan.Sample!.KeyColumn);
        using var hash = new Writer();
        hash.Add(keys.Length);
        hash.Add(formula.Inputs.Count);
        hash.Add(plan.Sample.KeyColumn);
        var inputs = new List<Action<int>>();
        foreach (var input in formula.Inputs)
        {
            hash.Add(input.Name);
            if (input is PlanNumber)
            {
                if (Digits(data, input.Name) is { } digits)
                {
                    inputs.Add(row => hash.Add(digits[row]!));
                }
                else
                {
                    var numbers = Numbers(plan, data, input.Name);
                    inputs.Add(row => hash.Add(numbers[row]));
                }
            }
            else
            {
                var labels = Labels(data, input.Name);
                inputs.Add(row => hash.Add(labels[row]!));
            }
        }

        var (successes, trials) = Counts(plan, data);
        hash.Add(formula.Response.Successes.Name);
        hash.Add(formula.Response.Trials.Name);
        for (var row = 0; row < keys.Length; row++)
        {
            hash.Add(keys[row]!);
            foreach (var add in inputs)
            {
                add(row);
            }

            hash.Add(successes[row]);
            hash.Add(trials[row]);
        }

        return hash.Finish(RowRule);
    }

    /// <summary>Hashes the group, number, trials and successes of each row, sorted by group and then by number.</summary>
    /// <returns>The hash, or null if the plan has no grid. Without one, two rows can have the same group and number.</returns>
    private static string? OfObservedCells(AnalysisPlan plan, StudyData data)
    {
        if (plan.Sample is not { GroupColumn: { } groupColumn, ValueColumn: { } valueColumn })
        {
            return null;
        }

        var groups = Labels(data, groupColumn);
        var values = Numbers(plan, data, valueColumn);
        var (successes, trials) = Counts(plan, data);
        using var hash = new Writer();
        hash.Add(groups.Length);
        foreach (var row in Enumerable.Range(0, groups.Length).OrderBy(row => groups[row], StringComparer.Ordinal).ThenBy(row => values[row]))
        {
            hash.Add(groups[row]!);
            hash.Add(values[row]);
            hash.Add(trials[row]);
            hash.Add(successes[row]);
        }

        return hash.Finish(CellRule);
    }

    /// <summary>Whether text has the form of a hash of rows, or of observed cells.</summary>
    public static bool IsValid(string text, bool isRows) => IsValid(text, isRows ? RowRule : CellRule);

    /// <summary>Whether text is the name of a rule, a colon and a SHA-256 hash.</summary>
    public static bool IsValid(string text, string rule) =>
        text.Length == rule.Length + 1 + (2 * SHA256.HashSizeInBytes) && text.StartsWith(rule, StringComparison.Ordinal) &&
        text[rule.Length] == ':' && text.AsSpan(rule.Length + 1).IndexOfAnyExcept(s_digits) < 0;

    // The study passed its checks, so each column is there once, has the right type and has no missing value.
    private static double[] Numbers(AnalysisPlan plan, StudyData data, string column) =>
        ((PlanNumber)plan.Description.Find(column)!).TryRead(data.Find(column).Single().Values!)!;

    /// <summary>Gets the exact text of each whole number or decimal, or null for a type that a double holds exactly.</summary>
    private static string?[]? Digits(StudyData data, string column)
    {
        var series = data.Find(column).Single().Values!;
        if (series is not IReadOnlySeries<decimal> decimals)
        {
            return SavedKeyType.TryReadLabels(series);
        }

        var values = decimals.AsReadOnlySpan();
        var digits = new string[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            digits[i] = Text(values[i]);
        }

        return digits;

        // 1.0 and 1.00 are equal and have different text, and so do the two signs of zero.
        static string Text(decimal number)
        {
            var text = number == 0 ? "0" : number.ToString(CultureInfo.InvariantCulture);
            return text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
        }
    }

    /// <summary>Gets the text of each key in a column that passed its checks.</summary>
    public static string?[] Labels(StudyData data, string column) =>
        SavedKeyType.TryReadLabels(data.Find(column).Single().Values!)!;

    private static (int[] Successes, int[] Trials) Counts(AnalysisPlan plan, StudyData data)
    {
        var response = plan.Description.Response;
        return (Read(response.Successes), Read(response.Trials));

        int[] Read(CountColumn column) => column.TryRead(data.Find(column.Name).Single().Values!)!;
    }

    private sealed class Writer : IDisposable
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // Batch short fields and stream long keys without allocating a byte array for every row.
        private readonly byte[] _buffer = new byte[512];
        private int _used;

        public void Add(int value) => BinaryPrimitives.WriteInt32LittleEndian(Reserve(sizeof(int)), value);

        public void Add(double value) => BinaryPrimitives.WriteDoubleLittleEndian(Reserve(sizeof(double)), value + 0.0);

        public void Add(string text)
        {
            // An encoder would replace half of a surrogate pair, and two keys could then look the same.
            Add(text.Length);
            foreach (var character in text)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(Reserve(sizeof(char)), character);
            }
        }

        public string Finish(string rule)
        {
            Flush();
            return $"{rule}:{Convert.ToHexStringLower(_hash.GetHashAndReset())}";
        }

        private Span<byte> Reserve(int count)
        {
            if (_used + count > _buffer.Length)
            {
                Flush();
            }

            var bytes = _buffer.AsSpan(_used, count);
            _used += count;
            return bytes;
        }

        private void Flush()
        {
            _hash.AppendData(_buffer.AsSpan(0, _used));
            _used = 0;
        }

        public void Dispose() => _hash.Dispose();
    }
}
