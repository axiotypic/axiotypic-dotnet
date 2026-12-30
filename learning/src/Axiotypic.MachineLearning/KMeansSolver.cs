// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// Lloyd's algorithm from k-means++ starts. S. P. Lloyd (1982), https://doi.org/10.1109/TIT.1982.1056489, and D. Arthur
// and S. Vassilvitskii (2007), "k-means++: The Advantages of Careful Seeding",
// https://theory.stanford.edu/~sergei/papers/kMeansPP-soda.pdf.
//
// The rows, the clusters and the columns alone decide how the work is divided and in which order the parts are added.
// The number of workers therefore cannot change a result.
internal sealed class KMeansSolver
{
    // The squared differences to add in one piece of work, about a millisecond on one core.
    private const long ChunkTerms = 1_048_576;

    // The most parts of the sums behind the centers. Each part holds two values per cluster and column.
    private const int MostParts = 32;
    private const int FewestPartRows = 4096;

    private readonly Tensor<double> _rows;
    private readonly ParallelOptions _workers;
    private readonly int _count;
    private readonly int _columns;
    private readonly int _clusters;
    private readonly double[] _centers;
    private readonly int[] _labels;
    private readonly double[] _squares;
    private readonly int[] _sizes;
    private readonly int[] _firstRows;
    private readonly int _chunkRows;
    private readonly double[] _chunkSums;
    private readonly int _partRows;
    private readonly double[] _partSums;
    private readonly double[] _partMagnitudes;

    // The rows are finite and adjacent in memory, and there are at least as many as clusters.
    private KMeansSolver(Tensor<double> rows, int clusters, FitOptions options, CancellationToken cancellationToken)
    {
        _rows = rows;
        _workers = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };
        _count = (int)rows.Lengths[0];
        _columns = (int)rows.Lengths[1];
        _clusters = clusters;
        _centers = new double[checked(clusters * _columns)];
        _labels = new int[_count];
        _squares = new double[_count];
        _sizes = new int[clusters];
        _firstRows = new int[clusters];

        long block = ClosestCenters.BlockRows(_columns);
        _chunkRows = (int)Math.Min(_count, block * Math.Max(1, ChunkTerms / (block * clusters * _columns)));
        _chunkSums = new double[Pieces(_chunkRows)];

