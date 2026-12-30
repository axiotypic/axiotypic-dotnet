// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Binds a fixed-width numeric vector to a row and expands it into doubles on each read.</summary>
internal sealed class FeatureReader
{
    private delegate void Fill(Span<double> destination);

    private readonly DataViewRow _row;
    private readonly string _name;
    private readonly Fill _fill;

    public FeatureReader(DataViewRow row, DataViewSchema.Column column)
    {
        Width = CheckWidth(column);
        _row = row;
        _name = column.Name;
        _fill = ((VectorDataViewType)column.Type).ItemType.RawType == typeof(float) ? Vector<float>(column) : Vector<double>(column);
    }

    public int Width { get; }

    /// <summary>Copies the current vector into caller storage before the cursor can reuse its buffer.</summary>
    /// <remarks>The destination needs one element per slot. Clear omitted sparse slots even if the last row
    /// stored nonzero values there. Report the first nonfinite slot using its zero-based index.</remarks>
    public void Read(Span<double> destination)
    {
        _fill(destination);
        if (!TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)destination))
        {
            var slot = 0;
            while (double.IsFinite(destination[slot]))
            {
                slot++;
            }

            throw new InvalidDataException(
                $"Slot {slot} of column '{_name}' at row {_row.Position} must be finite. Replace missing values first.");
        }
    }

    /// <summary>Checks that a column holds vectors of numbers with a known length, and returns the length.</summary>
    public static int CheckWidth(DataViewSchema.Column column, string parameterName = "features")
    {
        if (column.Type is not VectorDataViewType vector)
        {
            throw new ArgumentException($"Column '{column.Name}' has type {column.Type}. Expected a vector.", parameterName);
        }

        if (vector.ItemType is KeyDataViewType)
        {
            throw new ArgumentException(
                $"Column '{column.Name}' holds keys, which are categories and not quantities. Use MapKeyToVector first.",
                parameterName);
        }

        if (vector.ItemType != NumberDataViewType.Single && vector.ItemType != NumberDataViewType.Double)
        {
            throw new ArgumentException($"Column '{column.Name}' has type {column.Type}. Convert it to Single or Double first.",
                parameterName);
        }

        return vector.IsKnownSize
            ? vector.Size
            : throw new ArgumentException($"The vectors of column '{column.Name}' have no fixed length.", parameterName);
    }

    private Fill Vector<T>(DataViewSchema.Column column) where T : struct, INumberBase<T>
    {
        var getter = _row.GetGetter<VBuffer<T>>(column);
        VBuffer<T> buffer = default;
        return destination =>
        {
            getter(ref buffer);
            if (buffer.Length != destination.Length)
            {
                throw new InvalidDataException(
                    $"Column '{_name}' has {buffer.Length} slots at row {_row.Position}. Expected {destination.Length}.");
            }

            var values = buffer.GetValues();
            if (buffer.IsDense)
            {
                for (var i = 0; i < values.Length; i++)
                {
                    destination[i] = double.CreateChecked(values[i]);
                }

                return;
            }

            // A sparse row lists only some slots. Each of the others is zero, and not missing.
            destination.Clear();
            var slots = buffer.GetIndices();
            for (var i = 0; i < values.Length; i++)
            {
                destination[slots[i]] = double.CreateChecked(values[i]);
            }
        };
    }
}
