// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A method of an <see cref="AnalysisPlan"/> that samples the posterior of a logistic regression.</summary>
/// <remarks>
/// The model fits a linear predictor to the log odds of success. A contrast compares two sets of predictors on this
/// scale. If the difference in log odds is ln(2), the odds ratio is 2. The change in probability depends
/// on the starting probability.
/// <para>
/// The No-U-Turn Sampler (NUTS) estimates the posterior mean of each log odds ratio and a credible interval
/// that leaves equal probability in the two tails. To estimate the mean odds ratio, exponentiate each draw
/// before averaging. Exponentiating the mean log odds ratio generally gives a different result.
/// </para>
/// </remarks>
public static class BayesianLogit
{
    /// <summary>The <see cref="MethodSpec.Kind"/> of this method. Compare it with that of a loaded plan to choose what to run.</summary>
    public const string Kind = "nuts-logit";

    internal const string Coefficients = "coefficients";
    internal const string Estimands = "estimands";
    internal const string Successes = "successes";
    internal const string SamplingStatus = "samplingCheck";
    internal const string SamplingProblems = "samplingProblems";
    internal const string PosteriorDeviation = "posteriorStandardDeviation";
    internal const string ProbabilityPositive = "probabilityPositive";
    internal const string EstimateError = "estimateSimulationError";
    internal const string LowerError = "lowerSimulationError";
    internal const string UpperError = "upperSimulationError";
    internal const string ProbabilityError = "probabilitySimulationError";
    internal const string Passed = "passed";
    internal const string Elpd = "elpd";
    internal const string ElpdError = "elpdStandardError";
    internal const string HeldOutUnits = "heldOutUnits";
    internal const string HeldOutWarnings = "heldOutWarnings";

    private const int Version = 1;
    private const int MostProblems = 5;

    private const string Level = "level";
    private const string PriorMean = "priorMean";
    private const string PriorDeviation = "priorStandardDeviation";
    private const string Start = "start";
    private const string Chains = "chains";
    private const string Warmup = "warmup";
    private const string Draws = "draws";
    private const string AdaptMass = "adaptMass";
    private const string TargetAcceptance = "targetAcceptance";
    private const string InitialStepSize = "initialStepSize";
    private const string MaxDepth = "maxDepth";
    private const string MaxEnergyIncrease = "maxEnergyIncrease";
    private const string MaxRHat = "maxRHat";
    private const string MinEssPerChain = "minEssPerChain";
    private const string MinEbfmi = "minEbfmi";
    private const string MaxDivergences = "maxDivergencesPerChain";
    private const string MaxDepthHits = "maxDepthHitsPerChain";
    private const string HeldOut = "heldOut";
    private const string HeldOutColumn = "heldOutColumn";
    private const string HeldOutRow = "row";
    private const string HeldOutGroup = "group";

