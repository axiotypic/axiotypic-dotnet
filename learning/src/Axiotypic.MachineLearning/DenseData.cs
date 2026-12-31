// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

internal static class DenseData
{
    // Contiguous rows, including those with padding between rows, need no scratch.
    // For strided rows the caller reuses one buffer local to the batch.
    internal static ReadOnlySpan<double> ReadRow(in ReadOnlyTensorSpan<double> features, int row, ref double[]? buffer)
    {
        if (TryGetContiguousRow(features, row, out var values))
        {
            return values;
        }

        buffer ??= new double[checked((int)features.Lengths[1])];
        return ReadRow(features, row, buffer);
    }

    // Copies only a strided row. Otherwise returns the row itself.
    internal static ReadOnlySpan<double> ReadRow(in ReadOnlyTensorSpan<double> features, int row, Span<double> scratch) =>
        TensorViews.ReadLane(features, [row, 0], 1, scratch);

    internal static void CopyRow(in ReadOnlyTensorSpan<double> features, int row, Span<double> destination) =>
        ReadRow(features, row, destination).CopyTo(destination);

    internal static double[] CopyRows(in ReadOnlyTensorSpan<double> features, int[] rows,
        CancellationToken cancellationToken = default)
    {
        var columns = checked((int)features.Lengths[1]);
        var values = new double[checked(rows.Length * columns)];
        for (var i = 0; i < rows.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyRow(features, rows[i], values.AsSpan(i * columns, columns));
        }

        return values;
    }

    // Copies only a strided column. Otherwise returns the column itself.
    internal static ReadOnlySpan<double> ReadColumn(in ReadOnlyTensorSpan<double> features, int column,
        Span<double> scratch) => TensorViews.ReadLane(features, [0, column], 0, scratch);

    private static bool TryGetContiguousRow(in ReadOnlyTensorSpan<double> features, int row,
        out ReadOnlySpan<double> values)
    {
        var width = checked((int)features.Lengths[1]);
        values = default;
        return (width == 1 || features.Strides[1] == 1) && features.TryGetSpan([row, 0], width, out values);
    }

    // Every value of a nonempty matrix in row order, if no padding or stride separates them.
    internal static bool TryGetValues<T>(in ReadOnlyTensorSpan<T> features, out ReadOnlySpan<T> values)
    {
        values = default;
        return features.FlattenedLength is > 0 and <= int.MaxValue
            && features.TryGetSpan([0, 0], (int)features.FlattenedLength, out values);
    }

    // Converts a dense matrix of floats or integers in bulk. Returns false if the caller has to convert each value
    // itself, either to support another type or layout or to name a value that is not finite.
    internal static bool TryConvert<T>(in ReadOnlyTensorSpan<T> features, Span<double> destination,
        CancellationToken cancellationToken = default) where T : struct, INumberBase<T>
    {
        // Every finite value of these types converts to a finite double, and none stands for a missing value.
        var isSupported = typeof(T) == typeof(float) || typeof(T) == typeof(Half)
            || typeof(T) == typeof(int) || typeof(T) == typeof(uint) || typeof(T) == typeof(long) || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(short) || typeof(T) == typeof(ushort) || typeof(T) == typeof(byte) || typeof(T) == typeof(sbyte);
        if (!isSupported || !TryGetValues(features, out var values))
        {
            return false;
        }

        // A block of this length stays in the cache until its values are checked.
        const int BlockLength = 4096;
        for (var start = 0; start < values.Length; start += BlockLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(BlockLength, values.Length - start);
            var block = destination.Slice(start, length);
            PinnedPrimitives.ConvertChecked(values.Slice(start, length), block);
            if (!TensorPrimitives.IsFiniteAll<double>(block))
            {
                return false;
            }
        }

        return true;
    }

    // Copies training data of any number type to doubles.
    internal static (double[] Features, double[] Targets) ConvertTraining<TFeature, TTarget>(Tensor<TFeature> features,
        TTarget[] targets, CancellationToken cancellationToken)
        where TFeature : struct, INumberBase<TFeature> where TTarget : struct, INumberBase<TTarget>
    {
        var (rows, columns) = TrainingShape(features.Lengths, targets.Length);
        // FitSpan checks whether the plan accepts missing features.
        var x = NumericInput.Features(features.AsReadOnlyTensorSpan(), rows, columns, acceptsMissingFeatures: true,
            cancellationToken);
        var y = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            y[i] = NumericInput.ToDouble(targets[i], nameof(targets), i);
        }

