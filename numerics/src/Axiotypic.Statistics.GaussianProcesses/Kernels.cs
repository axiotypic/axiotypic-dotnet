// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Creates covariance functions for a Gaussian process with one or more input features.</summary>
/// <remarks>
/// A kernel describes how the values of a random function vary together before you observe any data.
/// Choose <see cref="Constant"/> for a shared offset, <see cref="Linear"/> for a trend, or
/// <see cref="SquaredExponential"/> for smooth variation with distance. Choose <see cref="Exponential"/> for
/// variation that can change direction abruptly. <see cref="Matern52"/> and <see cref="Matern32"/> lie between those
/// two, and the second is the rougher. Add kernels with <c>+</c> to combine independent contributions.
/// Multiply them with <c>*</c> to combine conditions, such as nearness in space and in time. Each variance parameter
/// is fixed when you create the kernel. Zero removes that contribution.
/// </remarks>
public static class Kernels
{
    /// <summary>Creates a kernel for a random offset shared by all inputs.</summary>
    /// <param name="variance">The variance of the offset, finite and nonnegative.</param>
    /// <returns>A kernel that gives <paramref name="variance"/> for every pair of rows.</returns>
    /// <remarks>One random offset shifts the entire function up or down. It contributes to every entry of
    /// the covariance matrix. Independent measurement errors contribute only to the diagonal.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The variance is not finite or is negative.</exception>
    public static Kernel Constant(double variance)
    {
        ValidateVariance(variance);
        return new AffineKernel(linearVariance: 0, constantVariance: variance);
    }

    /// <summary>Creates a kernel for a linear function with independent random slopes, one per feature.</summary>
    /// <param name="variance">The variance of each slope, finite and nonnegative.</param>
    /// <returns>A kernel that multiplies the dot product of the two rows by <paramref name="variance"/>.</returns>
    /// <remarks>
    /// <para>
    /// To take the dot product, multiply matching features and add the products. For rows [1, 2] and [3, −2]
    /// this gives 1 × 3 + 2 × (−2) = −1, so a positive slope variance gives a negative covariance.
    /// The variance at a single row is the slope variance times the sum of its squared features,
    /// so it is zero at the origin.
    /// </para>
    /// <para>
    /// The kernel uses the supplied features without subtracting their means. Center them first if you want the
    /// origin at the average row. Add a <see cref="Constant"/> kernel for an independent random intercept.
    /// The calculation compensates for rounding in products and sums.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The variance is not finite or is negative.</exception>
    public static Kernel Linear(double variance)
    {
        ValidateVariance(variance);
        return new AffineKernel(linearVariance: variance, constantVariance: 0);
    }

    /// <summary>Creates a squared exponential kernel for a smoothly varying function.</summary>
    /// <param name="variance">The variance of the function at each row, finite and nonnegative.
    /// Zero gives zero covariance for every pair.</param>
    /// <param name="lengthScale">A finite, positive distance ℓ shared by all features.</param>
    /// <returns>A kernel with covariance <c>variance × exp(−½(d/ℓ)²)</c>, where d is the Euclidean distance
    /// between the rows.</returns>
    /// <remarks>
    /// <para>
    /// Find d by squaring the differences between matching features, adding them and taking the square root.
    /// At one length scale apart the covariance is about 61% of the variance. Increasing the length scale
    /// makes the covariance fall more slowly. Put features with different units on a common scale first.
    /// </para>
    /// <para>
    /// Name both arguments, as in <c>Kernels.SquaredExponential(variance: 2, lengthScale: 3)</c>.
    /// The <see cref="StationaryCovariance"/> constructor takes the length scale first and requires positive variance.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The variance is not finite or is negative, or the length
    /// scale is not finite and positive.</exception>
    public static Kernel SquaredExponential(double variance, double lengthScale)
    {
        return OfDistance(variance, lengthScale, GaussianProcessKernel.SquaredExponential);
    }

    /// <summary>Creates a Matérn 5/2 kernel for a function with a smooth slope that is less regular than a squared exponential gives.</summary>
    /// <param name="variance">The variance of the function at each row, finite and nonnegative.
    /// Zero gives zero covariance for every pair.</param>
    /// <param name="lengthScale">A finite, positive distance ℓ shared by all features.</param>
    /// <returns>A kernel with covariance <c>variance × (1 + t + t²/3) × exp(−t)</c>, where <c>t = √5 d/ℓ</c> and d is the
    /// Euclidean distance between the rows.</returns>
    /// <remarks>
    /// <para>
    /// With probability one, a sample curve has a continuous slope and a continuous second derivative, but no third
    /// derivative. A curve from <see cref="SquaredExponential"/> has derivatives of every order.
    /// At one length scale apart the covariance is about 52% of the variance.
    /// </para>
    /// <para>
    /// Name both arguments, as in <c>Kernels.Matern52(variance: 2, lengthScale: 3)</c>.
    /// For a single input, <see cref="StationaryCovariance"/> with <see cref="GaussianProcessKernel.Matern52"/> gives the
    /// same covariance. Its constructor takes the length scale first.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The variance is not finite or is negative, or the length
    /// scale is not finite and positive.</exception>
    public static Kernel Matern52(double variance, double lengthScale)
    {
        return OfDistance(variance, lengthScale, GaussianProcessKernel.Matern52);
    }

