// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The joint prior for the coefficients that follows from priors for probabilities.</summary>
/// <remarks>
/// <para>
/// For each profile x, the link converts its success probability to the linear predictor xᵀβ. For example,
/// the logit link gives the log odds. Draw a probability for each profile and solve the resulting equations
/// for β to get a draw from this prior. Even independent probabilities can give correlated coefficients.
/// </para>
/// <para>
/// Choose the link of your model: <see cref="Logit"/>, <see cref="Probit"/> or <see cref="Cloglog"/>. The probabilities at
/// the profiles have the same prior whichever you choose, but the coefficients do not. Models with different links
/// then start from the same beliefs at the profiles, so their evidence can be compared. If the model uses another link
/// than its prior, the probabilities no longer have the stated priors.
/// </para>
/// <para>
/// Pass this to <see cref="Model.Coefficients(string, InducedPrior)"/> to use it in a model.
/// </para>
/// </remarks>
/// <example>
/// At x = 0 and x = 1, suppose the probabilities are 0.25 and 0.75. Their log odds are −ln(3) and ln(3).
/// The intercept is the first log odds and the slope is the difference, 2 ln(3). <see cref="Solve"/> uses
/// the supplied probabilities. <see cref="Model.Coefficients(string, InducedPrior)"/> uses their full priors.
/// <code language="csharp">
/// using System;
/// using Axiotypic.Statistics.Bayesian;
/// using Axiotypic.Statistics.Distributions;
/// using Axiotypic.Statistics.Modeling;
///
/// var rows = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1]).Build();
/// var profiles = ProfileProbabilityPrior.Create(rows, new BetaDistribution(1, 3), new BetaDistribution(3, 1));
/// var prior = InducedPrior.Logit(profiles);
/// var coefficients = prior.Solve([0.25, 0.75]);
/// var model = new Model();
/// var beta = model.Coefficients("beta", prior);
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
/// open Axiotypic.Statistics.Distributions
/// open Axiotypic.Statistics.Modeling
///
/// let rows = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.; 1. |]).Build()
/// let priors = [| BetaDistribution(1., 3.); BetaDistribution(3., 1.) |]
/// let profiles = ProfileProbabilityPrior.Create(rows, ReadOnlySpan priors)
/// let prior = InducedPrior.Logit(profiles)
/// let coefficients = prior.Solve(ReadOnlySpan [| 0.25; 0.75 |])
/// let model = Model()
/// let beta = model.Coefficients("beta", prior)
/// </code>
/// </example>
public sealed class InducedPrior
{
    private readonly Scale _scale;
    private readonly double[] _alpha;
    private readonly double[] _beta;

    private InducedPrior(ProfileProbabilityPrior prior, Scale scale)
    {
        ArgumentNullException.ThrowIfNull(prior);
        ProbabilityPrior = prior;
        _scale = scale;
        _alpha = [.. prior.Probabilities.Select(probability => probability.Alpha)];
        _beta = [.. prior.Probabilities.Select(probability => probability.Beta)];
    }

    /// <summary>Gets the profiles and the priors for their probabilities.</summary>
    public ProfileProbabilityPrior ProbabilityPrior { get; }

    /// <summary>Uses the log odds of each probability as its linear predictor.</summary>
    /// <remarks>
    /// Let η be the log odds and p = 1 / (1 + exp(−η)). To get the density of η, multiply the Beta(a, b) density
    /// of p by the derivative dp/dη = p(1 − p). This gives p^a (1 − p)^b / B(a, b), where B is the beta function
    /// that normalizes the density. As a function of the coefficients this has the form of a
    /// binomial likelihood with a successes and b failures at that profile, where a and b can be fractions. Another link
    /// has another change of variables, so this shortcut is exact for log odds only.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    public static InducedPrior Logit(ProfileProbabilityPrior prior) => new(prior, Scale.LogOdds);