        return (x, y);
    }

    // Checks a matrix to transform or predict from, and returns its row count. It can have no rows.
    internal static int CheckWidth(in ReadOnlyTensorSpan<double> features, int width)
    {
        var (rows, columns) = Shape(features.Lengths, nameof(features));
        return columns == width
            ? rows : throw new ArgumentException($"Expected {width} features per row.", nameof(features));
    }

    // Checks the lengths of a training matrix, which can have any element type.
    internal static (int Rows, int Columns) TrainingShape(ReadOnlySpan<nint> features)
    {
        var shape = Shape(features, nameof(features));
        return shape.Rows > 0
            ? shape : throw new ArgumentException("Training requires at least one observation.", nameof(features));
    }

    internal static (int Rows, int Columns) TrainingShape(ReadOnlySpan<nint> features, int targets)
    {
        var shape = TrainingShape(features);
        return shape.Rows == targets
            ? shape : throw new ArgumentException("Supply one target per observation.", nameof(targets));
    }

    private static (int Rows, int Columns) Shape(ReadOnlySpan<nint> lengths, string name) =>
        lengths.Length == 2 && lengths[1] != 0
            ? (checked((int)lengths[0]), checked((int)lengths[1]))
            : throw new ArgumentException("Expected a matrix with at least one feature.", name);

    internal static (int Rows, int Columns) ValidateTraining(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, bool acceptsMissingFeatures)
    {
        var shape = TrainingShape(features.Lengths, targets.Length);
        CheckFeatures(features, acceptsMissingFeatures: acceptsMissingFeatures);
        CheckTargets(targets);
        return shape;
    }

    internal static void CheckTargets(ReadOnlySpan<double> targets)
    {
        for (var i = 0; i < targets.Length; i++)
        {
            if (!double.IsFinite(targets[i]))
            {
                throw new ArgumentException($"Target at row {i} must be finite.", nameof(targets));
            }
        }
    }

    internal static bool AreValidFeatures(ReadOnlySpan<double> values, bool acceptsMissingFeatures) =>
        acceptsMissingFeatures ? !TensorPrimitives.IsInfinityAny(values) : TensorPrimitives.IsFiniteAll(values);

    internal static bool IsValidFeature(double value, bool acceptsMissingFeatures) =>
        acceptsMissingFeatures ? !double.IsInfinity(value) : double.IsFinite(value);

    internal static void CheckFeatures(in ReadOnlyTensorSpan<double> features, bool acceptsMissingFeatures = false) =>
        CheckFeatures(features, Span<double>.Empty, acceptsMissingFeatures);

    // Check logical elements only. Padding can contain arbitrary values or serve as the output.
    internal static void CheckFeatures<TOutput>(in ReadOnlyTensorSpan<double> features, Span<TOutput> destination,
        bool acceptsMissingFeatures = false)
    {
        // Check a dense matrix all at once. If that finds a fault, the rows in order show which to report.
        if (TryGetValues(features, out var all) && !SpanViews.Overlaps<double, TOutput>(all, destination)
            && AreValidFeatures(all, acceptsMissingFeatures))
        {
            return;
        }

        var columns = (int)features.Lengths[1];
        for (var row = 0; row < features.Lengths[0]; row++)
        {
            if (TryGetContiguousRow(features, row, out var values))
            {
                CheckOverlap(values, destination);
                if (AreValidFeatures(values, acceptsMissingFeatures))
                {
                    continue;
                }
            }

            for (var column = 0; column < columns; column++)
            {
                ref readonly var value = ref features[row, column];
                CheckOverlap(new ReadOnlySpan<double>(in value), destination);
                if (!IsValidFeature(value, acceptsMissingFeatures))
                {
                    throw new ArgumentException($"Feature at row {row}, column {column} must be finite.", nameof(features));
                }
            }
        }
    }

    private static void CheckOverlap<TOutput>(ReadOnlySpan<double> input, Span<TOutput> destination)
    {
        if (SpanViews.Overlaps<double, TOutput>(input, destination))
        {
            throw new ArgumentException("The destination overlaps the input features.", nameof(destination));
        }
    }
}