    /// <summary>Creates a Matérn 3/2 kernel for a function whose slope can change abruptly.</summary>
    /// <param name="variance">The variance of the function at each row, finite and nonnegative.
    /// Zero gives zero covariance for every pair.</param>
    /// <param name="lengthScale">A finite, positive distance ℓ shared by all features.</param>
    /// <returns>A kernel with covariance <c>variance × (1 + t) × exp(−t)</c>, where <c>t = √3 d/ℓ</c> and d is the
    /// Euclidean distance between the rows.</returns>
    /// <remarks>
    /// <para>
    /// With probability one, a sample curve has a slope at every point and the slope is continuous. The slope itself is
    /// as rough as a curve from <see cref="Exponential"/>, so the curve has no second derivative. Choose
    /// <see cref="Matern52"/> for a smoother function.
    /// At one length scale apart the covariance is about 48% of the variance.
    /// </para>
    /// <para>
    /// Name both arguments, as in <c>Kernels.Matern32(variance: 2, lengthScale: 3)</c>.
    /// For a single input, <see cref="StationaryCovariance"/> with <see cref="GaussianProcessKernel.Matern32"/> gives the
    /// same covariance. Its constructor takes the length scale first.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The variance is not finite or is negative, or the length
    /// scale is not finite and positive.</exception>
    public static Kernel Matern32(double variance, double lengthScale)
    {
        return OfDistance(variance, lengthScale, GaussianProcessKernel.Matern32);
    }

    /// <summary>Creates an exponential kernel, also called Matérn 1/2, for a function with abrupt changes.</summary>
    /// <param name="variance">The variance of the function at each row, finite and nonnegative.
    /// Zero gives zero covariance for every pair.</param>
    /// <param name="lengthScale">A finite, positive distance ℓ shared by all features. The covariance falls by a
    /// factor of e over this distance.</param>
    /// <returns>A kernel with covariance <c>variance × exp(−d/ℓ)</c>, where d is the Euclidean distance between the
    /// rows.</returns>
    /// <remarks>
    /// With positive variance, the covariance has a cusp where two rows coincide. It has no derivative there with
    /// respect to a feature. A sample curve is almost surely continuous and nowhere differentiable.
    /// The derivatives with respect to both parameters exist at every distance.
    /// <para>
    /// Name both arguments, as in <c>Kernels.Exponential(variance: 2, lengthScale: 3)</c>.
    /// The <see cref="StationaryCovariance"/> constructor takes the length scale first.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The variance is not finite or is negative, or the length
    /// scale is not finite and positive.</exception>
    public static Kernel Exponential(double variance, double lengthScale)
    {
        return OfDistance(variance, lengthScale, GaussianProcessKernel.Exponential);
    }

    /// <summary>Adds two covariance functions on the same features.</summary>
    /// <param name="left">The first kernel.</param>
    /// <param name="right">The second kernel.</param>
    /// <returns>A kernel that adds the two covariances for each pair of rows, equivalent to <c>left + right</c>.</returns>
    /// <remarks>
    /// If two random functions are independent, the covariance of their sum is the sum of their covariances.
    /// For example, <c>Kernels.Constant(2) + Kernels.Linear(0.5)</c> gives 2 + 0.5 × x × y for scalar inputs x and y.
    /// Grouping nested sums differently leaves the result unchanged.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A kernel is null.</exception>
    /// <exception cref="ArgumentException">The kernels require incompatible features.</exception>
    public static Kernel Sum(Kernel left, Kernel right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left is AffineKernel first && right is AffineKernel second
            ? first.Combine(second) : CompositeKernel.Create(left, right, product: false);
    }

    /// <summary>Multiplies two covariance functions on the same features.</summary>
    /// <param name="left">The first kernel.</param>
    /// <param name="right">The second kernel.</param>
    /// <returns>A kernel that multiplies the two covariances for each pair of rows, equivalent to
    /// <c>left * right</c>.</returns>
    /// <remarks>
    /// Use <see cref="Kernel.OnColumns(ReadOnlySpan{int})"/> to multiply a covariance in space by one in time.
    /// For distance kernels, the product has high correlation only when both correlations are high. A linear kernel
    /// can give negative covariances. Two negative factors give a positive product.
    /// Grouping nested products differently leaves the result unchanged.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A kernel is null.</exception>
    /// <exception cref="ArgumentException">The kernels require incompatible features.</exception>
    public static Kernel Product(Kernel left, Kernel right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return CompositeKernel.Create(left, right, product: true);
    }

    // The covariance that uncertain coefficients add between two rows. The matrix is symmetric, in row-major order,
    // with the intercept first. Every row must have order - 1 features.
    internal static Kernel Trend(ReadOnlySpan<double> coefficientCovariance, int order) =>
        AffineKernel.OfCoefficients(coefficientCovariance, order);

    private static Kernel OfDistance(double variance, double lengthScale, GaussianProcessKernel family)
    {
        ValidateVariance(variance);
        LengthScaling.Validate(lengthScale);
        return variance == 0 ? new AffineKernel(0, 0) : new DistanceKernel(variance, lengthScale, family);
    }

    private static void ValidateVariance(double variance)
    {
        if (!double.IsFinite(variance) || variance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(variance), variance,
                "Variance must be finite and nonnegative.");
        }
    }
}
