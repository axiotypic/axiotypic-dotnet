// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares the posterior of a study with that of an independent replication. It never changes.</summary>
/// <remarks>
/// <para>
/// The change is the replication's log odds ratio minus the original study's log odds
/// ratio. For example, if the two odds ratios are 3 and 2 respectively, the change is
/// ln(3/2). Positive values mean the ratio is larger in the replication. Both studies
/// must use the same direction for the comparison.
/// </para>
/// An interval that contains zero does not show that the two studies have the same effect. It can also mean that the studies
/// are too small to tell.
/// </remarks>
public sealed class BayesianComparison : IContentSource
{
    // The rounding of a mean or a limit to accept, as a share of the largest draw. It is far below any simulation error.
    private const double Rounding = 1e-9;

    private readonly StudyPair _pair;

    private BayesianComparison(RunRecord original, RunRecord replication, string methodId, string estimandId, StudyPair pair,
        ReportedEffect? change)
    {
        _pair = pair;
        Original = original;
        Replication = replication;
        MethodId = methodId;
        EstimandId = estimandId;
        Issues = [.. pair.Issues];
        Change = change;
    }

    /// <summary>Gets the record of the first study.</summary>
    public RunRecord Original { get; }

    /// <summary>Gets the record of the study that replicates it.</summary>
    public RunRecord Replication { get; }

    /// <summary>Gets the name of the method.</summary>
    public string MethodId { get; }

    /// <summary>Gets the name of the estimand.</summary>
    public string EstimandId { get; }

    /// <summary>Gets the estimate of the first study, or null if the method gave none. It is here even if there is no change.</summary>
    public ReportedEffect? OriginalEffect => _pair.Original;

    /// <summary>Gets the estimate of the replication, or null if the method gave none. It is here even if there is no change.</summary>
    public ReportedEffect? ReplicationEffect => _pair.Replication;

    /// <summary>Gets how much the effect differs in the replication, or null if <see cref="Issues"/> says why there is none.</summary>
    /// <remarks>
    /// The estimate is the posterior mean of the replication minus that of the first study. The detail <c>probabilityPositive</c>
    /// is the probability that the change is above zero. The simulation errors have the same names as those of
    /// <see cref="BayesianLogit"/>.
    /// </remarks>
    public ReportedEffect? Change { get; }

    /// <summary>Gets each reason why there is no change, and the notes to report with one.</summary>
    /// <remarks>There is a change only if none of them has <see cref="RunIssue.IsBlocking"/>.</remarks>
    public IReadOnlyList<RunIssue> Issues { get; }

    /// <summary>
    /// Gets why the two studies are independent, in the words of the person who asked for the replication. It is null if the
    /// second record does not replicate the first.
    /// </summary>
    /// <remarks>Nothing checks this statement, and the interval is wrong if it is not true. Report it with the change.</remarks>
    public string? Evidence => _pair.Evidence;

    /// <summary>Gets everything that differs between the two plans, in the order of the file of a plan.</summary>
    public IReadOnlyList<PlanDifference> PlanDifferences => _pair.PlanDifferences;

    /// <summary>Subtracts the posterior of a study from that of its independent replication.</summary>
    /// <remarks>
    /// <para>
    /// Both estimates must come from <see cref="BayesianLogit"/>. The two posteriors are independent, so the change has every
    /// draw of the replication minus every draw of the first study. The position of a draw in its file does not matter. The
    /// interval has the level of the method and leaves out the same probability at each end.
    /// </para>
    /// <para>
    /// There is no change in these cases. The replication does not name the first record as the run that it replicates. A study
    /// has no estimate, or one that its draws do not give, or its draws failed their check. The draws of a study are missing, or
    /// are not those of its record. The two samplers used some of the same random numbers, or nothing can show that they did not.
    /// The two studies have the same counts. The plans differ in something other than their name, another method or another
    /// estimand.
    /// </para>
    /// </remarks>
    /// <param name="original">The record of the first study.</param>
    /// <param name="originalDraws">The draws of the first study, or null if there are none. They need only the variable <c>estimands</c>.</param>
    /// <param name="replication">The record of a run from <see cref="RunRequest.Replicate"/>.</param>
    /// <param name="replicationDraws">The draws of the replication, or null if there are none.</param>
    /// <param name="methodId">The name of the method in both plans.</param>
    /// <param name="estimandId">The name of the estimand in both plans.</param>
    /// <exception cref="ArgumentException">A plan has no such method, or does not ask it for the estimand, or the method is of another
    /// kind.</exception>
    /// <exception cref="NotSupportedException">A method has a version or settings that this library does not know.</exception>
    public static BayesianComparison Independent(RunRecord original, Posterior? originalDraws, RunRecord replication, Posterior? replicationDraws,
        string methodId, string estimandId)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(methodId);
        ArgumentNullException.ThrowIfNull(estimandId);
        var first = BayesianLogit.ReadSettings(original.Plan, methodId);
        var second = BayesianLogit.ReadSettings(replication.Plan, methodId);
        var pair = StudyPair.Check(original, replication, methodId, estimandId);

