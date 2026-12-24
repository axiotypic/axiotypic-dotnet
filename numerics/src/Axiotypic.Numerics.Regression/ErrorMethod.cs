// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>How to correct squared residuals in errors that allow for unequal variance.</summary>
/// <remarks>
/// A fit pulls itself toward each row, so residuals are smaller than the errors that they stand for. The pull is the
/// leverage h of the row, from 0 to 1. The corrections differ in how they allow for it. With many rows and no large
/// leverage they agree.
/// </remarks>
public enum LeverageCorrection
{
    /// <summary>No correction. The errors are too small on average.</summary>
    HC0,
    /// <summary>Multiplies every square by n / (n - p), for n rows and p coefficients. The default of Stata.</summary>
    HC1,
    /// <summary>Divides each square by 1 - h. The variance is then right on average if the true variances are equal.</summary>
    HC2,
    /// <summary>Divides each residual by 1 - h, which gives the error of predicting the row without using it.</summary>
    HC3,
}

/// <summary>A named way to estimate the standard errors of a fit. Pass it to <see cref="RegressionFit.WithErrors"/>.</summary>
/// <remarks>Without one, a fit uses its usual errors, which assume independent rows and the variance of the model.</remarks>
public abstract class ErrorMethod
{
    private protected ErrorMethod(string name) => Name = name;

    /// <summary>Gets the name, which every result of the method repeats.</summary>
    public string Name { get; }

    /// <summary>Allows each row to have a variance of its own. The rows must still be independent.</summary>
    /// <remarks>
    /// Tests use a t distribution with n - p degrees of freedom for a Gaussian fit, and a normal distribution for a
    /// logistic or Poisson fit. HC2 and HC3 are undefined for a row with a leverage of 1, and refuse it.
    /// </remarks>
    /// <param name="correction">The correction for leverage. The default, HC3, gives the widest intervals.</param>
    /// <exception cref="ArgumentOutOfRangeException">The correction is not a named one.</exception>
    public static ErrorMethod UnequalVariance(LeverageCorrection correction = LeverageCorrection.HC3) =>
        Enum.IsDefined(correction) ? new UnequalVarianceErrors(correction)
            : throw new ArgumentOutOfRangeException(nameof(correction), correction, "The correction is unknown.");

    /// <summary>Allows any dependence and any variances within a group of rows. The groups must be independent.</summary>
    /// <remarks>
    /// For G groups, the variance has the factor G / (G - 1), and (n - 1) / (n - p) as well for a Gaussian fit. Tests use
    /// a t distribution with G - 1 degrees of freedom, or n - p if that is fewer. With few groups, or groups of very
    /// different sizes, the intervals are still too short.
    /// </remarks>
    /// <param name="groups">The group of each training row. Declared groups with no row do not count.</param>
    public static ErrorMethod Groups(GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return new GroupErrors(groups.Codes.ToArray(), groups.Count);
    }

    /// <summary>Allows any dependence within the groups that a series of keys gives.</summary>
    /// <inheritdoc cref="Groups(GroupIndex)"/>
    /// <typeparam name="T">The type of a key.</typeparam>
    /// <param name="groups">The key of each training row. None may be missing.</param>
    /// <exception cref="ArgumentException">A key is missing.</exception>
    public static ErrorMethod Groups<T>(IReadOnlySeries<T> groups) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(groups);
        var name = string.IsNullOrWhiteSpace(groups.Name) ? "groups" : groups.Name;
        if (groups.IsCategorical)
        {
            return Groups(GroupIndex.Create(name, groups, levels: null));
        }

        // The order of the keys does not matter here, so a series need not declare them. A missing key fails below.
        var keys = new HashSet<T>(SeededEqualityComparer<T>.Instance ?? EqualityComparer<T>.Default);
        foreach (var key in groups.AsReadOnlySpan())
        {
            if (!CategorySet.IsMissing(key))
            {
                keys.Add(key);
            }
        }

