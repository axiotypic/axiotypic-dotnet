// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>
/// Estimates the joint density of several variables, such as height and mass, from a sample. Each instance is
/// immutable, so it can be reused and shared between threads.
/// </summary>
/// <remarks>
/// <para>
/// The joint density shows which combinations of values are common. A separate curve for each variable cannot show, for
/// example, that tall people tend to be heavier. The estimate centers a multivariate normal density, the kernel, on
/// each observation and averages them. The volume under the result is 1. Density is probability per unit of every
/// variable multiplied together, such as per centimeter and kilogram, so it can exceed one.
/// </para>
/// <para>
/// <b>Scale.</b> All kernels have the same covariance matrix. It is the sample covariance times the square of
/// <see cref="BandwidthFactor"/>, so the kernels are wide in the directions in which the sample is wide. Along each
/// variable, the standard deviation of a kernel is the factor times the sample standard deviation. A small factor gives
/// a separate peak at each observation. A large one joins the peaks, hides detail and spreads the density further than
/// the sample. For <c>n</c> observations, a variable with sample variance <c>s²</c> has variance
/// <c>s² ((n - 1) / n + factor²)</c> under the estimate.
/// </para>
/// <para>
/// <b>Scott's rule.</b> For <c>n</c> observations of <c>d</c> variables, the factor is <c>n^(-1 / (d + 4))</c>. See
/// Scott (2015), Multivariate Density Estimation, https://doi.org/10.1002/9781118575574. It suits a sample with one
/// peak that is close to normal. It is too large for groups that lie far apart, because the distances between them add
/// to the covariance. Give a smaller factor for such a sample.
/// </para>
/// <para>
/// <b>SciPy.</b> <c>scipy.stats.gaussian_kde</c> gives the same density for the same factor. It takes one variable in
/// each row and one observation in each column, so give it the transpose of the matrix here, for the observations and
/// for the points.
/// </para>
/// <para>
/// One evaluation takes time in proportion to the number of observations times the number of variables.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using System.Numerics.Tensors;
/// using Axiotypic.Statistics;
///
/// // Each row is one person: height in centimeters and mass in kilograms.
/// double[] people = [158, 52, 163, 61, 168, 59, 171, 70, 176, 72, 183, 81];
/// var density = MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan&lt;double&gt;(people, [6, 2]));
/// double typical = density.Density([170, 66]);
/// double unusual = density.Density([183, 52]);
/// </code>
/// </example>
public sealed class MultivariateKernelDensity
{
    // How many observations to add at a time, so that their running totals stay in the fastest cache.
    private const int Chunk = 512;

    // The kernel covariance is L Lᵀ, for a lower triangular L. In place of a point x, use y = L⁻¹(x - c) / √2, where c
    // is near the mean. Each kernel is then exp(-|y - yᵢ|²), apart from a constant that they share. This holds y₁ of
    // every observation, then y₂ of every observation, and so on.
    private readonly double[] _positions;

    // How to calculate each element of y. The order of the variables is that of the factorization.
    private readonly Axis[] _axes;

    // Row k holds the weights of the elements of y before element k, which it subtracts.
    private readonly double[] _weights;

    // The logarithm of the density at a point where the values of exp(-|y - yᵢ|²) add up to one.
    private readonly double _logScale;