        // Someone can record an outcome without the check that blocks a method, so look at the random numbers again.
        var firstStreams = BayesianLogit.FindStreams(first.Method, first.Recipe, original.Request.Seed);
        var secondStreams = BayesianLogit.FindStreams(second.Method, second.Recipe, replication.Request.Seed);
        if (firstStreams is null || secondStreams is null)
        {
            Add(RunIssueCode.StreamIdentityUnknown,
                $"The plan of '{(firstStreams is null ? original : replication).StudyId}' does not name the random numbers that '{methodId}' draws, so nothing shows that the two sets of draws are independent.");
        }
        else if (firstStreams.Intersect(secondStreams) is not null)
        {
            Add(RunIssueCode.StreamOverlap,
                $"The seed {original.Request.Seed} gives '{methodId}' some of the same random numbers in both studies, so the two sets of draws are not independent. Run the replication with another seed.");
        }

        var a = FindDraws(original, pair.Original, first.Method, first.Recipe, first.Level, originalDraws);
        var b = FindDraws(replication, pair.Replication, second.Method, second.Recipe, second.Level, replicationDraws);
        var change = pair.Issues.Exists(issue => issue.IsBlocking) ? null : Subtract();
        return new BayesianComparison(original, replication, methodId, estimandId, pair, change);

        void Add(RunIssueCode code, FormattableString message) => pair.Issues.Add(new RunIssue(code, FormattableString.Invariant(message)));

        // A method without an estimate has an issue already. Its file can be left from another run, so do not look at it.
        VariableDraws? FindDraws(RunRecord record, ReportedEffect? effect, MethodSpec method, NutsRecipe recipe, double level, Posterior? posterior)
        {
            if (effect is null)
            {
                return null;
            }

            var details = record.Outcomes.First(outcome => outcome.MethodId == methodId).Details;
            if (!details.TryGetText(BayesianLogit.SamplingStatus, out var status) || status != BayesianLogit.Passed)
            {
                var problems = details.TryGetText(BayesianLogit.SamplingProblems, out var text) ? $" {text}" : "";
                Add(RunIssueCode.EstimateNotComparable,
                    $"The record of '{record.StudyId}' does not say that the draws of '{methodId}' passed their check.{problems}");
            }
            else if (recipe.Chains == 1)
            {
                // Up to version 0.27, the check passed one chain, and the record of such a run still says so.
                Add(RunIssueCode.EstimateNotComparable,
                    $"The draws of '{methodId}' for '{record.StudyId}' have only one chain, so nothing shows whether chains from other starts agree.");
            }
            else if (recipe.ToOptions(record.Request.Seed, -1).IsWarmupTooShortForScales)
            {
                // That version did not look at warm-up either.
                Add(RunIssueCode.EstimateNotComparable,
                    $"The number of warm-up steps of '{methodId}' for '{record.StudyId}' is {recipe.Warmup}. The sampler needs at least {MassAdaptation.MinimumIterations} to learn a scale for each parameter.");
            }

            // Someone can record another estimate with the details of BayesianLogit, so check that it is one that BayesianLogit gives.
            var isKnown = effect.Kind == EstimateKind.PosteriorMean && effect.Level == level;
            if (!isKnown)
            {
                Add(RunIssueCode.EstimateNotComparable,
                    $"The estimate of '{methodId}' for '{record.StudyId}' is not one that BayesianLogit gives. It needs the kind {EstimateKind.PosteriorMean} and the level {level}.");
            }

            if (posterior is null)
            {
                Add(RunIssueCode.DrawsUnavailable, $"There are no draws for '{record.StudyId}'. The record does not hold them, so load their own file.");
                return null;
            }

            // The number of workers does not change the draws, and a file does not keep it.
            var draws = posterior.Variables.FirstOrDefault(variable => variable.Name == BayesianLogit.Estimands);
            if (draws?.Length == method.EstimandIds.Count &&
                posterior.Options with { MaxDegreeOfParallelism = -1 } == recipe.ToOptions(record.Request.Seed, -1) &&
                details.TryGetText(DrawFingerprint.Detail, out var expected) && expected == DrawFingerprint.Compute(draws))
            {
                if (isKnown && !IsFrom(effect, draws, FindElement(method)))
                {
                    Add(RunIssueCode.EstimateNotComparable,
                        $"The estimate of '{methodId}' for '{record.StudyId}' is not the one that its draws give. The mean or a limit differs.");
                }

                return draws;
            }

            Add(RunIssueCode.DrawsUnavailable, $"The draws for '{record.StudyId}' are not the ones that its record describes. Load the file from the same run.");
            return null;
        }

