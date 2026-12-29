// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>A named way to estimate the standard errors of a fit. Pass it to <see cref="RegressionFit.WithErrors"/>.</summary>
/// <remarks>
/// <para>
/// A standard error estimates how much a coefficient would vary over repeated samples. Choose a method
/// according to which observations can vary together. All methods keep the fitted coefficients. None
/// can correct a poorly specified mean.
/// </para>
/// Without one, a fit uses its usual errors, which assume independent rows and the variance of the model.</remarks>
public abstract class ErrorMethod
{
    private protected ErrorMethod(string name) => Name = name;

    /// <summary>Gets the name, which every result of the method repeats.</summary>
    public string Name { get; }

    /// <summary>Allows each row to have a variance of its own. The rows must still be independent.</summary>
    /// <remarks>
    /// <para>
    /// Use this method when observations are independent but some are more variable than the model allows.
    /// The corrections account for how strongly each row influences its own fitted value. Here n counts rows
    /// and p counts fitted coefficients.
    /// </para>
    /// <para>
    /// Tests use a t distribution with n - p degrees of freedom for a Gaussian fit, and a normal distribution for a
    /// logistic or Poisson fit. HC2 and HC3 are undefined for a leverage of 1. They refuse rows within about
    /// 1.5e-8 of that limit because rounding can hide a leverage of 1.
    /// </para>
    /// <para>
    /// See <see href="https://doi.org/10.18637/jss.v011.i10">Zeileis (2004)</see> for a Gaussian fit and section 4.2 of
    /// <see href="https://doi.org/10.18637/jss.v016.i09">Zeileis (2006)</see> for a logistic or Poisson fit.
    /// </para>
    /// </remarks>
    /// <param name="correction">The correction for leverage. The default, HC3, usually gives the widest intervals.</param>
    /// <exception cref="ArgumentOutOfRangeException">The correction is not a named one.</exception>
    public static ErrorMethod UnequalVariance(LeverageCorrection correction = LeverageCorrection.HC3) =>
        Enum.IsDefined(correction) ? new UnequalVarianceErrors(correction)
            : throw new ArgumentOutOfRangeException(nameof(correction), correction, "The correction is unknown.");

    /// <summary>Allows any dependence and any variances within a group of rows. The groups must be independent.</summary>
    /// <remarks>
    /// <para>
    /// For repeated measurements on the same person, assign that person's rows to one group. Contributions
    /// from those rows are added before measuring variation between people. The fit needs at least two
    /// observed groups and more rows (n) than coefficients (p).
    /// </para>
    /// <para>
    /// For G groups, the variance has the factor G / (G - 1), and (n - 1) / (n - p) as well for a Gaussian fit. Tests use
    /// a t distribution with G - 1 degrees of freedom, or n - p if that is fewer. With few groups, or groups of very
    /// different sizes, the intervals can still be too short.
    /// </para>
    /// <para>
    /// See <see href="https://doi.org/10.3368/jhr.50.2.317">Cameron and Miller (2015)</see>, and section 3.2 of
    /// <see href="https://doi.org/10.18637/jss.v095.i01">Zeileis, Köll and Graham (2020)</see> for a logistic or Poisson
    /// fit.
    /// </para>
    /// </remarks>
    /// <param name="groups">The group of each training row. Declared groups with no row do not count.</param>
    public static ErrorMethod Groups(GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return new GroupErrors(groups.Codes);
    }

    /// <summary>Allows any dependence within the groups that a series of keys gives.</summary>
    /// <typeparam name="T">The type of a key.</typeparam>
    /// <param name="groups">The key of each training row. None may be missing.</param>
    /// <exception cref="ArgumentException">A key is missing.</exception>
    /// <inheritdoc cref="Groups(GroupIndex)"/>
    public static ErrorMethod Groups<T>(IReadOnlySeries<T> groups) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(groups);
        var name = string.IsNullOrWhiteSpace(groups.Name) ? "groups" : groups.Name;

        // The order of the keys does not matter here, so a set of categories needs none, and a series need not declare
        // its keys. A missing key fails below.
        if (groups.IsCategorical && groups.Categories is IReadOnlyCategorySet<T> categories)
        {
            return Groups(GroupIndex.Create(name, groups, [.. categories]));
        }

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

