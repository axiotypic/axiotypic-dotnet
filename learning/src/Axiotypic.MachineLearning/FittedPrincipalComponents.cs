// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Projects rows onto the axes that <see cref="PrincipalComponents"/> learned from the training rows.</summary>
/// <remarks>
/// A row's value for a component is the sum over the columns of the value minus the training mean, times the column's
/// entry in the axis. New rows never change the means or the axes, and calls can run at the same time.
/// </remarks>
public sealed class FittedPrincipalComponents
{
    // The unit for a second attempt after an overflow. A sum of 2^31 terms cannot overflow in it.
    private static readonly double s_smallUnit = Math.ScaleB(1, -64);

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
    /// and the fit returns one such pair. Compare such fits by their reconstructions.</para>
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
            if (!TryReconstruct(values, 1, destination) && !TryReconstruct(values, s_smallUnit, destination))
            {
                throw new OverflowException($"The reconstruction of row {row} is outside the finite double range.");
            }
        }

        return Tensor.Create(output, [rows, FeatureCount]);
    }

    // Subtracts the means from a row that is measured in a new unit, a power of two. The input can be the output.
    internal static void Center(ReadOnlySpan<double> row, double[] means, double[] meanRemainders, double unit,
        Span<double> output)
    {
        PinnedPrimitives.Multiply(row, unit, output);
        PinnedPrimitives.MultiplyAdd(means, -unit, output, output);
        PinnedPrimitives.MultiplyAdd(meanRemainders, -unit, output, output);
    }

    private void TransformValidated(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var buffer = ArrayPool<double>.Shared.Rent(FeatureCount);
        try
        {
            var centered = buffer.AsSpan(0, FeatureCount);
            for (var row = 0; row < features.Lengths[0]; row++)
            {
                var output = destination.Slice(row * ComponentCount, ComponentCount);
                if (!TryProject(DenseData.ReadRow(features, row, centered), 1, centered, output)
                    && !TryProject(DenseData.ReadRow(features, row, centered), s_smallUnit, centered, output))
                {
                    throw new OverflowException($"The projection of row {row} is outside the finite double range.");
                }
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    // Returns false if a step overflows. That can happen although the result fits, for example when a value and its mean
    // have opposite signs.
    private bool TryProject(ReadOnlySpan<double> row, double unit, Span<double> centered, Span<double> output)
    {
        Center(row, _means, _meanRemainders, unit, centered);
        for (var k = 0; k < output.Length; k++)
        {
            output[k] = PinnedPrimitives.Dot(centered, _axes.AsSpan(k * FeatureCount, FeatureCount)) / unit;
        }

        return TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)output);
    }

    private bool TryReconstruct(ReadOnlySpan<double> components, double unit, Span<double> output)
    {
        output.Clear();
        for (var k = 0; k < components.Length; k++)
        {
            PinnedPrimitives.MultiplyAdd(_axes.AsSpan(k * FeatureCount, FeatureCount), components[k] * unit, output, output);
        }

        // Add the means last, because they can be much larger than the rest.
        PinnedPrimitives.MultiplyAdd(_meanRemainders, unit, output, output);
        PinnedPrimitives.MultiplyAdd(_means, unit, output, output);
        PinnedPrimitives.Divide(output, unit, output);
        return TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)output);
    }
}