    private MultivariateKernelDensity(ReadOnlySpan<double> values, int rows, int count, double bandwidthFactor,
        QrFactorization factor, ReadOnlySpan<double> scales, ReadOnlySpan<int> exponents)
    {
        Dimension = count;
        ObservationCount = rows;
        BandwidthFactor = bandwidthFactor;
        _positions = new double[values.Length];
        _axes = new Axis[count];
        _weights = factor.CopyR();

        var multiplier = Math.Sqrt((rows - 1) / 2.0) / bandwidthFactor;
        var logScale = 0.0;
        var exponent = 0L;

        for (var k = 0; k < count; k++)
        {
            var variable = factor.ColumnPermutation[k];
            var diagonal = _weights[(k * count) + k];
            var row = _positions.AsSpan(k * rows, rows);
            PinnedPrimitives.ScaleB(values.Slice(variable * rows, rows), -exponents[variable], row);

            // Any center near the values will do, because only the distances between points matter.
            var center = InterleavedSums.Sum(row) / rows;
            var scale = multiplier / (scales[variable] * diagonal);
            _axes[k] = new Axis(variable, -exponents[variable], center, scale);
            logScale += Math.Log(Math.Abs(scale));
            exponent += exponents[variable];
        }

        // R is upper triangular, and its transpose is the L of the deviations. Divide each row of L by its diagonal.
        for (var k = 0; k < count; k++)
        {
            for (var j = 0; j < k; j++)
            {
                _weights[(k * count) + j] = _weights[(j * count) + k] / _weights[(k * count) + k];
            }
        }

        // The integral of exp(-|y|²) is π^(d / 2). Keep the powers of two apart, because the units of two variables can
        // cancel.
        _logScale = logScale - (exponent * Math.Log(2)) - (0.5 * count * Math.Log(Math.PI)) - Math.Log(rows);
        Transform(values, _positions);
    }

    /// <summary>Gets the number of variables.</summary>
    public int Dimension { get; }

    /// <summary>Gets the number of observations. Equal rows each count.</summary>
    public int ObservationCount { get; }

    /// <summary>
    /// Gets the number whose square multiplies the sample covariance to give the covariance of each kernel, whether
    /// Scott's rule chose it or the caller did.
    /// </summary>
    public double BandwidthFactor { get; }

    /// <summary>Estimates the density of a sample with Scott's rule for the scale of the kernels.</summary>
    /// <remarks>
    /// The estimate keeps a copy of the observations, in double precision. Their order does not matter. Equal rows each
    /// count, so repeating a row gives it more weight.
    /// </remarks>
    /// <param name="observations">The sample, with one observation in each row and one variable in each column. It
    /// needs more rows than columns.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, has no columns, or does not have
    /// more rows than columns. A value is missing, infinite or too large for a <see cref="double"/>. A column has the
    /// same value in every row, or is a weighted sum of other columns plus a constant. Values that differ only by
    /// rounding count as equal.</exception>
    /// <exception cref="OverflowException">There are more than <see cref="int.MaxValue"/> values.</exception>
    public static MultivariateKernelDensity Fit<T>(in ReadOnlyTensorSpan<T> observations)
        where T : struct, INumber<T>
    {
        var (rows, columns) = GetShape(observations);
        return Fit(observations, rows, columns, Math.Pow(rows, -1.0 / (columns + 4.0)));
    }

    /// <summary>Estimates the density of a sample with a given scale for the kernels.</summary>
    /// <remarks>
    /// To adjust the scale that Scott's rule gives, multiply the <see cref="BandwidthFactor"/> of an estimate without a
    /// factor. In other respects the two methods are the same.
    /// </remarks>
    /// <param name="observations">The sample, with one observation in each row and one variable in each column. It
    /// needs more rows than columns.</param>
    /// <param name="bandwidthFactor">The number whose square multiplies the sample covariance to give the covariance of
    /// each kernel. It has no unit.</param>
    /// <exception cref="ArgumentOutOfRangeException">The factor is not positive and finite.</exception>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, has no columns, or does not have
    /// more rows than columns. A value is missing, infinite or too large for a <see cref="double"/>. A column has the
    /// same value in every row, or is a weighted sum of other columns plus a constant. Values that differ only by
    /// rounding count as equal. Or the factor is so small that the calculation exceeds the range of a
    /// <see cref="double"/>.</exception>
    /// <exception cref="OverflowException">There are more than <see cref="int.MaxValue"/> values.</exception>
    public static MultivariateKernelDensity Fit<T>(in ReadOnlyTensorSpan<T> observations, double bandwidthFactor)
        where T : struct, INumber<T>
    {
        if (!(double.IsFinite(bandwidthFactor) && bandwidthFactor > 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(bandwidthFactor), bandwidthFactor, "The bandwidth factor must be positive and finite.");
        }

        var (rows, columns) = GetShape(observations);
        return Fit(observations, rows, columns, bandwidthFactor);
    }

