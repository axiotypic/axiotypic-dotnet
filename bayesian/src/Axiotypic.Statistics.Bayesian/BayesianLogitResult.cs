// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What <see cref="BayesianLogit"/> did with one study.</summary>
public sealed class BayesianLogitResult
{
    private readonly Func<CancellationToken, PointwiseLogLikelihood>? _score;
    private readonly Func<CancellationToken, SensitivityResult>? _sensitivity;

    internal BayesianLogitResult(MethodOutcome outcome, SamplingRecord? sampling = null, Posterior? posterior = null, SamplingCheck? check = null,
        Func<CancellationToken, PointwiseLogLikelihood>? score = null, Func<CancellationToken, SensitivityResult>? sensitivity = null,
        PredictiveScore? plannedScore = null) =>
        (Outcome, Sampling, Posterior, Check, _score, _sensitivity, Score) = (outcome, sampling, posterior, check, score, sensitivity, plannedScore);

    /// <summary>Gets the outcome to give to <see cref="AnalysisRun.Record"/>.</summary>
    /// <remarks>
    /// After sampling, the detail <c>samplingCheck</c> is <c>passed</c> or <c>failed</c>. If it is <c>failed</c>, the estimates
    /// are still there, and <c>samplingProblems</c> says what was wrong.
    /// </remarks>
    public MethodOutcome Outcome { get; }

    /// <summary>Gets the record of the sampler, or null if it never started or the caller stopped it.</summary>
    /// <remarks>It holds private starting points. A saved run does not hold it, so save it on its own if you need it.</remarks>
    public SamplingRecord? Sampling { get; }

    /// <summary>Gets the draws, or null if the sampler gave none.</summary>
    /// <remarks>
    /// It has the variable <c>coefficients</c>, with one element for each column of the design, and the variable <c>estimands</c>,
    /// with one element for each estimand of the method. A saved run does not hold it, so save it on its own if you need it.
    /// </remarks>
    public Posterior? Posterior { get; }

    /// <summary>Gets the check of the draws with the limits in the plan, or null if there are no draws.</summary>
    public SamplingCheck? Check { get; }

    /// <summary>Gets the score that the plan asks for, or null if it asks for none or the draws have none.</summary>
    /// <remarks>
    /// <para>
    /// It leaves out the <see cref="HeldOutUnit"/> in the plan. The outcome has its total, its standard error, the number of units
    /// and the number of warnings. It does not have the score of each unit, so you cannot compare two saved records. Give the
    /// scores of two results to <see cref="ModelComparison.Compare"/>, which refuses them if they leave out different rows.
    /// </para>
    /// Look at <see cref="Check"/> first, and then at <see cref="PredictiveScore.WarningCount"/>.
    /// </remarks>
    public PredictiveScore? Score { get; }

    /// <summary>Evaluates the log probability of the successes in each row at each draw, to compare models of the same study.</summary>
    /// <remarks>
    /// <para>
    /// To plan the score, see <see cref="Score"/>. Otherwise score this with <see cref="PointwiseLogLikelihood.Loo"/>, and give the scores of two models to
    /// <see cref="ModelComparison.Compare"/>. The two plans can have different inputs or priors. The comparison refuses them unless
    /// they were bound to the same version of the same study, with the same row keys, successes and trials in the same order.
    /// It also refuses draws that did not pass <see cref="Check"/>, and values that you supplied with
    /// <see cref="PredictiveScore.WithExactRefits"/>.
    /// </para>
    /// <para>
    /// The names of the study and its version are what the caller gave to <see cref="StudyData.FromFrame"/>. A file with these
    /// log likelihoods does not hold the rows, so nothing can compare it after a reload. Bind the saved run to its rows with
    /// <see cref="RunRequest.Replay"/>, and run the method again.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Stops the evaluation.</param>
    /// <returns>One term for each row, with the row keys of the study. Each call evaluates them again.</returns>
    /// <exception cref="InvalidOperationException">The method did not succeed. The message has the reason.</exception>
    /// <exception cref="ArithmeticException">A term is not finite.</exception>
    public PointwiseLogLikelihood LogLikelihood(CancellationToken cancellationToken = default) =>
        _score is { } score ? score(cancellationToken) : throw NothingTo("score");

    /// <summary>Measures how the draws would change if the prior or the likelihood counted for slightly more or slightly less.</summary>
    /// <remarks>
    /// <para>
    /// It raises the prior of all the coefficients together, and then the likelihood, to the powers 0.99 and 1.01. It gives the
    /// draws new weights and does not fit the model again. A normal prior with a standard deviation of 1 has one of about
    /// 1.005 at the power 0.99, so the result says nothing certain about a standard deviation of 2. For that, fit another plan.
    /// </para>
    /// <para>
    /// Look at <see cref="Check"/> first. Then look at the weight check of each of the four changes before you use a sensitivity.
    /// The variable <c>estimands</c> has the sensitivity of each estimand.
    /// </para>
    /// <para>
    /// Draws from a file do not have the prior or the rows. Bind the saved run to its rows with <see cref="RunRequest.Replay"/>,
    /// and run the method again.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <exception cref="InvalidOperationException">The method did not succeed. The message has the reason.</exception>
    /// <exception cref="ArithmeticException">A log density is not finite.</exception>
    public SensitivityResult Sensitivity(CancellationToken cancellationToken = default) =>
        _sensitivity is { } sensitivity ? sensitivity(cancellationToken) : throw NothingTo("measure");

    private InvalidOperationException NothingTo(string action) =>
        new($"The method {PlanText.Show(Outcome.MethodId)} did not succeed, so there is nothing to {action}. Its status is {Outcome.Status}. {Outcome.Reason}".TrimEnd());
}