    /// <summary>Describes the method for a plan.</summary>
    /// <param name="id">The name of the method, which must be the only one with that name in its plan.</param>
    /// <param name="prior">The prior of the coefficients.</param>
    /// <param name="recipe">The settings of the sampler. The plan saves each one, so a later default does not change them.</param>
    /// <param name="level">The level of each interval, such as 0.95.</param>
    /// <param name="estimandIds">The names of one or more different estimands of the plan.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, or there is no estimand, or one is repeated.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A setting is out of its range, or the level is not between 0 and 1.</exception>
    public static MethodSpec Plan(string id, CoefficientPrior prior, NutsRecipe recipe, double level, params string[] estimandIds)
    {
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(recipe);
        recipe.Validate();
        if (!IsFraction(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be between 0 and 1.");
        }

        var checks = recipe.Checks;
        var settings = MethodValues.Empty
            .With(Level, level)
            .With(PriorMean, prior.Mean)
            .With(PriorDeviation, prior.StandardDeviation)
            .With(Start, SamplingData.Generated)
            .With(Chains, recipe.Chains)
            .With(Warmup, recipe.Warmup)
            .With(Draws, recipe.Draws)
            .With(AdaptMass, recipe.AdaptMass)
            .With(TargetAcceptance, recipe.TargetAcceptance)
            .With(MaxDepth, recipe.MaxDepth)
            .With(MaxEnergyIncrease, recipe.MaxEnergyIncrease)
            .With(MaxRHat, checks.MaxRHat)
            .With(MinEssPerChain, checks.MinEssPerChain)
            .With(MinEbfmi, checks.MinEbfmi)
            .With(MaxDivergences, checks.MaxDivergencesPerChain)
            .With(MaxDepthHits, checks.MaxDepthHitsPerChain);
        return MethodSpec.Create(id, Kind, Version, estimandIds)
            .WithSettings(recipe.InitialStepSize is { } step ? settings.With(InitialStepSize, step) : settings)
            .WithStreams(InferenceOperation.Fit, recipe.Chains);
    }

    /// <summary>Describes the method for a plan, and asks for a score of how well it predicts rows that it did not see.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="Run"/> then calculates <see cref="BayesianLogitResult.Score"/> with <see cref="PointwiseLogLikelihood.Loo"/>, and
    /// the outcome records it. The plan says what the score leaves out at one time. Choose that before you see the outcomes, from
    /// the question that you ask. The draws are those of a plan without a score.
    /// </para>
    /// <para>
    /// The outcome has the details <c>elpd</c>, <c>elpdStandardError</c>, <c>heldOutUnits</c> and <c>heldOutWarnings</c>. The last
    /// one counts the units with an unreliable estimate. A unit whose rows have no trials at all predicts nothing. It is in
    /// neither the standard error nor <c>heldOutUnits</c>. An older version of this library refuses a plan that asks for a score.
    /// </para>
    /// <para>
    /// The score is a setting of the method. If the plans of a study and its replication do not ask for the same score,
    /// <see cref="BayesianComparison.Independent"/> gives no change for this method. To add a score to the replication only, put it in
    /// a second method of that plan.
    /// </para>
    /// </remarks>
    /// <param name="id">The name of the method, which must be the only one with that name in its plan.</param>
    /// <param name="prior">The prior of the coefficients.</param>
    /// <param name="recipe">The settings of the sampler. The plan saves each one, so a later default does not change them.</param>
    /// <param name="level">The level of each interval, such as 0.95.</param>
    /// <param name="heldOut">What the score leaves out at one time. The column of a group must be a categorical input of the formula
    /// of the plan. <see cref="Run"/> checks that.</param>
    /// <param name="estimandIds">The names of one or more different estimands of the plan.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, or there is no estimand, or one is repeated.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A setting is out of its range, or the level is not between 0 and 1.</exception>
    public static MethodSpec PlanWithScore(string id, CoefficientPrior prior, NutsRecipe recipe, double level, HeldOutUnit heldOut, params string[] estimandIds)
    {
        ArgumentNullException.ThrowIfNull(heldOut);
        var method = Plan(id, prior, recipe, level, estimandIds);
        return method.WithSettings(heldOut.Column is { } column
            ? method.Settings.With(HeldOut, HeldOutGroup).With(HeldOutColumn, column) : method.Settings.With(HeldOut, HeldOutRow));
    }

    /// <summary>Runs the method on one study, with the settings in the plan and the seed in the request.</summary>
    /// <remarks>
    /// <para>The study can stop the method without an exception. Record <see cref="BayesianLogitResult.Outcome"/> in each case.</para>
    /// <list type="bullet">
    /// <item>It is <see cref="MethodStatus.Blocked"/> if the check blocked the method. The sampler never starts.</item>
    /// <item>It is <see cref="MethodStatus.Failed"/> if the sampler gives no draws, or draws that are too large to use.</item>
    /// <item>It is <see cref="MethodStatus.Canceled"/> if the caller stops the sampler, its check or the scoring. No draws are kept.</item>
    /// </list>
    /// <para>
    /// It is <see cref="MethodStatus.Succeeded"/> even if the draws do not pass their check. Read
    /// <see cref="BayesianLogitResult.Check"/> before you use an estimate.
    /// </para>
    /// <para>
    /// If the rows identify only combinations of coefficients, the prior helps determine how the individual
    /// coefficients share the effect.
    /// </para>
    /// </remarks>
    /// <param name="bound">The study.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="maxDegreeOfParallelism">The most workers to use, or -1 to let the scheduler decide. It does not change the draws.</param>
    /// <param name="cancellationToken">Stops the sampler, the check of its draws or the scoring.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or the method is of another kind.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of workers is neither -1 nor positive.</exception>
    /// <exception cref="NotSupportedException">The method has a version or settings that this library does not know, or it is not
    /// blocked and its random streams are not those of its chains.</exception>
    public static BayesianLogitResult Run(BoundAnalysis bound, string methodId, int maxDegreeOfParallelism = -1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bound);
        ArgumentNullException.ThrowIfNull(methodId);
        CheckWorkers(maxDegreeOfParallelism);

        if (bound.FindBlock(methodId) is { } block)
        {
            // A plan that names no streams can be what blocks the method, so only a method that runs must name them.
            _ = ReadSettings(bound.Plan, methodId);
            return new(MethodOutcome.Blocked(bound, methodId, block));
        }

        var (method, prior, recipe, level, heldOut) = Read(bound.Plan, methodId);
        var options = recipe.ToOptions(bound.Request.Seed, maxDegreeOfParallelism);
        return Sample(bound, method, prior, recipe, level, heldOut, target => NutsSampler.SampleRecorded(target, options, null, cancellationToken), cancellationToken);
    }