    /// <summary>Gets the estimated density at a point.</summary>
    /// <remarks>
    /// Far from every observation the density can be too small for a <see cref="double"/>, and then it is zero. If the
    /// variables have very small or very large units, it can also be infinite or zero elsewhere.
    /// <see cref="LogDensity(ReadOnlySpan{double})"/> does not have these limits. A NaN coordinate gives NaN, and an
    /// infinite one gives zero.
    /// </remarks>
    /// <param name="point">One value for each variable, in the order and the units of the observations.</param>
    /// <exception cref="NumericsArgumentException">The number of values differs from
    /// <see cref="Dimension"/>.</exception>
    public double Density(ReadOnlySpan<double> point) => Math.Exp(LogDensity(point));

    /// <summary>Gets the estimated density at each of several points.</summary>
    /// <remarks>Each result is the same as that of <see cref="Density(ReadOnlySpan{double})"/>.</remarks>
    /// <param name="points">One point in each row, with one column for each variable.</param>
    /// <param name="destination">The densities, in the order of the rows. Extra space is untouched.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, or its number of columns differs
    /// from <see cref="Dimension"/>. Or the destination is too short, or overlaps the points.</exception>
    public void Density(in ReadOnlyTensorSpan<double> points, Span<double> destination)
    {
        LogDensity(points, destination);

        foreach (ref var value in destination[..(int)points.Lengths[0]])
        {
            value = Math.Exp(value);
        }
    }

    /// <summary>Gets the natural logarithm of the estimated density at a point.</summary>
    /// <remarks>
    /// The logarithm stays finite where the density is too small or too large for a <see cref="double"/>. It is minus
    /// infinity only if the logarithm itself is below the range of a <see cref="double"/>, as at an infinite
    /// coordinate. A NaN coordinate gives NaN.
    /// </remarks>
    /// <param name="point">One value for each variable, in the order and the units of the observations.</param>
    /// <exception cref="NumericsArgumentException">The number of values differs from
    /// <see cref="Dimension"/>.</exception>
    public double LogDensity(ReadOnlySpan<double> point)
    {
        if (point.Length != Dimension)
        {
            throw new NumericsArgumentException(
                $"Expected one value for each of the {Dimension} variables.", nameof(point));
        }

        using var workspace = new PooledBuffer<double>(checked(ObservationCount + Dimension));
        return GetLogDensity(point, workspace.Values);
    }

    /// <summary>Gets the natural logarithm of the estimated density at each of several points.</summary>
    /// <remarks>Each result is the same as that of <see cref="LogDensity(ReadOnlySpan{double})"/>.</remarks>
    /// <param name="points">One point in each row, with one column for each variable.</param>
    /// <param name="destination">The logarithms, in the order of the rows. Extra space is untouched.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, or its number of columns differs
    /// from <see cref="Dimension"/>. Or the destination is too short, or overlaps the points.</exception>
    public void LogDensity(in ReadOnlyTensorSpan<double> points, Span<double> destination)
    {
        var (count, columns) = TensorViews.Dimensions(points);

        if (columns != Dimension)
        {
            throw new NumericsArgumentException(
                $"Expected one column for each of the {Dimension} variables.", nameof(points));
        }

        if (destination.Length < count)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }

        destination = destination[..count];
        GuardMatrix.EnsureNoOverlap(points, destination);
        using var workspace = new PooledBuffer<double>(checked(ObservationCount + Dimension));
        using var scratch = new PooledBuffer<double>(Dimension);

