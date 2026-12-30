// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Finite numbers of a posterior, with the same number of them for each draw, one draw after another.</summary>
/// <remarks>They keep the type of the file, which can be half the size. Every calculation is in <see cref="double"/>.</remarks>
internal abstract class PredictorNumbers
{
    public abstract int Count { get; }

    public abstract double this[int index] { get; }

    /// <summary>Stores numbers in 8 or 4 bytes each.</summary>
    /// <param name="values">The finite numbers. With 8 bytes the result keeps this array.</param>
    /// <param name="useDoublePrecision">Whether each takes 8 bytes.</param>
    /// <exception cref="OverflowException">A number is too large for 4 bytes.</exception>
    public static PredictorNumbers Create(double[] values, bool useDoublePrecision) => useDoublePrecision
        ? new PredictorNumbers<double>(values)
        : new PredictorNumbers<float>(Array.ConvertAll(values, value => (float)value));

    /// <summary>Reads an array without a copy, and checks its type, shape and range.</summary>
    public static PredictorNumbers Read(SavedFile file, SavedField field, bool useDoublePrecision, params ReadOnlySpan<int> shape) =>
        useDoublePrecision
            ? new PredictorNumbers<double>(SavedRegression.Finite<double>(file, field, shape))
            : new PredictorNumbers<float>(SavedRegression.Finite<float>(file, field, shape));

    public abstract void Write(SavedModelWriter writer, string field, string name, params ReadOnlySpan<int> shape);

    /// <summary>Adds the products of one row and the numbers of each draw to the sum of that draw.</summary>
    /// <param name="row">The columns of the row.</param>
    /// <param name="start">The position in a draw of the number for the first column.</param>
    /// <param name="stride">How many numbers each draw has.</param>
    /// <param name="firstDraw">The draw of the first sum.</param>
    /// <param name="sums">One sum for each draw, starting with the first.</param>
    public abstract void AddProducts(ReadOnlySpan<double> row, int start, int stride, int firstDraw, Span<double> sums);
}

internal sealed class PredictorNumbers<T> : PredictorNumbers where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    private readonly ReadOnlyMemory<T> _values;

    public PredictorNumbers(ReadOnlyMemory<T> values) => _values = values.IsEmpty || TensorPrimitives.IsFiniteAll(values.Span) ? values
        : throw new OverflowException("A number of the posterior is too large for 4 bytes. To give each number 8 bytes, set " +
            $"{nameof(PredictorOptions)}.{nameof(PredictorOptions.UseDoublePrecision)}.");

    public override int Count => _values.Length;

    public override double this[int index] => double.CreateChecked(_values.Span[index]);

    public override void Write(SavedModelWriter writer, string field, string name, params ReadOnlySpan<int> shape) =>
        writer.WriteArray(field, name, _values, shape);

    public override void AddProducts(ReadOnlySpan<double> row, int start, int stride, int firstDraw, Span<double> sums)
    {
        var values = _values.Span[(firstDraw * stride)..];
        for (var draw = 0; draw < sums.Length; draw++)
        {
            var numbers = values.Slice((draw * stride) + start, row.Length);
            var sum = sums[draw];
            for (var j = 0; j < numbers.Length; j++)
            {
                sum += row[j] * double.CreateChecked(numbers[j]);
            }

            sums[draw] = sum;
        }
    }
}
