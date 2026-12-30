// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Monte Carlo precision for a study log odds ratio or its change in an independent replication.</summary>
/// <remarks>
/// <para>
/// Suppose a run estimates a probability as 0.8 with a Monte Carlo standard error of
/// 0.01. Across independent runs of the same length, the estimates should have a
/// standard deviation of about one percentage point. Interval endpoints have their own
/// errors on the log odds ratio scale. More effective draws can reduce these errors
/// without narrowing the posterior interval.
/// </para>
/// Check the sampler separately. An error here measures simulation noise in the probability or endpoint,
/// whereas the interval in <see cref="Effect"/> describes posterior uncertainty in the effect.
/// </remarks>
public sealed class StudyPrecision
{
    internal const string ProbabilityUnit = "probability";
    internal const string EndpointUnit = "log odds ratio";
    private const string Variable = "theta";
    private const string SingleEstimator = "chain-indicators-v1";
    private const string ChangeEstimator = "independent-chain-jackknife-v1";

    private StudyPrecision(StudyPrecisionPlan plan, string estimator, double mean, StudyError positive,
        StudyError lower, StudyError upper, PrecisionFailure? restriction = null)
    {
        Estimator = estimator;
        Positive = positive;
        Lower = lower;
        Upper = upper;
        Restriction = restriction;
        if (restriction is null)
        {
            var details = MethodValues.Empty.With("estimator", estimator);
            details = positive.Store(details, "positive");
            details = lower.Store(details, "lower");
            details = upper.Store(details, "upper");
            Effect = ReportedEffect.Create(plan.EstimandId, EstimateKind.PosteriorMean, mean, plan.Level,
                lower.Estimate, upper.Estimate, details);
        }
    }

    /// <summary>Gets the versioned name of the error calculation.</summary>
    public string Estimator { get; }

    /// <summary>Gets the posterior mean and equal-tailed interval, with the three precision results in the details.</summary>
    /// <remarks>Null when <see cref="Restriction"/> prevents the comparison.</remarks>
    public ReportedEffect? Effect { get; }

    /// <summary>Gets the probability of a strictly positive effect or change and its error.</summary>
    public StudyError Positive { get; }

    /// <summary>Gets the lower endpoint and its error.</summary>
    public StudyError Lower { get; }

    /// <summary>Gets the upper endpoint and its error.</summary>
    public StudyError Upper { get; }

    /// <summary>Gets why the comparison itself is unavailable. Check each error separately when this is null.</summary>
    public PrecisionFailure? Restriction { get; }

    /// <summary>Gets whether all three errors are available and meet their respective tolerances.</summary>
    public bool MeetsTolerances => Positive.MeetsTolerance && Lower.MeetsTolerance && Upper.MeetsTolerance;

