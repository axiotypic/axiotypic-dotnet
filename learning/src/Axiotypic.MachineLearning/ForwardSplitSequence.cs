// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>A single sequence of tests on later time points. Create one with <see cref="Splits.Forward{T}"/>.</summary>
/// <typeparam name="T">The type of the source times.</typeparam>
/// <remarks>The seed affects fitting only. Use the same index for the window and its rows in a draw.</remarks>
public sealed class ForwardSplitSequence<T> : SplitSequence where T : notnull, IComparable<T>
{
    private readonly ForwardRows _rows;

    internal ForwardSplitSequence(IReadOnlyList<T> times, int initialTrainingSize, int testSize, int step, int gap,
        bool growing) : this(new ForwardRows(times, initialTrainingSize, testSize, step, gap, growing))
    {
    }

    private ForwardSplitSequence(ForwardRows rows) : base(rows, rows.RowCount, 1) => _rows = rows;

    /// <summary>Returns the first and last observed times on each side of a zero-based split.</summary>
    /// <param name="split">Zero-based position of the test window in time order.</param>
    /// <exception cref="ArgumentOutOfRangeException">The split is outside this sequence.</exception>
    public ForwardWindow<T> Window(int split)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(split);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(split, SplitsPerRepetition);
        return _rows.Window(split);
    }

    private sealed class ForwardRows : GeneratedRows, IForwardRows
    {
        private readonly List<T> _times = [];
        private readonly List<int> _starts = [];
        private readonly int _initialTrainingSize;
        private readonly int _testSize;
        private readonly int _step;
        private readonly int _gap;
        private readonly bool _growing;

        internal ForwardRows(IReadOnlyList<T> times, int initialTrainingSize, int testSize, int step, int gap,
            bool growing)
        {
            _initialTrainingSize = initialTrainingSize;
            _testSize = testSize;
            _step = step;
            _gap = gap;
            _growing = growing;
            var row = 0;
            foreach (var time in times)
            {
                if (time is null || time is double d && !double.IsFinite(d)
                    || time is float f && !float.IsFinite(f) || time is Half h && !Half.IsFinite(h))
                {
                    throw new ArgumentException($"Supply a finite time at row {row}.", nameof(times));
                }

                var order = row == 0 ? 1 : time.CompareTo(_times[^1]);
                if (order < 0)
                {
                    throw new ArgumentException($"The time at row {row} precedes the previous time.", nameof(times));
                }

                if (order > 0)
                {
                    _times.Add(time);
                    _starts.Add(row);
                }

                row++;
            }

            // The extra offset lets a test ending at the last time use the same half-open range as any other.
            RowCount = row;
            _starts.Add(row);
            var required = (long)initialTrainingSize + gap + testSize;
            if (_times.Count < required)
            {
                throw new ArgumentException($"One complete test needs {required} distinct times, but the rows have "
                    + $"{_times.Count}.", nameof(times));
            }

            Count = 1 + (_times.Count - (int)required) / step;
        }

        internal int RowCount { get; }
        public override int Count { get; }

        internal override long TestCount
        {
            get
            {
                long total = 0;
                for (var i = 0; i < Count; i++)
                {
                    var bounds = Bounds(i);
                    total += _starts[bounds.TestEnd] - _starts[bounds.TestStart];
                }

                return total;
            }
        }

        public (int Start, int End) TrainingRange(int index)
        {
            var b = Bounds(index);
            return (_starts[b.TrainingStart], _starts[b.TrainingEnd]);
        }

        public override RowSplit this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                var b = Bounds(index);
                return new RowSplit(RowCount, _starts, b.TrainingStart, b.TrainingEnd, b.TestStart, b.TestEnd);
            }
        }

        internal ForwardWindow<T> Window(int split)
        {
            var b = Bounds(split);
            return new ForwardWindow<T>(_times[b.TrainingStart], _times[b.TrainingEnd - 1],
                _times[b.TestStart], _times[b.TestEnd - 1]);
        }

        // Count limits the last test end to the number of distinct times, even for a very large step.
        private (int TrainingStart, int TrainingEnd, int TestStart, int TestEnd) Bounds(int index)
        {
            var offset = index * _step;
            var end = _initialTrainingSize + offset;
            var test = end + _gap;
            return (_growing ? 0 : offset, end, test, test + _testSize);
        }
    }
}

// Source row ranges have exclusive ends. Neither boundary moves backward between splits.
internal interface IForwardRows
{
    (int Start, int End) TrainingRange(int index);
}