        return Groups(GroupIndex.Create(name, groups, [.. keys]));
    }

    /// <inheritdoc/>
    public override string ToString() => Name;

    /// <summary>Gets the number of training rows that the method describes, or null if it describes none.</summary>
    internal virtual int? RowCount => null;

    /// <summary>Adds up the scores of the training rows into independent parts of the error.</summary>
    internal abstract ErrorParts GetParts(FitScores scores);

    /// <summary>Gets the reference distribution of a joint test of several restrictions.</summary>
    /// <returns>The denominator degrees of freedom, and the number that multiplies the mean square.</returns>
    internal virtual (int Denominator, double Scaling) GetJointReference(int degreesOfFreedom, int restrictions) =>
        (degreesOfFreedom, 1);

    private sealed class UnequalVarianceErrors(LeverageCorrection correction) : ErrorMethod(correction.ToString())
    {
        // sandwich warns from this leverage. Beyond it, half the digits of 1 - h are lost to rounding.
        private const double LargestLeverage = 1 - 1.4901161193847656e-8;

        internal override ErrorParts GetParts(FitScores scores)
        {
            var parts = scores.GetProducts();
            for (var i = 0; i < scores.Rows; i++)
            {
                var basis = scores.BasisRow(i);
                var leverage = TensorPrimitives.Dot(basis, basis);
                if (correction >= LeverageCorrection.HC2 && leverage > LargestLeverage)
                {
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                        $"{Name} divides by zero at row {i}, because its leverage is 1. The fit always passes through this row, so its error cannot be estimated. Remove the row and the coefficient that only it determines."));
                }

                var factor = correction switch
                {
                    LeverageCorrection.HC0 => 1,
                    LeverageCorrection.HC1 => Math.Sqrt((double)scores.Rows / scores.DegreesOfFreedom),
                    LeverageCorrection.HC2 => 1 / Math.Sqrt(1 - leverage),
                    _ => 1 / (1 - leverage),
                };
                var part = parts.AsSpan(i * scores.Rank, scores.Rank);
                TensorPrimitives.Multiply(part, factor, part);
            }

            return new(parts, scores.IsGaussian ? scores.DegreesOfFreedom : null);
        }
    }

    private sealed class GroupErrors(int[] codes, int declared) : ErrorMethod("Groups")
    {
        internal override int? RowCount => codes.Length;

        internal override ErrorParts GetParts(FitScores scores)
        {
            var count = codes.Distinct().Count();
            if (count < 2)
            {
                throw new InvalidOperationException("Errors for groups need at least two groups with rows.");
            }

            var p = scores.Rank;
            var products = scores.GetProducts();
            var parts = new double[checked(declared * p)];
            for (var i = 0; i < codes.Length; i++)
            {
                var part = parts.AsSpan(codes[i] * p, p);
                TensorPrimitives.Add(part, products.AsSpan(i * p, p), part);
            }

            var factor = (double)count / (count - 1);
            if (scores.IsGaussian)
            {
                factor *= (scores.Rows - 1.0) / scores.DegreesOfFreedom;
            }

            TensorPrimitives.Multiply(parts, Math.Sqrt(factor), parts);
            return new(parts, Math.Min(count - 1, scores.DegreesOfFreedom));
        }
    }
}

/// <summary>The training rows of a fit in orthonormal coordinates, with their standardized residuals.</summary>
internal sealed class FitScores
{
    private readonly double[] _basis;
    private readonly double[] _residuals;

    internal FitScores(RegressionFit fit)
    {
        Rows = fit.ObservationCount;
        Rank = fit.Rank;
        IsGaussian = fit is GaussianFit;
        if (DegreesOfFreedom == 0)
        {
            throw new InvalidOperationException("Standard errors from residuals need more rows than coefficients.");
        }

        _basis = new double[checked(Rows * Rank)];
        _residuals = new double[Rows];
        fit.GetScores(_basis, _residuals);
    }

    internal int Rows { get; }
    internal int Rank { get; }
    internal int DegreesOfFreedom => Rows - Rank;
    internal bool IsGaussian { get; }

    internal ReadOnlySpan<double> BasisRow(int row) => _basis.AsSpan(row * Rank, Rank);

    /// <summary>Multiplies each row of the basis by its residual.</summary>
    internal double[] GetProducts()
    {
        var products = new double[_basis.Length];
        for (var i = 0; i < Rows; i++)
        {
            TensorPrimitives.Multiply(BasisRow(i), _residuals[i], products.AsSpan(i * Rank, Rank));
        }

        return products;
    }
}

/// <summary>A matrix M, with a column for each coefficient. The covariance is F Mᵀ M Fᵀ, where F is the fit's factor.</summary>
/// <param name="Values">The matrix by rows.</param>
/// <param name="DegreesOfFreedom">The degrees of freedom of a t test, or null for a normal distribution.</param>
internal sealed record ErrorParts(double[] Values, int? DegreesOfFreedom);
