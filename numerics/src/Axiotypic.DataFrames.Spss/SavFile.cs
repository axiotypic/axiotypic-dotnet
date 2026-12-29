// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

internal static class SavFile
{
    internal static SpssDataset Read(ReadOnlyMemory<byte> data, SpssOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var input = new SavBytes(data);
        var dictionary = new SavDictionary(input, options);
        var rows = new SavRows(input, dictionary, options);
        var columns = new SavCells[dictionary.Columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            columns[i] = SavCells.Create(dictionary.Columns[i], i, rows.Count, input, dictionary, options);
        }

        for (int row = 0; row < rows.Count; row++)
        {
            if (row % 1024 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var bytes = rows.Next();
            foreach (var column in columns)
            {
                column.Set(row, bytes);
            }
        }

        var frame = ReadOnlyDataFrame.Create([.. columns.SelectMany(column => column.ToSeries())]);
        return new(frame, dictionary.Label, dictionary.WeightColumn, [.. dictionary.Columns.Select(column => column.Variable)]);
    }
}