    /// <summary>Repeats the sampling of an earlier run from its own sampling record.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="Run"/> also repeats the draws of a replay, from the plan and the seed alone. Use this method if you have the file
    /// of the sampling record and want to know that it belongs to the run. Another target can have the same number of coefficients
    /// and the same random starts, so those do not show it.
    /// </para>
    /// <para>
    /// The target comes from <paramref name="bound"/>, which has the plan and the rows of the original run. The sampling record must
    /// have the seed and the settings of that run, and name the same target: the ordered rows, the formula and the prior. It must also
    /// give the fingerprint in the detail <c>samplingRecordSha256</c> of the outcome of that run. If not, the outcome is
    /// <see cref="MethodStatus.Blocked"/>, its reason says what differs, and the sampler never starts. A run without the fingerprint,
    /// or a file that does not name its target, comes from an older library or another method. It cannot be verified, so it is
    /// blocked too. In other cases the outcome is like that of <see cref="Run"/>, and a run that failed fails again.
    /// </para>
    /// The fingerprint finds a file from another run, or one that was changed by accident. It cannot show who made the two files.
    /// </remarks>
    /// <param name="bound">The study, bound with <see cref="RunRequest.Replay"/> of the original record.</param>
    /// <param name="original">The record of the original run.</param>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="sampling">The sampling record of the original run, from <see cref="BayesianLogitResult.Sampling"/>.</param>
    /// <param name="maxDegreeOfParallelism">The most workers to use, or -1 to let the scheduler decide. It does not change the draws.</param>
    /// <param name="cancellationToken">Stops the sampler, the check of its draws or the scoring.</param>
    /// <exception cref="ArgumentException">The study is not bound as a replay of the original record, for example because that record
    /// has another grid or replicates another study. Or the plan has no such method, or the method is of another kind.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of workers is neither -1 nor positive.</exception>
    /// <exception cref="NotSupportedException">The method has a version or settings that this library does not know, or it is not
    /// blocked and its random streams are not those of its chains.</exception>
    public static BayesianLogitResult Replay(BoundAnalysis bound, RunRecord original, string methodId, SamplingRecord sampling,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bound);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(methodId);
        ArgumentNullException.ThrowIfNull(sampling);
        CheckWorkers(maxDegreeOfParallelism);
        if (!IsReplayOf(bound, original))
        {
            throw new ArgumentException("The study is not a replay of this record. Bind it with RunRequest.Replay and the same record.", nameof(original));
        }