    /// <summary>Gets what the method allows and assumes, to follow the words "standard errors, which".</summary>
    internal abstract string Assumptions { get; }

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

        internal override string Assumptions => "allow each row a variance of its own and assume independent rows";

        internal override ErrorParts GetParts(FitScores scores)
        {
            var parts = scores.GetProducts();
            var factors = new double[scores.Rows];
            var largest = 0.0;
            for (var i = 0; i < scores.Rows; i++)
            {
                var leverage = scores.Leverage[i];
                if (correction >= LeverageCorrection.HC2 && leverage > LargestLeverage)
                {
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                        $"{Name} divides by zero at row {i}, because its leverage is 1. The fit always passes through this row, so its error cannot be estimated. Remove the row and the coefficient that only it determines."));
                }

                factors[i] = correction switch
                {
                    LeverageCorrection.HC0 => 1,
                    LeverageCorrection.HC1 => Math.Sqrt((double)scores.Rows / scores.DegreesOfFreedom),
                    LeverageCorrection.HC2 => 1 / Math.Sqrt(1 - leverage),
                    _ => 1 / (1 - leverage),
                };
                var part = parts.AsSpan(i * scores.Rank, scores.Rank);
                PinnedPrimitives.Multiply(part, factors[i], part);

                // If the fitted values move by a length of one, the residual of a row moves by at most the root of its
                // leverage. A residual near zero is then divided by a number near zero, and so is its rounding.
                factors[i] *= Math.Sqrt(leverage);
                largest = Math.Max(largest, factors[i]);
            }

            // Count fits do not check the movement.
            return scores.IsGaussian ? new(parts, scores.DegreesOfFreedom, largest > 1 ? scores.Multiply(factors) : null)
                : new(parts, null);
        }
    }

    private sealed class GroupErrors : ErrorMethod
    {
        private readonly int[] _groups;
        private readonly int _count;

        internal GroupErrors(ReadOnlySpan<int> codes) : base("Groups")
        {
            // Number the groups that have rows. The caller can declare far more than those.
            var positions = new Dictionary<int, int>();
            _groups = new int[codes.Length];
            for (var i = 0; i < codes.Length; i++)
            {
                if (!positions.TryGetValue(codes[i], out var position))
                {
                    position = positions.Count;
                    positions.Add(codes[i], position);
                }

                _groups[i] = position;
            }

            _count = positions.Count;
        }

        internal override string Assumptions => "allow any dependence within a group of rows and assume independent groups";

        internal override int? RowCount => _groups.Length;

        internal override ErrorParts GetParts(FitScores scores)
        {
            if (_count < 2)
            {
                throw new InvalidOperationException("Errors for groups need at least two groups with rows.");
            }

            var p = scores.Rank;
            var products = scores.GetProducts();
            var parts = new double[checked(_count * p)];
            for (var i = 0; i < _groups.Length; i++)
            {
                var part = parts.AsSpan(_groups[i] * p, p);
                PinnedPrimitives.Add(part, products.AsSpan(i * p, p), part);
            }

            var factor = (double)_count / (_count - 1);
            if (scores.IsGaussian)
            {
                factor *= (scores.Rows - 1.0) / scores.DegreesOfFreedom;
            }

            PinnedPrimitives.Multiply(parts, Math.Sqrt(factor), parts);
            return new(parts, Math.Min(_count - 1, scores.DegreesOfFreedom));
        }
    }
}

/// <summary>The training rows of a fit in the coordinates of its covariance factor, with their scores.</summary>
internal sealed class FitScores
{
    private readonly double[] _rows;
    private readonly double[] _scores;
    private readonly double[] _sizes;
    private readonly double[] _leverage;

    internal FitScores(RegressionFit fit)
    {
        Rows = fit.ObservationCount;
        Rank = fit.Rank;
        IsGaussian = fit is GaussianFit;
        if (DegreesOfFreedom == 0)
        {
            throw new InvalidOperationException("Standard errors from residuals need more rows than coefficients.");
        }

        _rows = new double[checked(Rows * Rank)];
        _scores = new double[Rows];
        _sizes = new double[Rows];
        _leverage = new double[Rows];
        fit.GetScores(_rows, _scores, _sizes, _leverage);
    }