    /// <summary>Plans a binomial logit fit with independent standard normal coefficient priors and one profile contrast.</summary>
    /// <param name="id">The method name in the plan.</param>
    /// <param name="estimandId">The name of a planned log odds ratio.</param>
    /// <param name="probabilityTolerance">Maximum absolute error for the probability above zero.</param>
    /// <param name="endpointTolerance">Maximum absolute error for each endpoint in log odds ratio units.</param>
    /// <param name="tail">The probability in each tail, such as 0.025 for a 95% interval.</param>
    /// <param name="chains">Number of independent NUTS chains per study.</param>
    /// <param name="warmup">Number of warm-up transitions per chain.</param>
    /// <param name="draws">Number of retained transitions per chain.</param>
    /// <exception cref="ArgumentException">A name is invalid, a control is out of range or a tolerance is negative or non-finite.</exception>
    public static MethodSpec Plan(string id, string estimandId, double probabilityTolerance, double endpointTolerance,
        double tail = 0.025, int chains = 4, int warmup = 1000, int draws = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chains);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(warmup);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draws);
        if (!double.IsFinite(probabilityTolerance) || probabilityTolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(probabilityTolerance));
        }

        if (!double.IsFinite(endpointTolerance) || endpointTolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(endpointTolerance));
        }

        var plan = new StudyPrecisionPlan(estimandId, chains, warmup, draws, tail, probabilityTolerance, endpointTolerance);
        return plan.Level is > 0 and < 1 ? plan.Describe(id) : throw new ArgumentOutOfRangeException(nameof(tail));
    }

    /// <summary>Fits a fresh study and records the errors of its probability and endpoints with its estimate.</summary>
    /// <remarks>Record the outcome even if sampling was blocked, failed or canceled. Keep the posterior separately.</remarks>
    /// <exception cref="ArgumentException">The study has no such logit precision method.</exception>
    /// <exception cref="NotSupportedException">The method settings are unsupported.</exception>
    public static StudyPrecisionFit Run(BoundAnalysis bound, string methodId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bound);
        ArgumentNullException.ThrowIfNull(methodId);
        var plan = StudyPrecisionPlan.Read(bound.Plan, methodId);
        var seed = bound.Request.Seed;
        if (bound.IsBlocked(methodId))
        {
            var reasons = bound.Notes.Where(note => note.IsBlocking && note.MethodId == methodId);
            return new(MethodOutcome.Blocked(bound, methodId, string.Join(" ", reasons)));
        }

        var method = bound.Plan.FindMethod(methodId)!;
        var streams = method.FindStreams(seed);
        if (streams != new PhiloxStreamRange(seed, RandomStreamOperation.BayesianFit, plan.Chains))
        {
            return new(MethodOutcome.Blocked(bound, methodId, nameof(PrecisionFailure.StreamIdentityUnknown)));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var options = plan.Options(seed);
            if (BayesianLogit.CheckDrawCount(bound, method, options) is { } failure)
            {
                return new(failure);
            }

            var model = new Model();
            var beta = model.Coefficients("beta", bound.Specification.Design.Schema, new Normal(0, 1));
            model.Observe("successes", bound.Specification, beta);
            model.Deterministic(Variable, bound.Resolve(plan.EstimandId).Contrast.Evaluate(beta));
            var posterior = model.Sample(options, cancellationToken: cancellationToken);
            var theta = posterior[Variable];
            var precision = Measure(theta, plan);
            var details = MethodValues.Empty.With(DrawFingerprint.Detail, DrawFingerprint.Compute(theta))
                .With("divergences", posterior.Divergences).With("depthHits", posterior.MaximumDepthHits);
            return new(MethodOutcome.Succeeded(bound, methodId, [precision.Effect!], details), posterior, precision);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(MethodOutcome.Canceled(bound, methodId));
        }
        catch (Exception error) when (error is InvalidOperationException or ArithmeticException or ArgumentException)
        {
            return new(MethodOutcome.Failed(bound, methodId, error.Message));
        }
    }

    internal static StudyPrecision Measure(VariableDraws theta, StudyPrecisionPlan plan)
    {
        var positive = theta.ProbabilityPrecision(value => value > 0);
        var lower = theta.QuantilePrecision(plan.Tail);
        var upper = theta.QuantilePrecision(1 - plan.Tail);
        return new(plan, SingleEstimator, theta.Summary().Mean,
            new(double.IsFinite(positive.Estimate) ? positive.Estimate : theta.Probability(value => value > 0),
                positive.MonteCarloStandardError, positive.Failure, ProbabilityUnit, plan.ProbabilityTolerance),
            Endpoint(lower, plan.Tail), Endpoint(upper, 1 - plan.Tail));

        StudyError Endpoint(MonteCarloPrecision result, double probability) =>
            new(double.IsFinite(result.Estimate) ? result.Estimate : theta.Quantile(probability),
                result.MonteCarloStandardError, result.Failure, EndpointUnit, plan.EndpointTolerance);
    }

    /// <summary>Estimates replication minus original over the product of two independent posterior distributions.</summary>
    /// <remarks>
    /// Both records must come from the planned method. The replication must name the original run and give evidence
    /// of independence. This assertion still needs scientific review. The check verifies stream assignments and the
    /// ordered draws of the recorded contrast. Each jackknife replicate deletes one chain from just one study.
    /// </remarks>
    /// <param name="original">The completed original run.</param>
    /// <param name="originalDraws">Its posterior, or null if unavailable.</param>
    /// <param name="replication">The completed replication run.</param>
    /// <param name="replicationDraws">Its posterior, or null if unavailable.</param>
    /// <param name="methodId">The method in both records.</param>
    /// <exception cref="ArgumentException">A plan lacks the method.</exception>
    /// <exception cref="NotSupportedException">The method settings are unsupported.</exception>
    public static StudyPrecision Independent(RunRecord original, ParameterDraws? originalDraws,
        RunRecord replication, ParameterDraws? replicationDraws, string methodId)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(methodId);
        var plan = StudyPrecisionPlan.Read(original.Plan, methodId);
        var other = StudyPrecisionPlan.Read(replication.Plan, methodId);
        var first = original.Outcomes.First(value => value.MethodId == methodId);
        var second = replication.Outcomes.First(value => value.MethodId == methodId);
        // A blocked method has no consumed streams. Check the assignments before looking for retained draws.
        var firstStreams = original.Plan.FindMethod(methodId)!.FindStreams(original.Request.Seed);
        var secondStreams = replication.Plan.FindMethod(methodId)!.FindStreams(replication.Request.Seed);
        if (firstStreams is null || secondStreams is null)
        {
            return Refuse(PrecisionFailure.StreamIdentityUnknown);
        }

        if (firstStreams.Intersect(secondStreams) is not null)
        {
            return Refuse(PrecisionFailure.StreamOverlap);
        }

        if (!original.MethodSucceeded(methodId) || !replication.MethodSucceeded(methodId))
        {
            return Refuse(PrecisionFailure.EstimateUnavailable);
        }

        if (plan != other || StudyPair.Check(original, replication, methodId, plan.EstimandId).Issues.Any(issue => issue.IsBlocking))
        {
            return Refuse(PrecisionFailure.StudyMismatch);
        }

        if (originalDraws?.Importance is not null || replicationDraws?.Importance is not null)
        {
            return Refuse(PrecisionFailure.WeightedDraws);
        }

        if (originalDraws is not Posterior a || replicationDraws is not Posterior b
            || !Matches(a, first, plan) || !Matches(b, second, plan))
        {
            return Refuse(PrecisionFailure.DrawMismatch);
        }

        return ProductPrecision.Calculate(a[Variable], b[Variable], plan);

        StudyPrecision Refuse(PrecisionFailure reason)
        {
            var endpoint = new StudyError(double.NaN, double.NaN, reason, EndpointUnit, plan.EndpointTolerance);
            return new(plan, ChangeEstimator, double.NaN,
                new(double.NaN, double.NaN, reason, ProbabilityUnit, plan.ProbabilityTolerance), endpoint, endpoint, reason);
        }
    }

    internal static StudyPrecision Change(StudyPrecisionPlan plan, double mean, StudyError positive, StudyError lower, StudyError upper) =>
        new(plan, ChangeEstimator, mean, positive, lower, upper);

    private static bool Matches(Posterior posterior, MethodOutcome outcome, StudyPrecisionPlan plan) =>
        posterior.Options == plan.Options(outcome.Streams!.Seed)
        && outcome.Streams == new PhiloxStreamRange(posterior.Seed, RandomStreamOperation.BayesianFit, posterior.Chains)
        && posterior.Variables.FirstOrDefault(v => v.Name == Variable) is { Length: 1, IsDeterministic: true } theta
        && outcome.Details.TryGetText(DrawFingerprint.Detail, out var expected) && DrawFingerprint.Compute(theta) == expected;
}