        for (var i = 0; i < count; i++)
        {
            destination[i] = GetLogDensity(
                TensorViews.ReadLane(points, [i, 0], 1, scratch.Values), workspace.Values);
        }
    }

    private static (int Rows, int Columns) GetShape<T>(in ReadOnlyTensorSpan<T> observations)
    {
        var (rows, columns) = TensorViews.Dimensions(observations);

        if (columns == 0 || rows <= columns)
        {
            throw new NumericsArgumentException(
                $"Expected at least one column, and more rows than columns, but there are {rows} rows and {columns} " +
                "columns. Each row is one observation and each column one variable.", nameof(observations));
        }

        return (rows, columns);
    }

    private static MultivariateKernelDensity Fit<T>(
        in ReadOnlyTensorSpan<T> observations, int rows, int columns, double bandwidthFactor)
        where T : struct, INumber<T>
    {
        var values = DenseMatrix.Copy(observations, rows, columns, columnMajor: true);
        var (factor, scales, exponents) = ColumnStatistics.FactorDeviations<T>(
            values, rows, columns, nameof(observations));
        var density = new MultivariateKernelDensity(
            values, rows, columns, bandwidthFactor, factor, scales, exponents);

        return VectorKernels.AllFinite(density._positions)
            ? density
            : throw new NumericsArgumentException(
                "The bandwidth factor is too small for the range of a double.", nameof(bandwidthFactor));
    }

    /// <summary>Changes points from their own units to those of <c>_positions</c>.</summary>
    /// <param name="values">The first variable of every point, then the second one of every point, and so on.</param>
    /// <param name="destination">The results in the same layout, which must not overlap the values.</param>
    private void Transform(ReadOnlySpan<double> values, Span<double> destination)
    {
        var count = values.Length / Dimension;

        for (var k = 0; k < Dimension; k++)
        {
            var axis = _axes[k];
            var source = values.Slice(axis.Variable * count, count);
            var row = destination.Slice(k * count, count);

            for (var i = 0; i < row.Length; i++)
            {
                row[i] = (Math.ScaleB(source[i], axis.Exponent) - axis.Center) * axis.Scale;
            }

            for (var j = 0; j < k; j++)
            {
                VectorKernels.FusedMultiplyAdd(
                    destination.Slice(j * count, count), -_weights[(k * Dimension) + j], row, row);
            }
        }
    }

    private double GetLogDensity(ReadOnlySpan<double> point, Span<double> workspace)
    {
        foreach (var value in point)
        {
            if (double.IsNaN(value))
            {
                return double.NaN;
            }
        }

        var distances = workspace[..ObservationCount];
        var position = workspace.Slice(ObservationCount, Dimension);
        Transform(point, position);

        // A position that a double cannot hold is so far away that its square is out of range too.
        if (!VectorKernels.AllFinite(position))
        {
            return double.NegativeInfinity;
        }

        GetSquaredDistances(position, distances);
        var nearest = TensorPrimitives.Min(distances);

        if (double.IsPositiveInfinity(nearest))
        {
            return double.NegativeInfinity;
        }

        // Divide every kernel by the largest one, so that at least one term is 1 however far away the point is.
        PinnedPrimitives.Subtract(nearest, distances, distances);
        ExponentialKernels.Exp(distances, distances);
        return _logScale - nearest + Math.Log(InterleavedSums.Sum(distances));
    }

    private void GetSquaredDistances(ReadOnlySpan<double> position, Span<double> distances)
    {
        distances.Clear();

        for (var start = 0; start < distances.Length; start += Chunk)
        {
            var totals = distances.Slice(start, Math.Min(Chunk, distances.Length - start));

            for (var k = 0; k < position.Length; k++)
            {
                AddSquares(_positions.AsSpan((k * ObservationCount) + start, totals.Length), position[k], totals);
            }
        }
    }

    /// <summary>Adds the square of the distance of each value from the center to its own total.</summary>
    private static void AddSquares(ReadOnlySpan<double> values, double center, Span<double> totals)
    {
        var centers = new Vector<double>(center);
        var i = 0;

        for (; i <= values.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            var difference = new Vector<double>(values[i..]) - centers;
            (new Vector<double>(totals[i..]) + (difference * difference)).CopyTo(totals[i..]);
        }

        for (; i < values.Length; i++)
        {
            var difference = values[i] - center;
            totals[i] += difference * difference;
        }
    }

    /// <summary>
    /// One element of a position before the others are subtracted: the variable times a power of two, minus the center,
    /// times the scale.
    /// </summary>
    private readonly record struct Axis(int Variable, int Exponent, double Center, double Scale);
}