        if (bound.FindBlock(methodId) is { } block)
        {
            _ = ReadSettings(bound.Plan, methodId);
            return new(MethodOutcome.Blocked(bound, methodId, block));
        }

        var (method, prior, recipe, level, heldOut) = Read(bound.Plan, methodId);
        return FindMismatch(bound, original, method, prior, recipe, sampling) is { } mismatch ? new(MethodOutcome.Blocked(bound, methodId, mismatch))
            : Sample(bound, method, prior, recipe, level, heldOut, target => sampling.Replay(target, maxDegreeOfParallelism, cancellationToken), cancellationToken);
    }

    /// <summary>Gets whether a study is bound as a replay of a record. The binding has compared its plan and rows with those of the replay.</summary>
    private static bool IsReplayOf(BoundAnalysis bound, RunRecord original) =>
        bound.Request.Replayed is { } replayed && replayed.StudyId == original.StudyId && replayed.Revision == original.Revision &&
        replayed.Fingerprint == original.Fingerprint && bound.Request.HasSameChoices(original.Request) &&
        PlanDifference.Find(replayed.Plan, original.Plan).Count == 0;

    /// <summary>Says why a sampling record is not that of a run, or gives null if it is.</summary>
    private static string? FindMismatch(BoundAnalysis bound, RunRecord original, MethodSpec method, CoefficientPrior prior, NutsRecipe recipe,
        SamplingRecord sampling)
    {
        var details = original.Outcomes.First(outcome => outcome.MethodId == method.Id).Details;
        return !details.TryGetText(SamplingFingerprint.Detail, out var expected)
            ? "The original run has no fingerprint of its sampling record, so nothing shows that this one belongs to it."
            : sampling.Options with { MaxDegreeOfParallelism = -1 } != recipe.ToOptions(bound.Request.Seed, -1) ||
              sampling.Initialization != SamplingData.Generated || sampling.CoordinateCount != bound.Specification.Design.ColumnCount
            ? "The sampling record has another seed, other settings or another number of coefficients than the original run."
            : sampling.Target is not { } target
            ? "The sampling record does not say which target it came from, so nothing shows that it belongs to the original run."
            : target != LogitTarget.Identify(bound, prior)
            ? "The sampling record is that of another target. A row, the formula or the prior differs."
            : expected != SamplingFingerprint.Compute(sampling)
            ? "The sampling record is not that of the original run. A start or a warm-up differs." : null;
    }

    private static void CheckWorkers(int maxDegreeOfParallelism)
    {
        if (maxDegreeOfParallelism is not (-1 or > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(maxDegreeOfParallelism), maxDegreeOfParallelism, "Use -1 or a positive number.");
        }
    }

    private static BayesianLogitResult Sample(BoundAnalysis bound, MethodSpec method, CoefficientPrior prior, NutsRecipe recipe, double level,
        HeldOutUnit? heldOut, Func<ILogDensity, SamplingRun> sample, CancellationToken cancellationToken)
    {
        // A score needs one term for each row at each draw.
        if (CheckDrawCount(bound, method, recipe.ToOptions(bound.Request.Seed, -1), heldOut is null ? 0 : bound.RowKeys.Count) is { } failure)
        {
            return new(failure);
        }

        var estimands = method.EstimandIds.Select(bound.Resolve).ToArray();
        try
        {
            var model = Build(bound, estimands, prior).Compile();
            var run = sample(model).WithTarget(LogitTarget.Identify(bound, prior));
            return run.Succeeded ? Report(bound, method.Id, estimands, prior, recipe.Checks, level, heldOut, run.Record, model,
                    run.Sample.ToPosterior(cancellationToken), cancellationToken)
                : new(MethodOutcome.Failed(bound, method.Id, Explain(run), Identify(run.Record)), run.Record);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(MethodOutcome.Canceled(bound, method.Id));
        }
    }

    private static MethodValues Identify(SamplingRecord sampling) =>
        MethodValues.Empty.With(SamplingFingerprint.Detail, SamplingFingerprint.Compute(sampling));

    // The sampler checks each chain separately. A plan from someone else can ask for more draws than fit together.
    internal static MethodOutcome? CheckDrawCount(BoundAnalysis bound, MethodSpec method, NutsOptions options, int scoredRows = 0)
    {
        var width = Math.Max(Math.Max(bound.Specification.Design.ColumnCount, method.EstimandIds.Count), scoredRows);
        return (Int128)options.Chains * options.Draws * width > Array.MaxLength
            ? MethodOutcome.Failed(bound, method.Id, "The plan asks for more draws than an array can hold.") : null;
    }

    private static Model Build(BoundAnalysis bound, BoundEstimand[] estimands, CoefficientPrior prior)
    {
        var specification = bound.Specification;
        var response = bound.Plan.Description.Response;
        var model = new Model();
        var coefficients = model.CoefficientsByColumn(Coefficients, specification.Design.Schema, [],
            new Normal(prior.Mean, prior.StandardDeviation));
        model.Observe(Successes, specification, coefficients);

        // The keys come from the same copy of the rows as the counts, and before any draw. A later list of keys proves nothing.
        model.IdentifyObservations(new ObservationTarget(Successes, [.. bound.RowKeys],
            $"{PlanText.Show(response.Successes.Name)} out of {PlanText.Show(response.Trials.Name)}",
            "the trials and the inputs of the row, and every row of the other units"));

        // One vector keeps the name of an estimand apart from the names in the model.
        model.Deterministic(Estimands, Functions.Concat([.. estimands.Select(estimand => estimand.Contrast.Evaluate(coefficients))]),
            new Dimension("estimand", [.. estimands.Select(estimand => estimand.Estimand.Id)]));
        return model;
    }

    private static BayesianLogitResult Report(BoundAnalysis bound, string methodId, BoundEstimand[] estimands, CoefficientPrior prior,
        SamplingCheckOptions limits, double level, HeldOutUnit? heldOut, SamplingRecord sampling, CompiledModel model, Posterior posterior,
        CancellationToken cancellationToken)
    {
        var check = posterior.CheckSampling(limits, cancellationToken);
        var details = Identify(sampling)
            .With(SamplingStatus, check.Passed ? Passed : "failed")
            .With("divergences", posterior.Divergences)
            .With("maximumDepthHits", posterior.MaximumDepthHits)
            .With(DrawFingerprint.Detail, DrawFingerprint.Compute(posterior[Estimands]));
        if (!check.Passed)
        {
            details = details.With(SamplingProblems, ListProblems(check));
        }

        var effects = new ReportedEffect[estimands.Length];
        for (var i = 0; i < effects.Length; i++)
        {
            if (Describe(posterior[Estimands], i, estimands[i], prior, level) is not { } effect)
            {
                return new(MethodOutcome.Failed(bound, methodId, $"The draws of '{estimands[i].Estimand.Id}' are too large to summarize.", details),
                    sampling, posterior, check);
            }

            effects[i] = effect;
        }

        var score = heldOut is null ? null : Score(bound, heldOut, LogLikelihood, posterior, cancellationToken);
        if (heldOut is not null)
        {
            details = AddNumber(details, Elpd, score?.Elpd ?? double.NaN);
            details = AddNumber(details, ElpdError, score?.StandardError ?? double.NaN);
            if (score is not null)
            {
                details = details.With(HeldOutUnits, score.UnitCount).With(HeldOutWarnings, score.WarningCount);
            }
        }

        return new(MethodOutcome.Succeeded(bound, methodId, effects, details), sampling, posterior, check, LogLikelihood,
            token => model.Sensitivity(posterior, cancellationToken: token), score);

        PointwiseLogLikelihood LogLikelihood(CancellationToken token) =>
            model.LogLikelihood(posterior, Successes, token).From(ScoredStudy.From(bound, methodId, check));
    }

    /// <summary>Scores the draws, or gives null if they have no score. The estimates are still good then.</summary>
    private static PredictiveScore? Score(BoundAnalysis bound, HeldOutUnit heldOut, Func<CancellationToken, PointwiseLogLikelihood> evaluate,
        Posterior posterior, CancellationToken cancellationToken)
    {
        // The weights of a single draw say nothing about a fit without some rows.
        if (posterior.Chains * posterior.Draws < 2)
        {
            return null;
        }

        try
        {
            var rows = evaluate(cancellationToken);
            return (heldOut.Column is { } column ? rows.ByGroup(FindLevels(bound, column)) : rows).Loo(cancellationToken);
        }
        catch (ArithmeticException)
        {
            return null;
        }
    }

    // The study passed its checks, so the column is there once and each of its keys is a level of the plan.
    private static int[] FindLevels(BoundAnalysis bound, string column) =>
        ((PlanCategory)bound.Plan.Description.Find(column)!).TryRead(bound.Data.Find(column).Single().Values!)!;

    private static ReportedEffect? Describe(VariableDraws draws, int element, BoundEstimand estimand, CoefficientPrior prior, double level)
    {
        var summary = draws.Summary(element, level);
        if (!double.IsFinite(summary.Mean) || !double.IsFinite(summary.Lower) || !double.IsFinite(summary.Upper))
        {
            return null;
        }

        var tail = (1 - level) / 2;
        var positive = draws.ProbabilityPrecision(value => value > 0, element);
        var weights = estimand.Contrast.RowSpan(0);
        var probability = double.IsFinite(positive.Estimate) ? positive.Estimate : draws.Probability(value => value > 0, element);
        var details = MethodValues.Empty.With(ProbabilityPositive, probability);
        Add(PosteriorDeviation, summary.StandardDeviation);
        Add("rHat", summary.RankNormalizedRHat);
        Add("bulkEss", summary.BulkEffectiveSampleSize);
        Add("tailEss", summary.TailEffectiveSampleSize);
        Add(EstimateError, summary.MonteCarloStandardError);
        AddError(LowerError, draws.QuantilePrecision(tail, element));
        AddError(UpperError, draws.QuantilePrecision(1 - tail, element));
        AddError(ProbabilityError, positive);

        // The centers and the coding of the plan decide what the prior of the coefficients says about the estimand.
        Add("impliedPriorMean", prior.Mean * Numerics.PinnedPrimitives.Sum(weights));
        Add("impliedPriorStandardDeviation", prior.StandardDeviation * Math.Sqrt(estimand.UnitPriorVariance));
        return ReportedEffect.Create(estimand.Estimand.Id, EstimateKind.PosteriorMean, summary.Mean, level, summary.Lower, summary.Upper, details);

        void Add(string name, double value) => details = AddNumber(details, name, value);

        void AddError(string name, MonteCarloPrecision precision) => details = AddNumber(details, name, precision.MonteCarloStandardError, precision.Failure);
    }

    /// <summary>Adds a finite number, or text that says why there is none.</summary>
    internal static MethodValues AddNumber(MethodValues details, string name, double value, PrecisionFailure? failure = null) =>
        failure is { } reason ? details.With(name, reason.ToString())
            : double.IsFinite(value) ? details.With(name, value) : details.With(name, "undefined");

    /// <summary>Lists the first problems. A design can have many columns, and each can have several.</summary>
    private static string ListProblems(SamplingCheck check)
    {
        var problems = check.Findings.Select(finding => finding.ToString()).Concat(check.Unavailable.Select(missing => missing.ToString()));
        var shown = string.Join(" ", problems.Take(MostProblems));
        var omitted = check.Findings.Count + check.Unavailable.Count - MostProblems;
        return omitted <= 0 ? shown : FormattableString.Invariant($"{shown} {omitted} more.");
    }

    private static string Explain(SamplingRun run)
    {
        foreach (var (chain, record) in run.Record.Chains.Index())
        {
            if (record.Attempts is { Length: > 0 } attempts && attempts[^1].Status != StartStatus.Accepted)
            {
                return FormattableString.Invariant(
                    $"Chain {chain} found no valid starting point in {attempts.Length} tries. Check the size of the inputs and of the prior.");
            }
        }

        var failure = run.Failure!;
        return $"The sampler stopped. {((failure as AggregateException)?.InnerExceptions[0] ?? failure).Message}";
    }

    /// <summary>Reads a method to run. The check for shared random numbers trusts the streams in the plan, so they must be right.</summary>
    internal static (MethodSpec Method, CoefficientPrior Prior, NutsRecipe Recipe, double Level, HeldOutUnit? HeldOut) Read(AnalysisPlan plan, string methodId)
    {
        var read = ReadSettings(plan, methodId);
        return FindStreams(read.Method, read.Recipe, 0) is not null ? read
            : throw new NotSupportedException($"The method {PlanText.Show(methodId)} does not name the random streams that its chains use.");
    }

    /// <summary>Gets the random streams of the chains, or null if the plan does not name them.</summary>
    internal static PhiloxStreamRange? FindStreams(MethodSpec method, NutsRecipe recipe, ulong seed) =>
        method.FindStreams(seed) is { } streams && streams.Operation == InferenceOperation.Fit && streams.Count == recipe.Chains ? streams : null;

    /// <summary>Reads a method and its settings, which can come from someone else's file or from a later version.</summary>
    internal static (MethodSpec Method, CoefficientPrior Prior, NutsRecipe Recipe, double Level, HeldOutUnit? HeldOut) ReadSettings(
        AnalysisPlan plan, string methodId)
    {
        var settings = MethodSettings.Open(plan, methodId, Kind, Version, Level, PriorMean, PriorDeviation, Start, Chains, Warmup, Draws,
            AdaptMass, TargetAcceptance, InitialStepSize, MaxDepth, MaxEnergyIncrease, MaxRHat, MinEssPerChain, MinEbfmi, MaxDivergences, MaxDepthHits, HeldOut, HeldOutColumn);
        settings.RequireText(Start, SamplingData.Generated);
        var recipe = new NutsRecipe
        {
            Chains = settings.ReadCount(Chains),
            Warmup = settings.ReadCount(Warmup),
            Draws = settings.ReadCount(Draws),
            AdaptMass = settings.ReadBoolean(AdaptMass),
            TargetAcceptance = settings.ReadNumber(TargetAcceptance, IsFraction),
            InitialStepSize = settings.Has(InitialStepSize) ? settings.ReadNumber(InitialStepSize, NutsTrajectory.IsValidStepSize) : null,
            MaxDepth = settings.ReadCount(MaxDepth, maximum: NutsTrajectory.DepthLimit),
            MaxEnergyIncrease = settings.ReadNumber(MaxEnergyIncrease, IsPositive),
            Checks = new SamplingCheckOptions(settings.ReadNumber(MaxRHat, value => value >= 1), settings.ReadCount(MinEssPerChain, 0),
                settings.ReadNumber(MinEbfmi, value => value >= 0), settings.ReadCount(MaxDivergences, 0), settings.ReadCount(MaxDepthHits, 0)),
        };

        var prior = CoefficientPrior.IndependentNormal(settings.ReadNumber(PriorMean, double.IsFinite), settings.ReadNumber(PriorDeviation, IsPositive));
        return (settings.Method, prior, recipe, settings.ReadNumber(Level, IsFraction), ReadHeldOut(plan, settings));

        static bool IsPositive(double value) => value > 0;
    }

    /// <summary>Reads what the score leaves out, or gives null for a plan that asks for no score.</summary>
    private static HeldOutUnit? ReadHeldOut(AnalysisPlan plan, MethodSettings settings)
    {
        var values = settings.Method.Settings;
        if (!values.Contains(HeldOutColumn))
        {
            if (!values.Contains(HeldOut))
            {
                return null;
            }

            settings.RequireText(HeldOut, HeldOutRow);
            return HeldOutUnit.Row;
        }

        settings.RequireText(HeldOut, HeldOutGroup);
        return values.TryGetText(HeldOutColumn, out var column) && plan.Description.Find(column) is PlanCategory ? HeldOutUnit.Group(column)
            : throw settings.Refuse($"needs a categorical input of the formula for '{HeldOutColumn}'");
    }

    private static bool IsFraction(double value) => value is > 0 and < 1;
}
