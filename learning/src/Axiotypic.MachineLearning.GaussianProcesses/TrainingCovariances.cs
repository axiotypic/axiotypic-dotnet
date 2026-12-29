// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// Refinement can need more than a thousand bits of precision. Cache the expensive kernel values
// between training rows for later queries, including concurrent calls. TrainingSystem adds the
// observation noise separately when it uses a diagonal entry.
internal sealed class TrainingCovariances(Kernel kernel, double[] training, int order, int featureCount)
{
    // Holds every pair of about 750 rows for one squared exponential, which takes
    // some 225 bytes a pair. Pairs that do not fit are evaluated on every pass.
    internal const long DefaultByteLimit = 64L << 20;

    private readonly Lock _gate = new();
    private Table? _table;
    private long _evaluations;

    // Tests lower the limit to reach it with a small fit.
    internal long ByteLimit { get; set; } = DefaultByteLimit;

    // How often a training pair has been evaluated, for tests.
    internal long Evaluations => Interlocked.Read(ref _evaluations);

    // Tests can interrupt a cache miss at a known pair, independently of thread scheduling.
    internal Action<long>? Evaluating { get; set; }

    // The kernel depends on the weight power only through its working precision.
    // Every entry in a table has the same one, so a refinement that keeps its table
    // never combines two roundings of the same covariance. A query that needs more
    // precision replaces the table for the queries after it.
    internal Table AtLeast(int weightPower)
    {
        lock (_gate)
        {
            if (_table is null || _table.WeightPower < weightPower)
            {
                // The power grows with the query. Round it up so that similar queries share a table.
                _table = new Table(this, (weightPower + 63) & ~63);
            }

            return _table;
        }
    }

    internal sealed class Table
    {
        private const int SlotBytes = 8;

        // The object and the header of its digit array.
        private const int EntryBytes = 64;

        private readonly TrainingCovariances _owner;
        private readonly Entry?[] _entries;
        private long _bytes;

        internal Table(TrainingCovariances owner, int weightPower)
        {
            _owner = owner;
            WeightPower = weightPower;
            _entries = new Entry?[Math.Min(Index(owner.Order, 0), owner.ByteLimit / (SlotBytes + EntryBytes))];
            _bytes = SlotBytes * _entries.LongLength;
        }

        internal int WeightPower { get; }

        // The covariance of two training rows in factor order, with column ≤ row.
        internal ExactProductSum Get(int row, int column)
        {
            var index = Index(row, column);
            if (index < _entries.Length && Volatile.Read(ref _entries[index]) is { } entry)
            {
                return entry.Value;
            }

            var value = _owner.Evaluate(row, column, WeightPower);
            if (index < _entries.Length)
            {
                Keep(ref _entries[index], value);
            }

            return value;
        }

        // Two threads can evaluate the same pair. Both get the same value, and one is kept.
        private void Keep(ref Entry? slot, in ExactProductSum value)
        {
            // Arrays occupy a multiple of eight bytes.
            var size = EntryBytes + ((value.ByteCount + 7) & ~7);
            if (Interlocked.Add(ref _bytes, size) > _owner.ByteLimit
                || Interlocked.CompareExchange(ref slot, new Entry(value), null) is not null)
            {
                _ = Interlocked.Add(ref _bytes, -size);
            }
        }

        private static long Index(int row, int column) => (long)row * (row + 1) / 2 + column;
    }

    private int Order => order;

    private ExactProductSum Evaluate(int row, int column, int weightPower)
    {
        var evaluation = Interlocked.Increment(ref _evaluations);
        Evaluating?.Invoke(evaluation);
        var rows = new ReadOnlyTensorSpan<double>(training, [order, featureCount]);
        return kernel.ExactCovariance(rows, row, rows, column, weightPower);
    }

    // The sum is too large to copy atomically, so publish it behind a reference.
    private sealed class Entry(ExactProductSum value)
    {
        internal ExactProductSum Value { get; } = value;
    }
}
