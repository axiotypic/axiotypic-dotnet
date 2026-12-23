// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.GaussianProcesses;

// Cancellation in the weighted product affects only the mean. Loss of range
// in a cross entry also invalidates the projection used for covariances.
internal enum CrossRefinement : byte
{
    None,
    Mean,
    Projection,
}

/// <summary>Immutable covariance function over rows of finite, real-valued features.</summary>
/// <remarks>
/// The matrix operations accept rank-two tensors with at least one feature column and write
/// row-major results. The destination must have exactly the required length and cannot overlap
/// any logical input element. Zero rows are allowed.
/// </remarks>
public abstract class Kernel
{
    private protected Kernel() { }

    /// <summary>Returns a kernel that adds the two covariances.</summary>
    public static Kernel operator +(Kernel left, Kernel right) => Kernels.Sum(left, right);

    /// <summary>
    /// Returns the coefficients when the kernel has the form
    /// linearVariance × dot(x, y) + constantVariance.
    /// </summary>
    public virtual bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
    {
        linearVariance = constantVariance = 0;
        return false;
    }

    /// <summary>Returns a kernel that adds this covariance and <paramref name="other"/>.</summary>
    public Kernel Add(Kernel other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Kernels.Sum(this, other);
    }

    /// <summary>Writes the symmetric covariance matrix of all pairs of feature rows.</summary>
    public void Symmetric(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var rows = RowCount(features, nameof(features));
        CheckLength(destination, checked(rows * rows));
        Validate(features, nameof(features), destination);
        using var x = new MatrixLanes<double>(features, reread: false);
        using var y = new MatrixLanes<double>(features, reread: true);
        for (var i = 0; i < rows; i++)
        {
            var row = x.Get(i);
            for (var j = 0; j <= i; j++)
            {
                var covariance = CheckResult(Evaluate(row, y.Get(j)));
                destination[i * rows + j] = destination[j * rows + i] = covariance;
            }
        }
    }

    /// <summary>
    /// Writes the rectangular covariance matrix with one row per row of <paramref name="x"/>
    /// and one column per row of <paramref name="y"/>. Both inputs must have the same feature count.
    /// </summary>
    public void Cross(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y, Span<double> destination) =>
        CrossCore(x, y, destination, null, default);

    /// <summary>
    /// Writes the cross-covariance matrix and its product with a solution in the row order of
    /// <paramref name="y"/>. For tiny covariances or severe cancellation, the product
    /// uses the original covariance terms before rounding to <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// Supply one product element per row of <paramref name="x"/>. Both output buffers must
    /// be disjoint from each other and the input elements.
    /// </remarks>
    /// <exception cref="OverflowException">An entry in the requested matrix or product
    /// exceeds the range of double precision, even if the other output is finite.</exception>
    public void CrossAndMultiply(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        ScaledLinearSolution weights, Span<double> destination, Span<double> product)
    {
        ArgumentNullException.ThrowIfNull(weights);
        CrossCore(x, y, destination, weights, product);
    }