        int FindElement(MethodSpec method) => method.EstimandIds.Index().First(item => item.Item == estimandId).Index;

        ReportedEffect? Subtract()
        {
            // Without a blocking issue the two methods are equal, so one level and one position serve both studies.
            var element = FindElement(first.Method);
            var difference = ProductPrecision.Measure(a!, b!, element, (1 - first.Level) / 2);
            if (!double.IsFinite(difference.Mean) || !double.IsFinite(difference.Lower.Value) || !double.IsFinite(difference.Upper.Value))
            {
                Add(RunIssueCode.EstimateNotComparable, $"The change or its interval is too large for a number.");
                return null;
            }

            // The variance of a difference of independent numbers is the sum of their variances.
            var (one, two) = (a!.Summary(element), b!.Summary(element));
            var details = MethodValues.Empty.With(BayesianLogit.ProbabilityPositive, difference.Positive.Value);
            details = BayesianLogit.AddNumber(details, BayesianLogit.PosteriorDeviation, double.Hypot(one.StandardDeviation, two.StandardDeviation));
            details = BayesianLogit.AddNumber(details, BayesianLogit.EstimateError, double.Hypot(one.MonteCarloStandardError, two.MonteCarloStandardError));
            details = BayesianLogit.AddNumber(details, BayesianLogit.LowerError, difference.Lower.Error, difference.Lower.Failure);
            details = BayesianLogit.AddNumber(details, BayesianLogit.UpperError, difference.Upper.Error, difference.Upper.Failure);
            details = BayesianLogit.AddNumber(details, BayesianLogit.ProbabilityError, difference.Positive.Error, difference.Positive.Failure);
            return ReportedEffect.Create(estimandId, EstimateKind.PosteriorMean, difference.Mean, first.Level, difference.Lower.Value,
                difference.Upper.Value, details);
        }
    }

    /// <summary>Gets whether the draws have the mean and the limits of an estimate, except for rounding on another processor.</summary>
    private static bool IsFrom(ReportedEffect effect, VariableDraws draws, int element)
    {
        var summary = draws.Summary(element, effect.Level);
        var most = Rounding * draws.Draws(element).Max(Math.Abs);
        return IsNear(effect.Estimate, summary.Mean) && IsNear(effect.Lower, summary.Lower) && IsNear(effect.Upper, summary.Upper);

        bool IsNear(double recorded, double expected) => Math.Abs(recorded - expected) <= most;
    }

    /// <summary>Shows both estimates, the change and its probability, the evidence for independence and the issues.</summary>
    /// <remarks>
    /// The first table has the original, the replication and the change. A sentence then gives the probability that the change is
    /// above zero. It is left out if there is no change. <see cref="ContentOptions.MaxRows"/> limits the issues. All three
    /// estimates keep their places.
    /// </remarks>
    /// <param name="options">The formatters, the culture and the limits.</param>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return _pair.ToContent(options, Original, Replication, MethodId, EstimandId, Change,
            Change is not null && Change.Details.TryGetNumber(BayesianLogit.ProbabilityPositive, out var positive)
                ? options.Text($"The probability that the change is above zero is {positive}.") : null);
    }

    /// <summary>Writes the comparison as a table in the invariant culture with the default limits.</summary>
    /// <remarks>A program that needs the numbers can read them from the properties, which keep every digit.</remarks>
    public override string ToString() => TextContentWriter.Render(this);
}
