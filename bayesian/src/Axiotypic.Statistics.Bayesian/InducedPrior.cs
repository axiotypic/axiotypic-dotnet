// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The joint prior for the coefficients that follows from priors for probabilities.</summary>
/// <remarks>
/// <para>
/// Each profile x has a linear predictor xᵀβ, and the link turns it into a probability. Drawing the probabilities and
/// solving for β gives a draw from this prior. The coefficients are correlated even though the probabilities are
/// independent. The same probabilities give a different prior for each link.
/// </para>
/// <para>
/// Pass this to <see cref="Model.Coefficients(string, InducedPrior)"/> to use it in a model.
/// </para>
/// </remarks>
public sealed class InducedPrior
{
    private readonly double[] _alpha;
    private readonly double[] _beta;

    private InducedPrior(ProfileProbabilityPrior prior)
    {
        ProbabilityPrior = prior;
        _alpha = [.. prior.Probabilities.Select(probability => probability.Alpha)];
        _beta = [.. prior.Probabilities.Select(probability => probability.Beta)];
    }

    /// <summary>Gets the profiles and the priors for their probabilities.</summary>
    public ProfileProbabilityPrior ProbabilityPrior { get; }

    /// <summary>Uses the log odds of each probability as its linear predictor.</summary>
    /// <remarks>
    /// Let η be the linear predictor of a profile with a Beta(a, b) prior. The change of variables turns the density of the
    /// probability into p^a (1 − p)^b / B(a, b), with p = 1 / (1 + exp(−η)). As a function of β this has the form of a
    /// binomial likelihood with a successes and b failures at that profile, where a and b can be fractions. Another link
    /// has another change of variables, so this shortcut is exact for log odds only.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    public static InducedPrior Logit(ProfileProbabilityPrior prior)
    {
        ArgumentNullException.ThrowIfNull(prior);
        return new InducedPrior(prior);
    }

    /// <summary>Finds the coefficients that give a probability at each profile.</summary>
    /// <param name="probabilities">One probability per profile, in row order.</param>
    /// <returns>The coefficients, in the order of the design columns.</returns>
    /// <exception cref="ArgumentException">The number of probabilities differs from the number of profiles.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A probability is not between 0 and 1.</exception>
    /// <exception cref="ArithmeticException">A coefficient is not finite.</exception>
    public double[] Solve(ReadOnlySpan<double> probabilities)
    {
        CheckLength(probabilities, nameof(probabilities));
        var values = new double[probabilities.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = probabilities[i] is > 0 and < 1
                ? VariableDraws.LogOdds(probabilities[i])
                : throw new ArgumentOutOfRangeException(nameof(probabilities), probabilities[i],
                    $"The probability at profile {i} must be between 0 and 1.");
        }

        ProbabilityPrior.Solve(values, values);
        return values;
    }

    /// <summary>Gets the logarithm of the joint density of the coefficients.</summary>
    /// <remarks>
    /// It includes every constant, so the density integrates to one. For anchors H it is ln |det H| plus the sum of
    /// a ln p + b ln(1 − p) − ln B(a, b) over the profiles.
    /// </remarks>
    /// <param name="coefficients">The coefficients, in the order of the design columns.</param>
    /// <exception cref="ArgumentException">There is not one finite value for each coefficient.</exception>
    public double LogDensity(ReadOnlySpan<double> coefficients)
    {
        CheckLength(coefficients, nameof(coefficients));
        if (!Numerics.VectorKernels.AllFinite(coefficients))
        {
            throw new ArgumentException("The coefficients must be finite.", nameof(coefficients));
        }

        var predictors = new double[coefficients.Length];
        for (var i = 0; i < predictors.Length; i++)
        {
            var row = ProbabilityPrior.Anchors.RowSpan(i);
            for (var j = 0; j < row.Length; j++)
            {
                predictors[i] = Math.FusedMultiplyAdd(row[j], coefficients[j], predictors[i]);
            }
        }

        BetaKernels.LogDensity(predictors, _alpha, _beta, predictors);
        return predictors.Sum() + ProbabilityPrior.LogDeterminant;
    }

    /// <summary>Gets the same log density as a calculation.</summary>
    internal Expr LogDensity(Expr coefficients)
    {
        var predictors = Functions.Dot(ProbabilityPrior.Anchors.AsTensorSpan(), coefficients);
        var terms = Beta.LogOddsTerms(predictors, Expr.Constant(_alpha), Expr.Constant(_beta));
        return Functions.Sum(terms) + ProbabilityPrior.LogDeterminant;
    }

    internal void Draw(Span<double> coefficients, IRandomSource rng)
    {
        // Keep the log odds, because a probability can round to 0 or 1.
        for (var i = 0; i < coefficients.Length; i++)
        {
            coefficients[i] = rng.NextBetaLogit(_alpha[i], _beta[i]);
        }

        ProbabilityPrior.Solve(coefficients, coefficients);
    }

    private void CheckLength(ReadOnlySpan<double> values, string name)
    {
        if (values.Length != _alpha.Length)
        {
            throw new ArgumentException($"Supply {_alpha.Length} values, not {values.Length}.", name);
        }
    }
}
