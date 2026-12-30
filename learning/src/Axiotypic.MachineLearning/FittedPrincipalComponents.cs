// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Projects rows onto the axes that <see cref="PrincipalComponents"/> learned from the training rows.</summary>
/// <remarks>
/// A row's value for a component is the sum over the columns of the value minus the training mean, times the column's
/// entry in the axis. If large terms cancel, the sum is computed again with more digits, which takes longer. New rows never
/// change the means or the axes, and calls can run at the same time.
/// </remarks>
public sealed class FittedPrincipalComponents
{
    private readonly double[] _means;
    private readonly double[] _meanRemainders;
    private readonly double[] _axes;
    private readonly double[] _variances;

    // The axes are stored one after another.
    internal FittedPrincipalComponents(double[] means, double[] meanRemainders, double[] axes, double[] variances,
        double totalVariance, int rank)
    {
        _means = means;
        _meanRemainders = meanRemainders;
        _axes = axes;
        _variances = variances;
        TotalVariance = totalVariance;
        Rank = rank;
    }

    // The state that a projection reads, and the variances.
    internal (double[] Means, double[] MeanRemainders, double[] Axes, double[] Variances) State =>
        (_means, _meanRemainders, _axes, _variances);

    /// <summary>Number of training features.</summary>
    public int FeatureCount => _means.Length;

    /// <summary>Number of components, which is the number of columns after the projection.</summary>
    public int ComponentCount => _variances.Length;

    /// <summary>Number of independent directions in which the training rows vary.</summary>
    /// <remarks>This is the largest number of components that these rows determine. A direction does not count if its
    /// singular value is at most the largest one times 2⁻⁵² times the number of rows or columns, whichever is
    /// larger.</remarks>
    public int Rank { get; }

    /// <summary>Training means rounded to double precision, in the order of the training columns.</summary>
    /// <remarks>The projection also uses the digits that this rounding drops.</remarks>
    public ReadOnlySpan<double> Means => _means;

    /// <summary>Variance of the training rows along each axis, in descending order.</summary>
    /// <remarks>The divisor is the number of training rows n, as for <see cref="FittedStandardizer.Scales"/>. Multiply by
    /// n / (n − 1) to compare with programs that divide by n − 1, such as scikit-learn and the R function
    /// <c>prcomp</c>.</remarks>
    public ReadOnlySpan<double> ExplainedVariances => _variances;

    /// <summary>Sum of the variances of the training columns, with the same divisor.</summary>
    /// <remarks>Divide an explained variance by this total to get the share of the variation that the component
    /// keeps.</remarks>
    public double TotalVariance { get; }