    /// <summary>Uses the standard normal quantile of each probability as its linear predictor.</summary>
    /// <remarks>
    /// Let η be the predictor and p = Φ(η), where Φ is the standard normal distribution function. The derivative dp/dη is
    /// the standard normal density φ(η). So the density of η is p^(a − 1) (1 − p)^(b − 1) φ(η) / B(a, b), where B is the
    /// beta function. In the model, use <see cref="Functions.Phi"/> to turn the predictor into a probability.
    /// </remarks>
    /// <example>
    /// The chance of trouble at 55 and 75 °F has a prior at each temperature. Fit a probit line to six launches.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Distributions;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// double[] degrees = [53, 58, 66, 70, 75, 79];
    /// var design = new DesignMatrixBuilder().Intercept().Continuous&lt;double>("degrees", degrees, Center.At(65)).Build();
    /// ReadOnlyDataFrame profiles = [ReadOnlySeries.Create([55d, 75], name: "degrees")];
    /// var chances = ProfileProbabilityPrior.Create(design.Schema.Transform(profiles),
    ///     new BetaDistribution(3, 1), new BetaDistribution(1, 3));
    ///
    /// var model = new Model();
    /// var beta = model.Coefficients("beta", InducedPrior.Probit(chances));
    /// var p = Functions.Phi(Functions.Dot(design, beta));
    /// model.Observe("trouble", new Binomial(p), Response.Binomial([1, 1, 0, 1, 0, 0], 1));
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Distributions
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let degrees = [| 53.; 58.; 66.; 70.; 75.; 79. |]
    /// let design = DesignMatrixBuilder().Intercept().Continuous&lt;float>("degrees", degrees, Center.At 65.).Build()
    /// let profiles = DataFrame()
    /// profiles.Add(Series.Create([| 55.; 75. |], name = "degrees"))
    /// let priors = [| BetaDistribution(3., 1.); BetaDistribution(1., 3.) |]
    /// let chances = ProfileProbabilityPrior.Create(design.Schema.Transform profiles, ReadOnlySpan priors)
    ///
    /// let model = Model()
    /// let beta = model.Coefficients("beta", InducedPrior.Probit chances)
    /// let p = Functions.Phi(Functions.Dot(design, beta))
    /// model.Observe("trouble", Binomial(p), Response.Binomial(ReadOnlySpan&lt;int> [| 1; 1; 0; 1; 0; 0 |], 1))
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    public static InducedPrior Probit(ProfileProbabilityPrior prior) => new(prior, Scale.Probit);

    /// <summary>Uses the complementary log-log of each probability, ln(−ln(1 − p)), as its linear predictor.</summary>
    /// <remarks>
    /// Let η be the predictor and p = 1 − exp(−exp(η)). The derivative dp/dη is exp(η) (1 − p). So the density of η is
    /// p^(a − 1) (1 − p)^b exp(η) / B(a, b), where B is the beta function. In the model, use
    /// <see cref="Functions.InverseCloglog"/> to turn the predictor into a probability.
    /// </remarks>
    /// <example>
    /// The chance of trouble at 55 and 75 °F has a prior at each temperature. At a predictor of zero the chance is
    /// 1 − 1/e, about 0.632.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Distributions;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// double[] degrees = [53, 58, 66, 70, 75, 79];
    /// var design = new DesignMatrixBuilder().Intercept().Continuous&lt;double>("degrees", degrees, Center.At(65)).Build();
    /// ReadOnlyDataFrame profiles = [ReadOnlySeries.Create([55d, 75], name: "degrees")];
    /// var chances = ProfileProbabilityPrior.Create(design.Schema.Transform(profiles),
    ///     new BetaDistribution(3, 1), new BetaDistribution(1, 3));
    ///
    /// var model = new Model();
    /// var beta = model.Coefficients("beta", InducedPrior.Cloglog(chances));
    /// var p = Functions.InverseCloglog(Functions.Dot(design, beta));
    /// model.Observe("trouble", new Binomial(p), Response.Binomial([1, 1, 0, 1, 0, 0], 1));
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Distributions
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let degrees = [| 53.; 58.; 66.; 70.; 75.; 79. |]
    /// let design = DesignMatrixBuilder().Intercept().Continuous&lt;float>("degrees", degrees, Center.At 65.).Build()
    /// let profiles = DataFrame()
    /// profiles.Add(Series.Create([| 55.; 75. |], name = "degrees"))
    /// let priors = [| BetaDistribution(3., 1.); BetaDistribution(1., 3.) |]
    /// let chances = ProfileProbabilityPrior.Create(design.Schema.Transform profiles, ReadOnlySpan priors)
    ///
    /// let model = Model()
    /// let beta = model.Coefficients("beta", InducedPrior.Cloglog chances)
    /// let p = Functions.InverseCloglog(Functions.Dot(design, beta))
    /// model.Observe("trouble", Binomial(p), Response.Binomial(ReadOnlySpan&lt;int> [| 1; 1; 0; 1; 0; 0 |], 1))
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    public static InducedPrior Cloglog(ProfileProbabilityPrior prior) => new(prior, Scale.Cloglog);

