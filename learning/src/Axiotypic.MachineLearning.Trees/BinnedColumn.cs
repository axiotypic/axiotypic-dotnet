// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.Trees;

// Codes 0 through 253 are ordered. Code 254 never participates in a numeric comparison. In a column of categories the codes are
// only names, and there are no cuts.
internal sealed class BinnedColumn
{
    internal const byte Missing = 254;
    private const int SampleLimit = 65_536;
    private const int Buckets = 4096;

    // A column is converted to doubles in blocks of this many rows. It is at least the size of a sample.
    private const int ColumnBlock = 1 << 20;

    // A pass over a long column checks for cancellation once in this many rows.
    internal const int CancellationBlock = 1 << 20;
    private readonly byte[]? _firstCut;
    private readonly double _scale;

    private BinnedColumn(int rows, double[] cuts)
    {
        Cuts = cuts;
        Codes = new byte[rows];
        if (cuts.Length >= 16 && rows >= Buckets)
        {
            _scale = Buckets / (cuts[^1] - cuts[0]);
            if (double.IsFinite(_scale) && _scale > 0)
            {
                // The bucket number is monotone, even when two cuts round to the same bucket.
                // Only cuts with the same bucket as a query need a numeric comparison.
                _firstCut = new byte[Buckets + 1];
                foreach (var cut in cuts)
                {
                    _firstCut[Bucket(cut) + 1]++;
                }

                for (var i = 1; i <= Buckets; i++)
                {
                    _firstCut[i] += _firstCut[i - 1];
                }
            }
        }
    }