    /// <summary>Gets the direction of one component, with one entry per training column in the original order.</summary>
    /// <remarks>
    /// <para>The squares of the entries add up to 1. A column that was constant in training has the entry 0. The largest
    /// entry is positive. If several are largest, up to rounding, the first of them is positive.</para>
    /// <para>If two components have equal variances, any two directions at right angles in their plane are equally good,
    /// and the fit returns one such pair. The order of the training rows can change the choice. Reconstructions do not
    /// depend on it if the fit keeps every component with that variance. If the fit keeps only some of them,
    /// reconstructions depend on the choice too.</para>
    /// </remarks>
    /// <param name="component">Zero-based position of the component.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such component.</exception>
    public ReadOnlySpan<double> GetAxis(int component)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(component);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(component, ComponentCount);
        return _axes.AsSpan(component * FeatureCount, FeatureCount);
    }

    /// <summary>Returns a new matrix with one row per input row and one column per component.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A result is outside the finite double range.</exception>
    public Tensor<double> Transform(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var rows = DenseData.CheckWidth(view, FeatureCount);
        DenseData.CheckFeatures(view);
        var output = new double[checked(rows * ComponentCount)];
        TransformValidated(view, output);
        return Tensor.Create(output, [rows, ComponentCount]);
    }

    /// <summary>Writes the flattened row-major result into a disjoint buffer of exactly rows × components values.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer for all results, one complete row after another.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, a value is not finite,
    /// or the destination has the wrong length or overlaps the features.</exception>
    /// <exception cref="OverflowException">A result is outside the finite double range.</exception>
    public void TransformInto(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (checked(DenseData.CheckWidth(features, FeatureCount) * ComponentCount) != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row and component.", nameof(destination));
        }

        DenseData.CheckFeatures(features, destination);
        TransformValidated(features, destination);
    }

    /// <summary>Returns the points on the axes that the given components stand for, in the original units.</summary>
    /// <remarks>For a row that <see cref="Transform"/> projected, this is the closest point to the row among those that the
    /// means and the axes can reach. The difference between the two is what the projection lost.</remarks>
    /// <param name="components">One row per observation and one column per component, as <see cref="Transform"/> returns
    /// them.</param>
    /// <returns>A new matrix with one row per input row and one column per training feature.</returns>
    /// <exception cref="ArgumentException">The input is not a matrix with one column per component, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A result is outside the finite double range.</exception>
    public Tensor<double> Reconstruct(Tensor<double> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        var view = components.AsReadOnlyTensorSpan();
        if (view.Rank != 2 || view.Lengths[1] != ComponentCount)
        {
            throw new ArgumentException($"Expected a matrix with {ComponentCount} columns, one per component.",
                nameof(components));
        }

        var rows = checked((int)view.Lengths[0]);
        var output = new double[checked(rows * FeatureCount)];
        var scratch = new double[ComponentCount];
        for (var row = 0; row < rows; row++)
        {
            var values = DenseData.ReadRow(view, row, scratch);
            if (!TensorPrimitives.IsFiniteAll(values))
            {
                throw new ArgumentException($"The components of row {row} must be finite.", nameof(components));
            }

            var destination = output.AsSpan(row * FeatureCount, FeatureCount);
            ReconstructRow(values, destination);
            if (!TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)destination))
            {
                throw new OverflowException($"The reconstruction of row {row} is outside the finite double range.");
            }
        }

        return Tensor.Create(output, [rows, FeatureCount]);
    }

    // The input can be the output.
    internal static void Center(ReadOnlySpan<double> row, double[] means, double[] meanRemainders, Span<double> output)
    {
        PinnedPrimitives.Subtract(row, means, output);
        PinnedPrimitives.Subtract(output, meanRemainders, output);
    }

    // The features can be a block of a larger matrix. An error then counts its row from the first row of that matrix.
    internal void TransformValidated(in ReadOnlyTensorSpan<double> features, Span<double> destination,
        int firstRow = 0, CancellationToken cancellationToken = default)
    {
        var buffer = ArrayPool<double>.Shared.Rent(FeatureCount);
        try
        {
            var centered = buffer.AsSpan(0, FeatureCount);
            for (var row = 0; row < features.Lengths[0]; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Center(DenseData.ReadRow(features, row, centered), _means, _meanRemainders, centered);
                var limit = SmallestReliableSum(centered);
                var output = destination.Slice(row * ComponentCount, ComponentCount);
                for (var k = 0; k < output.Length; k++)
                {
                    var axis = _axes.AsSpan(k * FeatureCount, FeatureCount);
                    var sum = PinnedPrimitives.Dot(centered, axis);
                    output[k] = Math.Abs(sum) > limit && double.IsFinite(sum) ? sum : ProjectAgain(features, row, axis);
                }

                if (!TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)output))
                {
                    throw new OverflowException($"The projection of row {firstRow + row} is outside the finite double range.");
                }
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    private void ReconstructRow(ReadOnlySpan<double> components, Span<double> output)
    {
        output.Clear();
        for (var k = 0; k < components.Length; k++)
        {
            PinnedPrimitives.MultiplyAdd(_axes.AsSpan(k * FeatureCount, FeatureCount), components[k], output, output);
        }

        var limit = SmallestReliableSum(components);
        for (var j = 0; j < output.Length; j++)
        {
            // Add the mean last, because it can be much larger than the rest. It can also cancel the rest, so compare the
            // result with all of its terms.
            var value = output[j] + _meanRemainders[j] + _means[j];
            var isReliable = Math.Abs(value) > limit + (Math.Abs(_means[j]) * SmallestReliableShare);
            output[j] = isReliable && double.IsFinite(value) ? value : ReconstructAgain(components, j);
        }
    }

    // If a sum is tiny next to its terms, large terms may have canceled, and what remains can be their rounding errors. This
    // limit keeps about half of the digits.
    private const double SmallestReliableShare = 1.0 / (1 << 26);

    // The values are multiplied by axis entries, which are at most 1, and added.
    private static double SmallestReliableSum(ReadOnlySpan<double> values) =>
        PinnedPrimitives.SumOfMagnitudes(values) * SmallestReliableShare;

    // Starts from the original row, because centering rounds too.
    private double ProjectAgain(in ReadOnlyTensorSpan<double> features, int row, ReadOnlySpan<double> axis)
    {
        var sum = new CompensatedSum();
        for (var j = 0; j < axis.Length; j++)
        {
            var (value, mean) = (features[row, j], _means[j]);
            var difference = value - mean;
            sum.AddProduct(difference, axis[j]);
            sum.AddProduct(FloatingPointSummation<double>.RoundingError(value, -mean, difference), axis[j]);
            sum.AddProduct(-_meanRemainders[j], axis[j]);
        }

        if (sum.TryGetSum(out var result))
        {
            return result;
        }

        var exact = new ExactProductSum();
        for (var j = 0; j < axis.Length; j++)
        {
            exact.AddProduct(features[row, j], axis[j]);
            exact.AddProduct(-_means[j], axis[j]);
            exact.AddProduct(-_meanRemainders[j], axis[j]);
        }

        return exact.GetSum();
    }

    private double ReconstructAgain(ReadOnlySpan<double> components, int column)
    {
        var sum = new CompensatedSum();
        sum.AddProduct(_means[column], 1);
        sum.AddProduct(_meanRemainders[column], 1);
        for (var k = 0; k < components.Length; k++)
        {
            sum.AddProduct(components[k], _axes[(k * FeatureCount) + column]);
        }

        if (sum.TryGetSum(out var result))
        {
            return result;
        }

        var exact = new ExactProductSum();
        exact.AddProduct(_means[column], 1);
        exact.AddProduct(_meanRemainders[column], 1);
        for (var k = 0; k < components.Length; k++)
        {
            exact.AddProduct(components[k], _axes[(k * FeatureCount) + column]);
        }

        return exact.GetSum();
    }

    // Adds up products together with what each step loses to rounding, as in algorithm Dot2 of Ogita, Rump and Oishi
    // (https://doi.org/10.1137/030601818). For n products and u = 2⁻⁵³, the error is at most u times the result, plus about
    // (nu)² times the sum of the products' magnitudes.
    private struct CompensatedSum
    {
        private double _sum;
        private double _lost;
        private double _magnitude;
        private long _count;

        internal void AddProduct(double x, double y)
        {
            var product = x * y;
            _lost += Math.FusedMultiplyAdd(x, y, -product);
            var next = _sum + product;
            var back = next - _sum;
            _lost += _sum - (next - back) + (product - back);
            _sum = next;
            _magnitude += Math.Abs(product);
            _count++;
        }

        // Accepts the sum if the second part of the error is at most 2⁻²⁶ of it, or if every product is zero.
        internal readonly bool TryGetSum(out double result)
        {
            result = _sum + _lost;
            return _magnitude == 0 || (double.IsFinite(result)
                && Math.Abs(result) > Math.ScaleB((double)_count * _count, -80) * _magnitude);
        }
    }
}
