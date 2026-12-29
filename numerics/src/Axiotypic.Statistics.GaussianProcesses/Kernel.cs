// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.GaussianProcesses;

// Cancellation in the weighted product affects only the mean. Loss of range
// in a cross entry also invalidates the projection used for covariances.
internal enum CrossRefinement : byte
{
    None,
    Mean,
    Projection,

    // The lost range cannot change the variance of this query, but it can still
    // change the covariance with another one.
    Covariance,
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
    /// <exception cref="ArgumentNullException">A kernel is null.</exception>
    public static Kernel operator +(Kernel left, Kernel right) => Kernels.Sum(left, right);

    /// <summary>
    /// Returns the coefficients when the kernel has the form
    /// linearVariance × dot(x, y) + constantVariance.
    /// </summary>
    internal virtual bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
    {
        linearVariance = constantVariance = 0;
        return false;
    }

    // Returns the same coefficients without rounding. The sum of two variances can need more digits than a double has.
    internal virtual bool TryGetExactAffineParameters(out ExactProductSum linearVariance,
        out ExactProductSum constantVariance)
    {
        linearVariance = constantVariance = default;
        return false;
    }

    // No covariance is larger than this.
    internal virtual double Maximum => double.PositiveInfinity;

    // The part of a covariance that a negative term can cancel, and a bound on it for every pair of rows.
    // Both are zero if no term can be negative, or if only products of features cancel. Those keep their digits.
    internal virtual double MaximumCancelable => 0;

    internal virtual double Cancelable(ReadOnlySpan<double> x, ReadOnlySpan<double> y) => 0;

    // Returns the prior variance without rounding, if it is the same at every row.
    internal virtual bool TryGetVariance(out ExactProductSum variance)
    {
        variance = default;
        return false;
    }

    // Whether a negative term leaves less than half of the positive ones, given their sum in units of 2^-512. The
    // rounding error of the positive terms can then be a much greater part of the sum.
    internal virtual bool Cancels(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double scaledCovariance) => false;