    internal int Rows { get; }
    internal int Rank { get; }
    internal int DegreesOfFreedom => Rows - Rank;
    internal bool IsGaussian { get; }

    internal ReadOnlySpan<double> Leverage => _leverage;

    /// <summary>Multiplies each row by its score.</summary>
    internal double[] GetProducts() => Multiply(_scores);

    /// <summary>Multiplies each row by the size of the numbers that its score is the difference of.</summary>
    internal double[] GetSizes() => Multiply(_sizes);

    /// <summary>Multiplies each row by a number of its own.</summary>
    internal double[] Multiply(double[] factors)
    {
        var products = new double[_rows.Length];
        for (var i = 0; i < Rows; i++)
        {
            PinnedPrimitives.Multiply(_rows.AsSpan(i * Rank, Rank), factors[i], products.AsSpan(i * Rank, Rank));
        }

        return products;
    }
}

/// <summary>Finds how small an error can be before rounding is all that is left of it.</summary>
/// <remarks>
/// The limit depends on the rows that a linear function uses. Other rows can have a far larger variance, so the usual
/// error, which pools them all, says nothing about it.
/// </remarks>
internal sealed class RoundingLimit
{
    private readonly int _rank;
    private readonly double[] _products;
    private readonly double[] _sizes;
    private readonly double[] _sum;
    private readonly double _factor;

    internal RoundingLimit(FitScores scores)
    {
        _rank = scores.Rank;
        var products = scores.GetProducts();
        _sum = new double[_rank];
        for (var i = 0; i < scores.Rows; i++)
        {
            PinnedPrimitives.Add(_sum, products.AsSpan(i * _rank, _rank), _sum);
        }

        _products = Triangle(products, _rank);
        _sizes = Triangle(scores.GetSizes(), _rank);

        // A method can multiply rounding by about the square root of n / (n - p). Ten leaves some room.
        _factor = 10 * Math.Sqrt((double)scores.Rows / scores.DegreesOfFreedom);
    }

    /// <summary>Gets the largest error that rounding could leave of an error of zero.</summary>
    /// <param name="factor">The factor that the fit writes for the linear function.</param>
    internal double Get(ReadOnlySpan<double> factor)
    {
        // The scores of a fit add up to zero in every coordinate, so what is left of the sum is rounding, or the
        // distance to the maximum of a count model.
        var sum = 0.0;
        for (var j = 0; j < _rank; j++)
        {
            sum += Math.Abs(factor[j] * _sum[j]);
        }

        // Scores that cancel leave a part of their own size, and each score has the rounding error of its two terms.
        // The last limit is for the triangles, which mix the coordinates.
        var cancelled = 1e-10 * Length(_products, factor);
        var rounded = 16 * DoubleConstants.MachineEpsilon * Length(_sizes, factor);
        var mixed = 64 * DoubleConstants.MachineEpsilon * RobustInference.Length(factor);
        return Math.Max(Math.Max(_factor * sum, cancelled), Math.Max(rounded, mixed));
    }

    /// <summary>Replaces a matrix by a triangle that gives every product with a vector the same length.</summary>
    internal static double[] Triangle(double[] matrix, int columns)
    {
        var rows = matrix.Length / columns;
        return rows <= columns
            ? matrix : QrFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [rows, columns])).CopyR();
    }

    private static double Length(double[] matrix, ReadOnlySpan<double> vector)
    {
        var length = 0.0;
        for (var k = 0; k < matrix.Length; k += vector.Length)
        {
            length = double.Hypot(length, PinnedPrimitives.Dot(matrix.AsSpan(k, vector.Length), vector));
        }

        return length;
    }
}

/// <summary>A matrix M, with a column for each coefficient. The covariance is F Mᵀ M Fᵀ, where F is the fit's factor.</summary>
/// <param name="Values">The matrix by rows.</param>
/// <param name="DegreesOfFreedom">The degrees of freedom of a t test, or null for a normal distribution.</param>
/// <param name="Movements">Another matrix by rows, or null. Suppose that rounding moves the fitted values by a length of one,
/// in residual standard deviations. The error F Mᵀ then moves by at most the length of F times this matrix, or by about the
/// length of F if there is none.</param>
internal sealed record ErrorParts(double[] Values, int? DegreesOfFreedom, double[]? Movements = null);
