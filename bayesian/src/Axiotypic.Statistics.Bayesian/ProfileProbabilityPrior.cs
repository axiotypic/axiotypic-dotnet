// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent beta priors for the probability of success at a few chosen profiles.</summary>
/// <remarks>
/// A profile is one set of predictor values, such as a launch at 55 °F. People can often judge the probability of success
/// for a profile more easily than a coefficient on the log odds scale. Choose one profile per coefficient. The
/// encoded rows must be linearly independent, so each adds information about a different combination of coefficients.
/// For example, a line with an intercept and slope needs two distinct predictor values. Use
/// <see cref="InducedPrior.Logit"/>, <see cref="InducedPrior.Probit"/> or <see cref="InducedPrior.Cloglog"/> to turn these
/// beliefs into a prior for a regression with that link.
/// </remarks>
public sealed class ProfileProbabilityPrior
{
    // The same limit as for the rank of a regression design. Rounding in the encoding of a row is about 1e-16.
    private const double RankTolerance = 1e-13;

    private readonly LuFactorization _factors;
    private readonly int[] _shifts;

    private ProfileProbabilityPrior(DesignMatrix anchors, BetaDistribution[] probabilities)
    {
        Anchors = anchors;
        Probabilities = Array.AsReadOnly(probabilities);

        // Units such as grams or tonnes must not decide the rank. Powers of two put the largest entry of each column between
        // 1 and 2 without rounding.
        var order = probabilities.Length;
        var scaled = new double[order * order];
        anchors.AsTensorSpan().FlattenTo(scaled);
        _shifts = new int[order];
        for (var j = 0; j < order; j++)
        {
            _shifts[j] = Rescale(scaled, j, order);
        }

        var matrix = new ReadOnlyTensorSpan<double>(scaled, [order, order]);
        var sizes = SvdFactorization.ComputeSingularValues(matrix);
        if (!(sizes[^1] > RankTolerance * sizes[0]))
        {
            throw new ArgumentException($"Profile {FindDependent(scaled, order)} repeats what the other profiles say about " +
                "the coefficients. Choose profiles whose design rows are linearly independent.", nameof(anchors));
        }

        _factors = LuFactorization.Create(matrix);
        var upper = _factors.GetU();
        for (var i = 0; i < order; i++)
        {
            LogDeterminant += Math.Log(Math.Abs(upper[i, i])) + (_shifts[i] * Math.Log(2));
        }
    }

    /// <summary>Gets the encoded profiles, with one row per profile.</summary>
    public DesignMatrix Anchors { get; }

    /// <summary>Gets the prior for the probability of success at each profile, in row order.</summary>
    public IReadOnlyList<BetaDistribution> Probabilities { get; }

    /// <summary>Gets the logarithm of the size of the determinant of the anchors.</summary>
    internal double LogDeterminant { get; }

    /// <summary>Sets a prior for the probability of success at each of several profiles.</summary>
    /// <remarks>
    /// Choose profiles that are far enough apart for your beliefs about them to be nearly independent, because the prior
    /// treats them as independent. If two are close, learning one probability would change your mind about the other, and
    /// this prior would allow a larger difference between them than you believe.
    /// </remarks>
    /// <param name="anchors">
    /// The profiles, with one row for each coefficient. Encode them with the schema of the observations, for example with
    /// <see cref="DesignSchema.Transform(DataFrames.IReadOnlyDataFrame)"/>. The rows must be linearly independent.
    /// </param>
    /// <param name="probabilities">
    /// The prior for each profile, in row order. <see cref="BetaElicitation"/> finds one from quantiles.
    /// </param>
    /// <exception cref="ArgumentNullException">The anchors or a prior is null.</exception>
    /// <exception cref="ArgumentException">
    /// The number of profiles or priors differs from the number of coefficients, an anchor is missing or not finite, or
    /// the rows are linearly dependent.
    /// </exception>
    public static ProfileProbabilityPrior Create(DesignMatrix anchors, params ReadOnlySpan<BetaDistribution> probabilities)
    {
        ArgumentNullException.ThrowIfNull(anchors);
        Functions.CheckMissing(anchors.Missing, nameof(anchors));
        if (anchors.RowCount != anchors.ColumnCount)
        {
            throw new ArgumentException($"Supply one profile for each of the {anchors.ColumnCount} coefficients, not " +
                $"{anchors.RowCount}.", nameof(anchors));
        }

        if (probabilities.Length != anchors.RowCount)
        {
            throw new ArgumentException($"Supply one prior for each of the {anchors.RowCount} profiles, not " +
                $"{probabilities.Length}.", nameof(probabilities));
        }

        for (var i = 0; i < probabilities.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(probabilities[i], nameof(probabilities));
            if (!Numerics.VectorKernels.AllFinite(anchors.RowSpan(i)))
            {
                throw new ArgumentException($"Profile {i} has a value that is not finite.", nameof(anchors));
            }
        }

        return new ProfileProbabilityPrior(anchors, probabilities.ToArray());
    }

    /// <summary>Finds the coefficients that give a linear predictor at each profile.</summary>
    /// <exception cref="ArithmeticException">A coefficient is not finite.</exception>
    internal void Solve(ReadOnlySpan<double> predictors, Span<double> coefficients)
    {
        _factors.Solve(predictors, coefficients);
        for (var j = 0; j < coefficients.Length; j++)
        {
            coefficients[j] = Math.ScaleB(coefficients[j], -_shifts[j]);
            if (!double.IsFinite(coefficients[j]))
            {
                throw new ArithmeticException($"Coefficient {j} is not finite.");
            }
        }
    }

    // Divides a column by the power of two that is just below its largest entry, and returns the exponent.
    private static int Rescale(double[] values, int column, int order)
    {
        var largest = 0.0;
        for (var i = column; i < values.Length; i += order)
        {
            largest = Math.Max(largest, Math.Abs(values[i]));
        }

        if (largest == 0)
        {
            return 0;
        }

        var shift = Math.ILogB(largest);
        for (var i = column; i < values.Length; i += order)
        {
            values[i] = Math.ScaleB(values[i], -shift);
        }

        return shift;
    }

    // Pivoting takes the profile that adds most at each step, so the last one is a combination of the others.
    private static int FindDependent(double[] rows, int order)
    {
        var columns = new double[rows.Length];
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                columns[(j * order) + i] = rows[(i * order) + j];
            }
        }

        var factors = QrFactorization.Create(new ReadOnlyTensorSpan<double>(columns, [order, order]), pivotColumns: true);
        return factors.ColumnPermutation[^1];
    }
}