    /// <summary>Returns a kernel that adds this covariance and <paramref name="other"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    public Kernel Add(Kernel other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Kernels.Sum(this, other);
    }

    /// <summary>Writes the symmetric covariance matrix of all pairs of feature rows.</summary>
    /// <exception cref="ArgumentException">The features are not a matrix with at least one column or are not all
    /// finite, or the destination has the wrong length or overlaps them.</exception>
    /// <exception cref="OverflowException">A covariance exceeds the range of double precision, and the destination
    /// may be partly written. Or the matrix would have more than <see cref="int.MaxValue"/> elements.</exception>
    public void Symmetric(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var rows = RowCount(features, nameof(features));
        CheckLength(destination, checked(rows * rows));
        Validate(features, nameof(features), destination);
        using var x = new MatrixLanes<double>(features, reread: false);
        using var y = new MatrixLanes<double>(features, reread: true);
        for (var i = 0; i < rows; i++)
        {
            var row = destination.Slice(i * rows, i + 1);
            if (!TryFill(x.Get(i), y, row))
            {
                throw CovarianceOverflow();
            }

            for (var j = 0; j < i; j++)
            {
                destination[j * rows + i] = row[j];
            }
        }
    }

    /// <summary>
    /// Writes the rectangular covariance matrix with one row per row of <paramref name="x"/>
    /// and one column per row of <paramref name="y"/>. Both inputs must have the same feature count.
    /// </summary>
    /// <exception cref="ArgumentException">An input is not a matrix with at least one column or is not all finite, the
    /// feature counts differ, or the destination has the wrong length or overlaps an input.</exception>
    /// <exception cref="OverflowException">A covariance exceeds the range of double precision, and the destination
    /// may be partly written. Or the matrix would have more than <see cref="int.MaxValue"/> elements.</exception>
    public void Cross(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y, Span<double> destination)
    {
        ValidateCross(x, y, destination);
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: true);
        for (var i = 0; i < left.Count; i++)
        {
            if (!TryFill(left.Get(i), right, destination.Slice(i * right.Count, right.Count)))
            {
                throw CovarianceOverflow();
            }
        }
    }

    /// <summary>
    /// Writes the cross-covariance matrix and its product with a solution in the row order of
    /// <paramref name="y"/>. After severe cancellation, or when covariances too small for a
    /// double could change the product, it uses the terms before rounding to
    /// <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// Supply one product element per row of <paramref name="x"/>. Both output buffers must
    /// be disjoint from each other and the input elements.
    /// </remarks>
    /// <exception cref="OverflowException">An entry in the requested matrix or product
    /// exceeds the range of double precision, even if the other output is finite.</exception>
    internal void CrossAndMultiply(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        ScaledLinearSolution weights, Span<double> destination, Span<double> product)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ValidateProduct(x, y, weights, destination, product);
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: true);
        // Rounding an entry below the normal range costs up to about 2^-1074. The weighted
        // losses can change only a product smaller than this limit.
        var weightPower = WeightPower(weights);
        var limit = Math.ScaleB(right.Count, weightPower - 1019);
        var cancellationLimit = CancellationLimit(weights);
        for (var i = 0; i < left.Count; i++)
        {
            var features = left.Get(i);
            var row = destination.Slice(i * right.Count, right.Count);
            if (!TryFill(features, right, row))
            {
                throw CovarianceOverflow();
            }

            if (!weights.TryDotFast(row, 1, out product[i]) ||
                (Math.Abs(product[i]) < limit && !TensorPrimitives.IsNormalAll<double>(row)) ||
                HidesCancellation(features, right, weights, product[i], cancellationLimit))
            {
                product[i] = MultiplyExact(features, right, weights, weightPower, out _);
                if (!double.IsFinite(product[i]))
                {
                    throw new OverflowException("The covariance product exceeded the range of double precision.");
                }
            }
        }
    }

    // The fitted model replaces every flagged product, by refining the solve where it has to.
    // For mean-only predictions the cross matrix is scratch and a flagged
    // row need not be representable. Public matrix operations still check it.
    internal void CrossForPrediction(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        ScaledLinearSolution weights, Span<double> workspace, Span<double> product,
        Span<CrossRefinement> refine, bool meanOnly, double minimumCrossMagnitude)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(refine.Length, product.Length, nameof(refine));
        ValidateProduct(x, y, weights, workspace, product);
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: true);
        var weightPower = WeightPower(weights);
        var cancellationLimit = CancellationLimit(weights);
        for (var i = 0; i < left.Count; i++)
        {
            var features = left.Get(i);
            var row = workspace.Slice(i * right.Count, right.Count);
            if (!TryFill(features, right, row))
            {
                (product[i], refine[i]) = meanOnly ? (0, CrossRefinement.Mean) : throw CovarianceOverflow();
                continue;
            }

            var largest = VectorKernels.MaxAbs(row);
            if (largest < minimumCrossMagnitude && LosesRange(features, right, row))
            {
                // Even one lost term can dominate the projection after the
                // triangular solve. A normal entry elsewhere in the row may
                // belong to an independent direction with zero weight.
                (product[i], refine[i]) = (0, CrossRefinement.Projection);
            }
            else if (largest == 0)
            {
                // No range was lost, so every covariance is zero.
                (product[i], refine[i]) = (0, CrossRefinement.None);
            }
            else if ((weights.TryDotFast(row, 1, out product[i])
                || (largest < Math.Min(1, minimumCrossMagnitude) && TryDotScaled(weights, row, out product[i])))
                && !HidesCancellation(features, right, weights, product[i], cancellationLimit))
            {
                refine[i] = CrossRefinement.None;
            }
            else
            {
                // A weight rounded away from zero can make even a single term
                // overflow. Let the fitted model retry before reporting overflow.
                var value = MultiplyExact(features, right, weights, weightPower, out var canceled);
                (product[i], refine[i]) = !double.IsFinite(value) ? (0, CrossRefinement.Mean)
                    : (value, canceled ? CrossRefinement.Mean : CrossRefinement.None);
            }
        }
    }

    // Multiplies a row whose product may be too small for a double. The entries must be below 1, and
    // normal or zero. Multiplying them by 2^512 and back is then exact.
    private static bool TryDotScaled(ScaledLinearSolution weights, Span<double> row, out double product)
    {
        PinnedPrimitives.Multiply(row, Math.ScaleB(1, CompensatedSum.ScaledPower), row);
        var succeeded = weights.TryDotFast(row, 1, out product);
        PinnedPrimitives.Multiply(row, Math.ScaleB(1, -CompensatedSum.ScaledPower), row);
        product = Math.ScaleB(product, -CompensatedSum.ScaledPower);
        return succeeded;
    }

    // Writes the covariances of one row of x with every row of y, in units of 2^-512. This keeps
    // covariances that are too small for a double. Stops at the first entry that is not finite. Reports
    // whether an entry can have lost digits because its terms cancel.
    internal bool TryCrossScaled(in ReadOnlyTensorSpan<double> x, int i, in ReadOnlyTensorSpan<double> y,
        Span<double> row, out bool canceled)
    {
        canceled = false;
        using var left = new MatrixLanes<double>(x, reread: false);
        using var right = new MatrixLanes<double>(y, reread: true);
        var features = left.Get(i);
        for (var j = 0; j < row.Length; j++)
        {
            // Keep the digits of a normal covariance, so that a query gets the same mean from every method.
            var other = right.Get(j);
            var covariance = Evaluate(features, other);
            row[j] = double.IsNormal(covariance) ? Math.ScaleB(covariance, CompensatedSum.ScaledPower)
                : EvaluateScaled(features, other);
            if (!double.IsFinite(row[j]))
            {
                return false;
            }

            canceled = canceled || Cancels(features, other, row[j]);
        }

        return true;
    }

    // Writes the covariances of one row with the leading rows of y, with the same bits as Evaluate. Returns false if
    // one is not finite, and can then leave other values in the rest of the destination.
    private protected virtual bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        for (var j = 0; j < row.Length; j++)
        {
            row[j] = Evaluate(x, y.Get(j));
            if (!double.IsFinite(row[j]))
            {
                return false;
            }
        }

        return true;
    }

    // Whether an entry is subnormal or has rounded to zero. A true zero, common with
    // sparse features, loses nothing.
    private bool LosesRange(ReadOnlySpan<double> x, in MatrixLanes<double> y, ReadOnlySpan<double> row)
    {
        for (var j = 0; j < row.Length; j++)
        {
            if (!double.IsNormal(row[j]) && (row[j] != 0 || !IsZero(x, y.Get(j))))
            {
                return true;
            }
        }

        return false;
    }

    // Terms that cancel within a covariance cannot matter to a product of at least this size.
    private double CancellationLimit(ScaledLinearSolution weights)
    {
        var maximum = MaximumCancelable;
        if (maximum == 0)
        {
            return 0;
        }

        // Weights with exponents always use exact arithmetic, so their values alone are enough.
        double limit = 0;
        for (var j = 0; j < weights.Length; j++)
        {
            limit += CancellationThreshold(weights.GetComponent(j).Value, maximum);
        }

        return limit;
    }

    // TryDotFast compares the product with the rounded covariances. If the terms of those already
    // canceled, their rounding errors can be larger than the product. Apply the same test to the terms.
    private bool HidesCancellation(ReadOnlySpan<double> x, in MatrixLanes<double> y, ScaledLinearSolution weights,
        double product, double limit)
    {
        if (Math.Abs(product) >= limit)
        {
            return false;
        }

        double threshold = 0;
        for (var j = 0; j < weights.Length; j++)
        {
            threshold += CancellationThreshold(weights.GetComponent(j).Value, Cancelable(x, y.Get(j)));
        }

        // If the threshold is not a number, use exact arithmetic.
        return !(Math.Abs(product) >= threshold);
    }

    // Returns |weight| × covariance × 2^-26. Scaling the sum instead could overflow first. Scaling the larger
    // factor keeps the digits of the smaller one.
    private static double CancellationThreshold(double weight, double covariance)
    {
        const double Scale = 1.0 / (1 << 26);
        weight = Math.Abs(weight);
        return weight > covariance ? weight * Scale * covariance : weight * (covariance * Scale);
    }

    // The least power p ≥ -1100 with every weight below 2^(p + 1). Smaller weights cannot
    // lift a lost part of a covariance into the range of a double.
    private static int WeightPower(ScaledLinearSolution weights)
    {
        var power = -1100;
        for (var j = 0; j < weights.Length; j++)
        {
            var (weight, exponent) = weights.GetComponent(j);
            if (weight != 0)
            {
                power = Math.Max(power, Math.ILogB(weight) + exponent);
            }
        }

        return power;
    }

    private double MultiplyExact(ReadOnlySpan<double> x, in MatrixLanes<double> y,
        ScaledLinearSolution weights, int weightPower, out bool canceled)
    {
        // Opposing terms can leave a mean smaller than the rounding error in
        // one covariance. Accumulate each expansion with its weight before rounding.
        // One precision for a whole row keeps differently rounded copies of the same
        // correlation from leaving a spurious residual after cancellation.
        var precisionPower = Math.Max(0, weightPower);
        var sum = new ExactProductSum();
        var magnitude = new ExactProductSum();
        for (var j = 0; j < weights.Length; j++)
        {
            var (weight, exponent) = weights.GetComponent(j);
            if (weight != 0)
            {
                var term = ExactCovariance(x, y.Get(j), precisionPower);
                term.Multiply(weight, exponent);
                sum.Add(term);
                magnitude.AddMagnitude(term);
            }
        }

        // Compare exponents to include scaled weights in the half-significand
        // cancellation test, even when the magnitudes would overflow.
        var power = magnitude.MagnitudeExponent;
        canceled = power != int.MinValue && sum.MagnitudeExponent <= power - 26;
        return sum.GetSum();
    }

    /// <summary>Writes one prior variance per row without constructing a square matrix.</summary>
    /// <exception cref="ArgumentException">The features are not a matrix with at least one column or are not all
    /// finite, or the destination has the wrong length or overlaps them.</exception>
    /// <exception cref="OverflowException">A variance exceeds the range of double precision. The destination may be
    /// partly written.</exception>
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
    internal double CovarianceResidual(in ReadOnlyTensorSpan<double> features, int firstRow, int secondRow,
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

    // Returns a covariance in units of 2^-512, for one below the normal range. It keeps the bits that Evaluate loses.
    internal virtual double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var covariance = ExactCovariance(x, y);
        covariance.Multiply(1, CompensatedSum.ScaledPower);
        return covariance.GetSum();
    }

    // Whether ExactCovariance gives zero. A sum may answer false when its terms cancel exactly.
    internal virtual bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y) => ExactCovariance(x, y).Sign == 0;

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

    private static void CheckLength(ReadOnlySpan<double> destination, int length)
    {
        if (destination.Length != length)
        {
            throw new ArgumentException($"Expected {length} destination elements.", nameof(destination));
        }
    }

    private static void ValidateCross(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        ReadOnlySpan<double> destination, ReadOnlySpan<double> product = default)
    {
        var length = checked(RowCount(x, nameof(x)) * RowCount(y, nameof(y)));
        if (x.Lengths[1] != y.Lengths[1])
        {
            throw new ArgumentException("Both inputs must have the same feature count.", nameof(y));
        }

        CheckLength(destination, length);
        Validate(x, nameof(x), destination, product);
        Validate(y, nameof(y), destination, product);
    }

    private static void ValidateProduct(in ReadOnlyTensorSpan<double> x, in ReadOnlyTensorSpan<double> y,
        ScaledLinearSolution weights, ReadOnlySpan<double> destination, ReadOnlySpan<double> product)
    {
        if (weights.Length != RowCount(y, nameof(y)))
        {
            throw new ArgumentException("Supply one weight per row of y.", nameof(weights));
        }

        if (product.Length != RowCount(x, nameof(x)) || product.Overlaps(destination))
        {
            throw new ArgumentException("Supply a disjoint output with one element per row of x.", nameof(product));
        }

        ValidateCross(x, y, destination, product);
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

    private static double CheckResult(double value) => double.IsFinite(value) ? value : throw CovarianceOverflow();

    private static OverflowException CovarianceOverflow() =>
        new("The covariance exceeded the range of double precision.");
}
