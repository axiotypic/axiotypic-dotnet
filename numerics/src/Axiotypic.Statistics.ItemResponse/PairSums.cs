// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The sums over the people for each pair of items.</summary>
internal sealed class PairSums
{
    // Work on about this many answers at a time, so that their tables fit in the cache of a thread. A thread adds the pairs
    // of one first item, in the order of the people. So the sums do not depend on the number of threads.
    private const int BatchAnswers = 500;

    // With fewer people at a time, a thread spends much of a long test starting and waiting.
    private const int FewestInBatch = 8;

    private readonly FittedAnswers _answers;
    private readonly double[][] _sums;

    // Some rows again for the people with many answers alone, or null if everyone has many.
    private readonly double[][]? _long;

    private PairSums(FittedAnswers answers, bool hasShort)
    {
        _answers = answers;
        var items = answers.Data.ItemCount;
        _sums = MakeRows(PairKernel.Rows);
        _long = hasShort ? MakeRows(PairKernel.CrossRows) : null;
        Own = new double[items * PairTable.OwnRows];

        double[][] MakeRows(int rows) => [.. Enumerable.Range(0, items).Select(item => new double[checked(rows * (items - item - 1))])];
    }

    /// <summary>For each item, the information about its intercept, both of its values and its slope, given all other answers.</summary>
    internal double[] Own { get; }

    /// <summary>Gets a sum for the item <paramref name="first"/> and one after it.</summary>
    internal double Get(int row, int first, int second) => _sums[first][GetPlace(row, first, second)];

    /// <summary>Gets one of the first rows for the people with many answers.</summary>
    internal double GetLong(int row, int first, int second) =>
        _long is null ? Get(row, first, second) : _long[first][GetPlace(row, first, second)];

    /// <summary>Whether a person with many answers answered both items.</summary>
    internal bool HasLong(int first, int second) => GetLong(0, first, second) > 0;

    internal static PairSums Create(FittedAnswers answers, int workers, CancellationToken cancellationToken)
    {
        var data = answers.Data;
        var mostAnswers = 0;
        var hasShort = false;
        for (var person = 0; person < data.PersonCount; person++)
        {
            mostAnswers = Math.Max(mostAnswers, data.PersonStarts[person + 1] - data.PersonStarts[person]);
            hasShort |= JointInformation.IsShort(data, person);
        }

        var sums = new PairSums(answers, hasShort);
        var batch = Math.Min(Math.Max(BatchAnswers / mostAnswers, FewestInBatch), data.PersonCount);
        PairTable[] tables = [.. Enumerable.Range(0, batch).Select(_ => new PairTable(answers))];
        for (var start = 0; start < data.PersonCount; start += batch)
        {
            var from = start;
            var count = Math.Min(batch, data.PersonCount - start);
            ReplicateLoop.Run(count, workers, () => tables, (i, all) => all[i].Fill(from + i), finish: null, progress: null,
                cancellationToken);
            ReplicateLoop.Run(data.ItemCount, workers, () => new PairKernel(mostAnswers),
                (item, kernel) => sums.Add(item, tables.AsSpan(0, count), kernel), finish: null, progress: null, cancellationToken);
        }

        return sums;
    }

    private void Add(int item, ReadOnlySpan<PairTable> tables, PairKernel kernel)
    {
        var data = _answers.Data;
        foreach (var table in tables)
        {
            var items = data.PersonItems.AsSpan(data.PersonStarts[table.Person], table.Count);
            var place = items.BinarySearch(item);
            if (place >= 0)
            {
                Add(items, place, table, kernel);
            }
        }
    }

    private void Add(ReadOnlySpan<int> items, int place, PairTable table, PairKernel kernel)
    {
        var item = items[place];
        for (var row = 0; row < PairTable.OwnRows; row++)
        {
            Own[item * PairTable.OwnRows + row] += table.GetOwn(row)[place];
        }

        if (place == table.Count - 1)
        {
            return;
        }

        kernel.Run(table, place);
        AddRows(_sums[item], PairKernel.Rows, items, place, kernel);
        if (_long is not null && !table.IsShort)
        {
            AddRows(_long[item], PairKernel.CrossRows, items, place, kernel);
        }
    }

    private void AddRows(double[] sums, int rows, ReadOnlySpan<int> items, int place, PairKernel kernel)
    {
        var item = items[place];
        var stride = _answers.Data.ItemCount - item - 1;
        var after = items[(place + 1)..];
        var isRun = after[^1] - after[0] == after.Length - 1;
        for (var row = 0; row < rows; row++)
        {
            var values = kernel.GetRow(row).Slice(place + 1, after.Length);
            var target = sums.AsSpan(row * stride, stride);
            if (isRun)
            {
                var part = target.Slice(after[0] - item - 1, after.Length);
                PinnedPrimitives.Add(part, values, part);
                continue;
            }

            for (var i = 0; i < after.Length; i++)
            {
                target[after[i] - item - 1] += values[i];
            }
        }
    }

    private int GetPlace(int row, int first, int second) => row * (_answers.Data.ItemCount - first - 1) + second - first - 1;
}