    // Takes the categories of the training rows, or -1 for a missing one.
    internal BinnedColumn(ReadOnlySpan<int> rows, TrainingCategories categories, CancellationToken cancellationToken)
        : this(rows.Length, [])
    {
        Categories = categories;
        for (var row = 0; row < rows.Length; row++)
        {
            if (row % CancellationBlock == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            Codes[row] = rows[row] < 0 ? Missing : (byte)categories.GetBin(rows[row]);
        }
    }

    internal double[] Cuts { get; }
    internal byte[] Codes { get; }

    // The categories of the training rows, or null for a column of numbers.
    internal TrainingCategories? Categories { get; }

    private int Bucket(double value) => Math.Clamp((int)((value - Cuts[0]) * _scale), 0, Buckets - 1);

    // Without categories.
    internal static BinnedColumn[] Create(in ReadOnlyTensorSpan<double> features, ParallelOptions workers) =>
        Create(features, null, [], workers);

    // The features are checked, also the categories. The weights only decide which categories to keep if there are too many.
    internal static BinnedColumn[] Create(in ReadOnlyTensorSpan<double> features, CategoryColumns? categories,
        ReadOnlySpan<double> weights, ParallelOptions workers)
    {
        var rows = (int)features.Lengths[0];
        var width = (int)features.Lengths[1];
        var columns = new BinnedColumn[width];
        if (categories is { Columns.Count: > 0 } marked)
        {
            CreateCategories(features, marked, weights, columns, workers.CancellationToken);
            if (marked.Columns.Count == width)
            {
                return columns;
            }
        }

        // Reuse one block for the samples and the later row batches. Workers cannot capture a borrowed span.
        var blockRows = Math.Min(rows, Math.Max(1, (1 << 22) / width));
        var block = new double[blockRows * width];
        var sampleRows = Math.Min(rows, SampleLimit);
        var batch = Math.Min(width, block.Length / sampleRows);
        var counts = new int[batch];
        for (var first = 0; first < width;)
        {
            workers.CancellationToken.ThrowIfCancellationRequested();
            var size = Math.Min(batch, width - first);
            Array.Clear(counts);
            for (var i = 0; i < sampleRows; i++)
            {
                var row = (int)((long)i * rows / sampleRows);
                for (var j = 0; j < size; j++)
                {
                    var value = columns[first + j] is null ? features[row, first + j] : double.NaN;
                    if (!double.IsNaN(value))
                    {
                        block[(j * sampleRows) + counts[j]++] = value;
                    }
                }
            }

            if (rows > sampleRows)
            {
                // Systematic sampling can coincide with a pattern of missing rows.
                for (var j = 0; j < size; j++)
                {
                    if (counts[j] == 0 && columns[first + j] is null)
                    {
                        for (var row = 0; row < rows && counts[j] < sampleRows; row++)
                        {
                            var value = features[row, first + j];
                            if (!double.IsNaN(value))
                            {
                                block[(j * sampleRows) + counts[j]++] = value;
                            }
                        }
                    }
                }
            }

            if (workers.MaxDegreeOfParallelism > 1 && size * sampleRows >= 32_768)
            {
                Parallel.For(0, size, workers, MakeColumn);
            }
            else
            {
                for (var j = 0; j < size; j++)
                {
                    workers.CancellationToken.ThrowIfCancellationRequested();
                    MakeColumn(j);
                }
            }

            void MakeColumn(int j)
            {
                var sample = block.AsSpan(j * sampleRows, counts[j]);
                columns[first + j] ??= new BinnedColumn(rows, FindCuts(sample, rows > sampleRows));
            }

            first += size;
        }

        for (var start = 0; start < rows;)
        {
            workers.CancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(rows - start, blockRows);
            if (features.TryGetSpan([start, 0], length * width, out var dense))
            {
                dense.CopyTo(block);
            }
            else
            {
                for (var row = 0; row < length; row++)
                {
                    for (var column = 0; column < width; column++)
                    {
                        block[(row * width) + column] = features[start + row, column];
                    }
                }
            }

            Encode(columns, block, start, length, workers);
            start += length;
        }

        return columns;
    }

    // Gets the categories that a model needs to read new rows.
    internal static CategoryEncoder GetEncoder(BinnedColumn[] columns, int width) =>
        new(width, [.. columns.Select(column => column.Categories).OfType<TrainingCategories>()]);

    // Bins one column of numbers, which has at least one row. A matrix that holds the same values gives the same cuts and codes.
    internal static BinnedColumn CreateNumbers<T>(ReadOnlySpan<T> values, int column, ParallelOptions workers)
        where T : struct, INumberBase<T>
    {
        workers.CancellationToken.ThrowIfCancellationRequested();
        var rows = values.Length;
        var block = new double[Math.Min(rows, ColumnBlock)];
        var sampleRows = Math.Min(rows, SampleLimit);
        var count = 0;
        for (var i = 0; i < sampleRows; i++)
        {
            Keep(values, (int)((long)i * rows / sampleRows));
        }

        if (rows > sampleRows && count == 0)
        {
            // As for a matrix, systematic sampling can coincide with a pattern of missing rows.
            for (var row = 0; row < rows && count < sampleRows; row++)
            {
                if (row % CancellationBlock == 0)
                {
                    workers.CancellationToken.ThrowIfCancellationRequested();
                }

                Keep(values, row);
            }
        }

        workers.CancellationToken.ThrowIfCancellationRequested();
        var binned = new BinnedColumn(rows, FindCuts(block.AsSpan(0, count), rows > sampleRows));
        for (var start = 0; start < rows;)
        {
            workers.CancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(block.Length, rows - start);
            Convert(values.Slice(start, length), start, column, block);
            Encode([binned], block, start, length, workers);

            // A whole block more could pass the largest int after the last rows of a very long column.
            start += length;
        }

        return binned;

        void Keep(ReadOnlySpan<T> source, int row)
        {
            var value = ToDouble(source[row], row, column);
            if (!double.IsNaN(value))
            {
                block[count++] = value;
            }
        }
    }

    // Bins one column of whole numbers from 0, or -1 for a missing category. Every row counts once. The buffer has room for one
    // code per row, and the call overwrites it.
    internal static BinnedColumn CreateCategories<T>(ReadOnlySpan<T> values, int column, int[] codes,
        CancellationToken cancellationToken)
        where T : struct, IBinaryInteger<T>
    {
        for (var row = 0; row < values.Length; row++)
        {
            if (row % CancellationBlock == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var code = int.CreateSaturating(values[row]);
            if (code < -1 || T.CreateTruncating(code) != values[row])
            {
                throw InvalidCode(values[row], row);
            }

            codes[row] = code;
        }

        return new BinnedColumn(codes, TrainingCategories.Learn(column, codes, [], cancellationToken), cancellationToken);

        ArgumentException InvalidCode(T code, int row) => new(string.Create(CultureInfo.InvariantCulture,
            $"Column {column} has the category {code} at row {row}. A category is a whole number from 0 to "
            + $"{int.MaxValue}, or -1 if it is missing."), nameof(values));
    }

    // Finds which bins some rows use. A missing value uses the bin for missing values.
    internal bool[] FindBins(ReadOnlySpan<int> rows)
    {
        var found = new bool[Missing + 1];
        foreach (var row in rows)
        {
            found[Codes[row]] = true;
        }

        return found;
    }

    private static double ToDouble<T>(T value, int row, int column) where T : struct, INumberBase<T> =>
        NumericInput.ToDouble(value, "values", row, column, acceptsMissingFeatures: true);

    private static void Convert<T>(ReadOnlySpan<T> values, int start, int column, double[] destination)
        where T : struct, INumberBase<T>
    {
        // These types convert in bulk. Only a float can become infinite or NaN, and it then was before.
        if (typeof(T) == typeof(double) || typeof(T) == typeof(float) || typeof(T) == typeof(int) || typeof(T) == typeof(short)
            || typeof(T) == typeof(ushort) || typeof(T) == typeof(byte) || typeof(T) == typeof(sbyte))
        {
            var block = destination.AsSpan(0, values.Length);
            PinnedPrimitives.ConvertChecked(values, block);
            if (!TensorPrimitives.IsInfinityAny<double>(block))
            {
                return;
            }
        }

        // Converts the other types, and names a value that is not valid.
        for (var i = 0; i < values.Length; i++)
        {
            destination[i] = ToDouble(values[i], start + i, column);
        }
    }

    // Reads one column at a time.
    private static void CreateCategories(in ReadOnlyTensorSpan<double> features, CategoryColumns categories,
        ReadOnlySpan<double> weights, BinnedColumn[] columns, CancellationToken cancellationToken)
    {
        var rows = (int)features.Lengths[0];
        var scratch = new double[rows];
        var codes = new int[rows];
        foreach (var column in categories.Columns)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = DenseData.ReadColumn(features, column, scratch);
            for (var row = 0; row < codes.Length; row++)
            {
                codes[row] = double.IsNaN(values[row]) ? -1 : (int)values[row];
            }

            cancellationToken.ThrowIfCancellationRequested();
            columns[column] = new BinnedColumn(codes, TrainingCategories.Learn(column, codes, weights, cancellationToken),
                cancellationToken);
        }
    }

    private static double[] FindCuts(Span<double> sample, bool sampled)
    {
        if (sample.IsEmpty)
        {
            return [];
        }

        sample.Sort();
        var cuts = new List<double>(Math.Min(Missing - 1, sample.Length + 1));
        // Keep separate bins for values beyond either end of a sample, even if the sample was constant.
        if (sampled && sample[0] > double.MinValue)
        {
            cuts.Add(Math.BitDecrement(sample[0]));
        }

        var bins = sampled ? Missing - 2 : Missing;
        // If the values fit, keep every distinct value, even one rare level of a binary feature.
        var distinct = 1;
        for (var i = 1; i < sample.Length && distinct <= bins; i++)
        {
            if (sample[i - 1] != sample[i])
            {
                distinct++;
            }
        }

        var next = 1;
        for (var i = 1; i < sample.Length; i++)
        {
            if (sample[i - 1] == sample[i] || (distinct > bins && (long)i * bins < (long)next * sample.Length))
            {
                continue;
            }

            var low = sample[i - 1];
            var high = sample[i];
            var middle = (low * 0.5) + (high * 0.5);
            // Adjacent doubles may have no representable midpoint. The comparison is inclusive.
            cuts.Add(middle >= low && middle < high ? middle : low);
            next = (int)((long)i * bins / sample.Length) + 1;
        }

        if (sampled && sample[^1] < double.MaxValue)
        {
            cuts.Add(sample[^1]);
        }

        return [.. cuts];
    }

    private static void Encode(BinnedColumn[] columns, double[] block, int start, int length, ParallelOptions workers)
    {
        var width = columns.Length;
        // Give each worker a small range of contiguous rows. Read all its columns before moving on
        // so neighboring values use the same cache lines, even for a wide matrix.
        var chunk = Math.Max(1, 32_768 / width);
        var chunks = ((length - 1) / chunk) + 1;
        if (workers.MaxDegreeOfParallelism == 1 || chunks == 1)
        {
            for (var i = 0; i < chunks; i++)
            {
                workers.CancellationToken.ThrowIfCancellationRequested();
                EncodeRows(i);
            }
        }
        else
        {
            Parallel.For(0, chunks, workers, EncodeRows);
        }

        void EncodeRows(int chunkIndex)
        {
            var begin = chunkIndex * chunk;
            var end = Math.Min(length, begin + chunk);
            for (var column = 0; column < width; column++)
            {
                if (columns[column].Categories is null)
                {
                    columns[column].EncodeColumn(block, start, width, column, begin, end);
                }
            }
        }
    }

    private void EncodeColumn(double[] block, int start, int width, int column, int begin, int end)
    {
        var cuts = Cuts;
        var codes = Codes;
        for (var i = begin; i < end; i++)
        {
            var value = block[(i * width) + column];
            if (double.IsNaN(value))
            {
                codes[start + i] = Missing;
                continue;
            }

            var low = 0;
            var high = cuts.Length;
            if (_firstCut is { } first)
            {
                var bucket = Bucket(value);
                low = first[bucket];
                high = first[bucket + 1];
            }

            while (low < high)
            {
                var mid = (low + high) / 2;
                if (value > cuts[mid])
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            codes[start + i] = (byte)low;
        }
    }
}