    /// <summary>Finds the coefficients that give a probability at each profile.</summary>
    /// <param name="probabilities">One probability per profile, in row order.</param>
    /// <returns>The coefficients, in the order of the design columns.</returns>
    /// <exception cref="ArgumentException">The number of probabilities differs from the number of profiles.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A probability is outside the open interval (0, 1).</exception>
    /// <exception cref="ArithmeticException">A coefficient is not finite.</exception>
    public double[] Solve(ReadOnlySpan<double> probabilities)
    {
        CheckLength(probabilities, nameof(probabilities));
        var values = new double[probabilities.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = probabilities[i] is > 0 and < 1
                ? Predictor(VariableDraws.LogOdds(probabilities[i]))
                : throw new ArgumentOutOfRangeException(nameof(probabilities), probabilities[i],
                    $"The probability at profile {i} must be between 0 and 1.");
        }

        ProbabilityPrior.Solve(values, values);
        return values;
    }

    /// <summary>Gets the logarithm of the joint density of the coefficients.</summary>
    /// <remarks>
    /// It includes every constant, so the density integrates to one. For anchors H it is ln |det H| plus the sum of the
    /// log density of the predictor at each profile. With the logit link that is a ln p + b ln(1 − p) − ln B(a, b).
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

        // The density of the log odds, times the slope of the log odds as a function of the predictor.
        var total = ProbabilityPrior.LogDeterminant;
        for (var i = 0; i < predictors.Length; i++)
        {
            (predictors[i], var logSlope) = LogOdds(predictors[i]);
            if (double.IsInfinity(predictors[i]))
            {
                return double.NegativeInfinity;
            }

            total += logSlope;
        }

        BetaKernels.LogDensity(predictors, _alpha, _beta, predictors);
        return predictors.Sum() + total;
    }

    /// <summary>Gets the same log density as a calculation.</summary>
    internal Expr LogDensity(Expr coefficients)
    {
        var predictors = Functions.Dot(ProbabilityPrior.Anchors.AsTensorSpan(), coefficients);
        var (logOdds, logSlope) = LogOdds(predictors);
        var terms = Beta.LogOddsTerms(logOdds, Expr.Constant(_alpha), Expr.Constant(_beta));
        var total = Functions.Sum(logSlope is null ? terms : terms + logSlope);
        return total + ProbabilityPrior.LogDeterminant;
    }

    internal void Draw(Span<double> coefficients, IRandomSource rng)
    {
        // Keep the log odds, because a probability can round to 0 or 1.
        for (var i = 0; i < coefficients.Length; i++)
        {
            coefficients[i] = Predictor(rng.NextBetaLogit(_alpha[i], _beta[i]));
        }

        ProbabilityPrior.Solve(coefficients, coefficients);
    }

    // Start from the log odds, which describe a probability near 0 as well as one near 1.
    private double Predictor(double logOdds) => _scale switch
    {
        Scale.Probit => NormalKernels.QuantileAtLogOdds(logOdds),
        Scale.Cloglog => CloglogKernels.PredictorAtLogOdds(logOdds),
        _ => logOdds,
    };

    /// <summary>
    /// Gets the log odds of the probability at a predictor, and the log of their derivative with respect to the predictor.
    /// </summary>
    /// <remarks>
    /// The derivative is (dp / dη) / (p (1 − p)). For the complementary log-log link that is exp(η) / p. Far out in a tail
    /// each part of these sums keeps its digits.
    /// </remarks>
    private (double Value, double LogSlope) LogOdds(double predictor)
    {
        switch (_scale)
        {
            case Scale.Probit:
                var (below, above) = (NormalKernels.LogProbability(predictor), NormalKernels.LogProbability(-predictor));
                return (below - above, -(0.5 * predictor * predictor) - NormalFunctions.LogSqrtTwoPi - below - above);
            case Scale.Cloglog:
                var rate = Math.Exp(predictor);
                var success = CloglogKernels.LogSuccess(predictor, rate);
                return (success + rate, predictor - success);
            default:
                return (predictor, 0);
        }
    }

    // The same as above. The log odds themselves have a slope of one, whose logarithm needs no term.
    private (Expr Value, Expr? LogSlope) LogOdds(Expr predictors)
    {
        switch (_scale)
        {
            case Scale.Probit:
                var (below, above) = (Functions.LogPhi(predictors), Functions.LogPhi(-predictors));
                return (below - above, (-0.5 * predictors * predictors) - NormalFunctions.LogSqrtTwoPi - below - above);
            case Scale.Cloglog:
                var success = Functions.LogInverseCloglog(predictors);
                return (success + Functions.Exp(predictors), predictors - success);
            default:
                return (predictors, null);
        }
    }

    private void CheckLength(ReadOnlySpan<double> values, string name)
    {
        if (values.Length != _alpha.Length)
        {
            throw new ArgumentException($"Supply {_alpha.Length} values, not {values.Length}.", name);
        }
    }

    private enum Scale
    {
        LogOdds,
        Probit,
        Cloglog,
    }
}