        // Several rows per cluster in each part keep the parts smaller than the rows.
        var parts = Math.Clamp(_count / Math.Max(FewestPartRows, 4L * clusters), 1, MostParts);
        _partRows = (int)((_count + parts - 1) / parts);
        _partSums = new double[Pieces(_partRows) * _centers.Length];
        _partMagnitudes = new double[_partSums.Length];
    }

    internal static KMeansModel Fit(Tensor<double> rows, KMeansClusterer plan, double[]? initialCenters,
        FitOptions options, CancellationToken cancellationToken)
    {
        var solver = new KMeansSolver(rows, plan.ClusterCount, options, cancellationToken);
        KMeansModel? best = null;
        for (var start = 0; start < plan.Starts; start++)
        {
            if (initialCenters is null)
            {
                solver.ChooseCenters(PhiloxStreams.Create(options.Seed!.Value, RandomStreamOperation.LearningClusterStart,
                    job: start));
            }
            else
            {
                initialCenters.CopyTo(solver._centers);
            }

            // The first of several equally good starts wins.
            if (solver.Improve(plan, out var sum, out var iterations) && (best is null || sum < best.SumOfSquaredDistances))
            {
                best = new KMeansModel([.. solver._centers], solver._columns, sum, iterations);
            }
        }

        return best ?? throw new InvalidOperationException(
            $"No start settled within {plan.MaxIterations} iterations. Allow more iterations or a larger tolerance.");
    }

    // The rows are adjacent in one array, so their values fit in a span.
    private ReadOnlySpan<double> Values => _rows.AsReadOnlyTensorSpan().GetSpan([0, 0], _count * _columns);

    private ReadOnlySpan<double> Row(int row) => Values.Slice(row * _columns, _columns);

    private Span<double> Center(int cluster) => _centers.AsSpan(cluster * _columns, _columns);

    // Takes the first center uniformly from the rows, and each later one with a probability in proportion to the squared
    // distance from a row to its closest center so far.
    private void ChooseCenters(Philox random)
    {
        Array.Clear(_labels);
        Array.Fill(_squares, double.PositiveInfinity);
        PlaceCenter(0, random.NextInt32(_count));
        for (var cluster = 1; cluster < _clusters; cluster++)
        {
            var sum = SumChunks();
            if (sum == 0)
            {
                throw TooFewDistinctRows();
            }

            PlaceCenter(cluster, Draw(random.NextDouble() * sum));
        }
    }

    // Finds the row at which the running sum of the squared distances passes the target. If rounding keeps the sum below
    // the target, it takes a row near the end. It never takes a row that already has a center on it.
    private int Draw(double target)
    {
        double sum = 0;
        var chosen = 0;
        for (var chunk = 0; chunk < _chunkSums.Length && sum <= target; chunk++)
        {
            if (_chunkSums[chunk] > 0)
            {
                chosen = chunk;
                sum += _chunkSums[chunk];
            }
        }

        sum -= _chunkSums[chosen];
        var (start, length) = Piece(chosen, _chunkRows);
        var result = start;
        for (var row = start; row < start + length && sum <= target; row++)
        {
            if (_squares[row] > 0)
            {
                result = row;
                sum += _squares[row];
            }
        }

        return result;
    }

    // Puts a center on a row, and moves the rows that are now closer to it than to their own center. If both are equally
    // close, the lower number wins.
    private void PlaceCenter(int cluster, int row)
    {
        Row(row).CopyTo(Center(cluster));
        ForEach(_chunkSums.Length, chunk =>
        {
            var (start, length) = Piece(chunk, _chunkRows);
            var squares = _squares.AsSpan(start, length);
            ClosestCenters.Lower(View(start, length), new ReadOnlyTensorSpan<double>(Center(cluster), [1, _columns]), cluster,
                _labels.AsSpan(start, length), squares, _workers.CancellationToken);
            _chunkSums[chunk] = Sum(squares);
        });
    }

    // Alternates between assigning the rows and averaging them. Returns false if the last iteration still changed the
    // clusters by more than the plan tolerates. The sum always belongs to the current centers.
    private bool Improve(KMeansClusterer plan, out double sum, out int iterations)
    {
        Array.Fill(_labels, -1);
        var previous = double.PositiveInfinity;
        for (iterations = 1; ; iterations++)
        {
            var changed = AssignRows();
            CountRows();
            var moved = FillEmptyClusters();
            sum = SumChunks();

            // Without a tolerance, rounding could otherwise alternate between two equally good assignments.
            if (!moved && (!changed || sum >= previous * (1 - plan.Tolerance)))
            {
                return true;
            }

            if (iterations == plan.MaxIterations)
            {
                return false;
            }

            previous = moved ? double.PositiveInfinity : sum;
            AverageRows();
        }
    }

    // Returns whether any row has a new cluster.
    private bool AssignRows()
    {
        var changed = 0;
        ForEach(_chunkSums.Length, chunk =>
        {
            var (start, length) = Piece(chunk, _chunkRows);
            var labels = _labels.AsSpan(start, length);
            var squares = _squares.AsSpan(start, length);
            using var buffer = new PooledBuffer<int>(length);
            var found = buffer.Values;
            ClosestCenters.Find(View(start, length), new ReadOnlyTensorSpan<double>(_centers, [_clusters, _columns]),
                found, squares, _workers.CancellationToken);
            if (!found.SequenceEqual(labels))
            {
                found.CopyTo(labels);
                Volatile.Write(ref changed, 1);
            }

            _chunkSums[chunk] = Sum(squares);
        });
        return changed != 0;
    }

    private void CountRows()
    {
        Array.Clear(_sizes);
        for (var row = 0; row < _labels.Length; row++)
        {
            if (_sizes[_labels[row]]++ == 0)
            {
                _firstRows[_labels[row]] = row;
            }
        }
    }

    // Moves the center of an empty cluster to the row farthest from its own center, until every cluster has a row. A row
    // with a center on it stays there, so each cluster moves at most once.
    private bool FillEmptyClusters()
    {
        var moved = false;
        for (int cluster; (cluster = Array.IndexOf(_sizes, 0)) >= 0; moved = true)
        {
            var farthest = 0;
            for (var row = 1; row < _squares.Length; row++)
            {
                if (_squares[row] > _squares[farthest])
                {
                    farthest = row;
                }
            }

            if (_squares[farthest] == 0)
            {
                throw TooFewDistinctRows();
            }

            PlaceCenter(cluster, farthest);
            CountRows();
        }

        return moved;
    }

    // Moves each center to the mean of its rows. The sums hold differences from the first row of the cluster. They keep
    // small differences between large values, and equal clusters get the same bits whatever their earlier centers were.
    private void AverageRows()
    {
        Array.Clear(_partSums);
        Array.Clear(_partMagnitudes);
        ForEach(_partSums.Length / _centers.Length, part =>
        {
            var (start, length) = Piece(part, _partRows);
            var sums = _partSums.AsSpan(part * _centers.Length, _centers.Length);
            var magnitudes = _partMagnitudes.AsSpan(part * _centers.Length, _centers.Length);
            var values = Values;
            for (var row = start; row < start + length; row++)
            {
                var first = _labels[row] * _columns;
                AddDifference(values.Slice(row * _columns, _columns),
                    values.Slice(_firstRows[_labels[row]] * _columns, _columns), sums.Slice(first, _columns),
                    magnitudes.Slice(first, _columns));
            }
        });

        var totals = AddParts(_partSums);
        var spreads = AddParts(_partMagnitudes);
        for (var cluster = 0; cluster < _clusters; cluster++)
        {
            var center = Center(cluster);
            var origin = Row(_firstRows[cluster]);
            var total = totals.Slice(cluster * _columns, _columns);
            var spread = spreads.Slice(cluster * _columns, _columns);
            for (var column = 0; column < center.Length; column++)
            {
                center[column] = origin[column] + total[column] / _sizes[cluster];

                // If the mean is tiny next to the differences, large terms canceled, and what remains can be their
                // rounding errors. This limit keeps about half of the digits, as TrainingMean does.
                if (Math.Abs(center[column]) < Math.ScaleB(spread[column] / _sizes[cluster], -26))
                {
                    center[column] = MeanOfColumn(cluster, column);
                }
            }
        }
    }

    // Starts from the original values, because a difference from the first row rounds too.
    private double MeanOfColumn(int cluster, int column)
    {
        _workers.CancellationToken.ThrowIfCancellationRequested();
        using var buffer = new PooledBuffer<double>(_sizes[cluster]);
        var members = buffer.Values;
        var values = Values;
        for (int row = _firstRows[cluster], next = 0; next < members.Length; row++)
        {
            if (_labels[row] == cluster)
            {
                members[next++] = values[(row * _columns) + column];
            }
        }

        return TrainingMean.Compute(members, members).Mean;
    }

    // Adds the later parts to the first, and returns it.
    private Span<double> AddParts(double[] parts)
    {
        var totals = parts.AsSpan(0, _centers.Length);
        for (var start = _centers.Length; start < parts.Length; start += _centers.Length)
        {
            PinnedPrimitives.Add<double>(totals, parts.AsSpan(start, _centers.Length), totals);
        }

        return totals;
    }

    private static void AddDifference(ReadOnlySpan<double> row, ReadOnlySpan<double> origin, Span<double> sum,
        Span<double> magnitude)
    {
        var column = 0;
        for (; column <= sum.Length - Vector<double>.Count; column += Vector<double>.Count)
        {
            var difference = new Vector<double>(row[column..]) - new Vector<double>(origin[column..]);
            (new Vector<double>(sum[column..]) + difference).CopyTo(sum[column..]);
            (new Vector<double>(magnitude[column..]) + Vector.Abs(difference)).CopyTo(magnitude[column..]);
        }

        for (; column < sum.Length; column++)
        {
            var difference = row[column] - origin[column];
            sum[column] += difference;
            magnitude[column] += Math.Abs(difference);
        }
    }

    // Adds in row order. A vectorized sum would depend on the length of the processor's vectors.
    private static double Sum(ReadOnlySpan<double> squares)
    {
        double sum = 0;
        foreach (var square in squares)
        {
            sum += square;
        }

        return sum;
    }

    private double SumChunks()
    {
        var sum = Sum(_chunkSums);
        return double.IsFinite(sum) ? sum : throw new OverflowException(
            "The sum of squared distances is outside the finite double range. Scale the features.");
    }

    private Exception TooFewDistinctRows()
    {
        // Every squared distance is zero. Two rows can still differ by too little for a double to hold the square.
        for (var row = 0; row < _count; row++)
        {
            if (!Row(row).SequenceEqual(Center(_labels[row])))
            {
                return new OverflowException("The rows differ by too little to square the differences. Scale the features.");
            }
        }

        return new ArgumentException($"The features need at least {_clusters} different rows, one for each cluster.", "features");
    }

    private int Pieces(int size) => ((_count - 1) / size) + 1;

    private (int Start, int Length) Piece(int index, int size) => (index * size, Math.Min(size, _count - (index * size)));

    private ReadOnlyTensorSpan<double> View(int start, int length) =>
        new(Values.Slice(start * _columns, length * _columns), [length, _columns]);

    private void ForEach(int pieces, Action<int> action)
    {
        if (pieces > 1 && _workers.MaxDegreeOfParallelism > 1)
        {
            _ = Parallel.For(0, pieces, _workers, action);
            return;
        }

        for (var piece = 0; piece < pieces; piece++)
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            action(piece);
        }
    }
}