    // The fitted model replaces every flagged product by refining the solve.
    // For mean-only predictions the cross matrix is scratch and a flagged
    // row need not be representable. Public matrix operations still check it.
    internal void CrossForPrediction(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        ScaledLinearSolution weights, Span<double> workspace, Span<double> product,
        Span<CrossRefinement> refine, bool meanOnly, double minimumCrossMagnitude)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(refine.Length, product.Length, nameof(refine));
        CrossCore(x, y, workspace, weights, product, refine, meanOnly, minimumCrossMagnitude);
    }

    private void CrossCore(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        Span<double> destination, ScaledLinearSolution? weights, Span<double> product,
        Span<CrossRefinement> refine = default, bool meanOnly = false, double minimumCrossMagnitude = 0)
    {
        var rows = RowCount(x, nameof(x));
        var columns = RowCount(y, nameof(y));
        if (x.Lengths[1] != y.Lengths[1])
        {
            throw new ArgumentException("Both inputs must have the same feature count.", nameof(y));
        }

        CheckLength(destination, checked(rows * columns));
        if (weights is not null)
        {
            if (weights.Length != columns)
            {
                throw new ArgumentException("Supply one weight per row of y.", nameof(weights));
            }

            if (product.Length != rows || product.Overlaps(destination))
            {
                throw new ArgumentException("Supply a disjoint output with one element per row of x.", nameof(product));
            }
        }

        Validate(x, nameof(x), destination, product);
        Validate(y, nameof(y), destination, product);
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: true);
        for (var i = 0; i < rows; i++)
        {
            var features = left.Get(i);
            var row = destination.Slice(i * columns, columns);
            var needsScaling = false;
            var overflow = false;
            for (var j = 0; j < columns; j++)
            {
                var covariance = Evaluate(features, right.Get(j));
                if (meanOnly && !double.IsFinite(covariance))
                {
                    overflow = true;
                    break;
                }

                row[j] = CheckResult(covariance);
                if (weights is not null && !needsScaling && !double.IsNormal(row[j]))
                {
                    // A true zero, common with sparse features, requires no special dot product.
                    needsScaling = row[j] != 0 || ExactCovariance(features, right.Get(j)).Sign != 0;
                }
            }

            if (weights is not null)
            {
                // Even one lost term can dominate the projection after the
                // triangular solve. A normal entry elsewhere in the row may
                // belong to an independent direction with zero weight.
                if (!refine.IsEmpty && (overflow || (needsScaling &&
                    Math.Abs(TensorPrimitives.MaxMagnitude<double>(row)) < minimumCrossMagnitude)))
                {
                    refine[i] = overflow ? CrossRefinement.Mean : CrossRefinement.Projection;
                    product[i] = 0;
                    continue;
                }

                var canceled = false;
                if ((needsScaling && refine.IsEmpty) || !weights.TryDotFast(row, 1, out var value))
                {
                    value = MultiplyExact(features, right, weights, !refine.IsEmpty, out canceled);
                }

                product[i] = value;
                if (!refine.IsEmpty)
                {
                    refine[i] = canceled ? CrossRefinement.Mean : CrossRefinement.None;
                }
            }
        }
    }

    private double MultiplyExact(ReadOnlySpan<double> x, in MatrixLanes<double> y,
        ScaledLinearSolution weights, bool detectCancellation, out bool canceled)
    {
        // Use one precision for the row. Differently rounded copies of the same
        // correlation could otherwise leave a spurious residual after cancellation.
        var weightPower = 0;
        for (var j = 0; j < weights.Length; j++)
        {
            var (weight, exponent) = weights.GetComponent(j);
            if (weight != 0)
            {
                weightPower = Math.Max(weightPower, Math.ILogB(weight) + exponent);
            }
        }

        // Opposing terms can leave a mean smaller than the rounding error in
        // one covariance. Accumulate each expansion with its weight before rounding.
        var sum = new ExactProductSum();
        var magnitude = new ExactProductSum();
        for (var j = 0; j < weights.Length; j++)
        {
            var (weight, exponent) = weights.GetComponent(j);
            if (weight == 0)
            {
                continue;
            }

            var term = ExactCovariance(x, y.Get(j), weightPower);
            term.Multiply(weight, exponent);
            sum.Add(term);
            if (detectCancellation)
            {
                magnitude.AddMagnitude(term);
            }
        }

        // Compare exponents to include scaled weights in the half-significand
        // cancellation test, even when the magnitudes would overflow.
        var power = magnitude.MagnitudeExponent;
        canceled = power != int.MinValue && sum.MagnitudeExponent <= power - 26;
        var result = sum.GetSum();
        if (double.IsFinite(result))
        {
            return result;
        }

        if (detectCancellation)
        {
            // A weight rounded away from zero can make even a single term
            // overflow. Let the fitted model retry before reporting overflow.
            canceled = true;
            return 0;
        }

        throw new OverflowException("The covariance product exceeded the range of double precision.");
    }

    /// <summary>Writes one prior variance per row without constructing a square matrix.</summary>
    public void Diagonal(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var rows = RowCount(features, nameof(features));
        CheckLength(destination, rows);
        Validate(features, nameof(features), destination);
        using var x = new MatrixLanes<double>(features, reread: false);
        for (var i = 0; i < rows; i++)
        {
            var row = x.Get(i);
            destination[i] = CheckResult(Evaluate(row, row));
        }
    }

    /// <summary>
    /// Computes the covariance between two feature rows minus the dot product of their projections.
    /// </summary>
    /// <remarks>
    /// Use when the subtraction loses precision or the dot product overflows. Linear kernel
    /// products, kernel sums and projection products are accumulated together before rounding.
    /// The projections must be finite and of equal length. This operation can allocate.
    /// </remarks>
    public double CovarianceResidual(in ReadOnlyTensorSpan<double> features, int firstRow, int secondRow,
        ReadOnlySpan<double> firstProjection, ReadOnlySpan<double> secondProjection)
    {
        var rows = RowCount(features, nameof(features));
        ArgumentOutOfRangeException.ThrowIfNegative(firstRow);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(firstRow, rows);
        ArgumentOutOfRangeException.ThrowIfNegative(secondRow);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(secondRow, rows);
        if (firstProjection.Length != secondProjection.Length)
        {
            throw new ArgumentException("Projection lengths must agree.", nameof(secondProjection));
        }

        using var x = new MatrixLanes<double>(features, reread: false);
        using var y = new MatrixLanes<double>(features, reread: false);
        CheckFinite(x.Get(firstRow), firstRow, nameof(features));
        CheckFinite(y.Get(secondRow), secondRow, nameof(features));
        var adjustment = new ExactProductSum();
        for (var k = 0; k < firstProjection.Length; k++)
        {
            if (!double.IsFinite(firstProjection[k]))
            {
                throw new ArgumentException("Projections must be finite.", nameof(firstProjection));
            }

            if (!double.IsFinite(secondProjection[k]))
            {
                throw new ArgumentException("Projections must be finite.", nameof(secondProjection));
            }

            adjustment.AddProduct(-firstProjection[k], secondProjection[k]);
        }

        adjustment.Add(ExactCovariance(x.Get(firstRow), y.Get(secondRow)));
        return CheckResult(adjustment.GetSum());
    }

    // Both rows have the same length and finite elements.
    internal abstract double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y);

    // Keep linear products and component sums unrounded until the projection is subtracted.
    // The weight power adds bits for a product with a weight of about 2^weightPower.
    internal abstract ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0);

    internal double Evaluate(in ReadOnlyTensorSpan<double> x, int i, in ReadOnlyTensorSpan<double> y, int j)
    {
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: false);
        return Evaluate(left.Get(i), right.Get(j));
    }

    internal ExactProductSum ExactCovariance(in ReadOnlyTensorSpan<double> x, int i,
        in ReadOnlyTensorSpan<double> y, int j, int weightPower = 0)
    {
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: false);
        return ExactCovariance(left.Get(i), right.Get(j), weightPower);
    }

    private protected double RoundedCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        ExactCovariance(x, y).GetSum();

    private static int RowCount(in ReadOnlyTensorSpan<double> input, string name)
    {
        if (input.Rank != 2 || input.Lengths[1] == 0)
        {
            throw new ArgumentException("Expected a matrix with at least one feature column.", name);
        }

        return checked((int)input.Lengths[0]);
    }

    private static void CheckLength(Span<double> destination, int length)
    {
        if (destination.Length != length)
        {
            throw new ArgumentException($"Expected {length} destination elements.", nameof(destination));
        }
    }

    private static void Validate(in ReadOnlyTensorSpan<double> input, string name, ReadOnlySpan<double> destination,
        ReadOnlySpan<double> product = default)
    {
        Span<nint> index = stackalloc nint[2];
        if (GuardMatrix.Overlaps(input, destination, index))
        {
            throw new ArgumentException("Destination overlaps an input element.", nameof(destination));
        }

        if (GuardMatrix.Overlaps(input, product, index))
        {
            throw new ArgumentException("Product overlaps an input element.", nameof(product));
        }

        using var rows = new MatrixLanes<double>(input, reread: false);
        for (var i = 0; i < rows.Count; i++)
        {
            CheckFinite(rows.Get(i), i, name);
        }
    }

    private static void CheckFinite(ReadOnlySpan<double> row, int index, string name)
    {
        if (VectorKernels.AllFinite(row))
        {
            return;
        }

        var column = 0;
        while (double.IsFinite(row[column]))
        {
            column++;
        }

        throw new ArgumentException($"Feature [{index}, {column}] must be finite.", name);
    }

    private static double CheckResult(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("The covariance exceeded the range of double precision.");
}
