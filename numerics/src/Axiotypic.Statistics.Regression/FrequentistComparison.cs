// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

/// <summary>Compares the same log odds ratio in an original study and an independent replication.</summary>
/// <remarks>
/// <para>
/// These estimates are on a log scale. For example, a change of zero corresponds to equal estimated
/// odds ratios. Exponentiating the change divides the replication odds ratio by the original odds ratio.
/// </para>
/// An interval that contains zero does not show that the two studies have the same effect. It can also mean that the studies
/// are too small to tell.
/// </remarks>
public sealed class FrequentistComparison : IContentSource
{
    private FrequentistComparison(RunRecord original, RunRecord replication, string methodId, string estimandId, StudyPair pair,
        ReportedEffect? change)
    {
        Original = original;
        Replication = replication;
        MethodId = methodId;
        EstimandId = estimandId;
        OriginalEffect = pair.Original;
        ReplicationEffect = pair.Replication;
        Evidence = pair.Evidence;
        PlanDifferences = pair.PlanDifferences;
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
    public ReportedEffect? OriginalEffect { get; }

    /// <summary>Gets the estimate of the replication, or null if the method gave none. It is here even if there is no change.</summary>
    public ReportedEffect? ReplicationEffect { get; }

    /// <summary>Gets the estimate of the replication minus that of the first study, or null if <see cref="Issues"/> says why there is none.</summary>
    /// <remarks>Its detail <c>standardError</c> is the standard error of the difference.</remarks>
    public ReportedEffect? Change { get; }

    /// <summary>Gets each reason why there is no change, and the notes to report with one.</summary>
    /// <remarks>There is a change only if none of them has <see cref="RunIssue.IsBlocking"/>.</remarks>
    public IReadOnlyList<RunIssue> Issues { get; }

    /// <summary>
    /// Gets why the two studies are independent, in the words of the person who asked for the replication. It is null if the
    /// second record does not replicate the first.
    /// </summary>
    /// <remarks>Nothing checks this statement, and the interval is wrong if it is not true. Report it with the change.</remarks>
    public string? Evidence { get; }

    /// <summary>Gets everything that differs between the two plans, in the order of the file of a plan.</summary>
    public IReadOnlyList<PlanDifference> PlanDifferences { get; }

    /// <summary>Subtracts the estimate of a study from that of its independent replication.</summary>
    /// <remarks>
    /// <para>
    /// Both estimates must come from <see cref="WaldLogit"/>. The variance of the change is the sum of the two variances, because
    /// the studies are independent. The interval has the level of the method and uses the standard normal distribution. See
    /// <see href="https://doi.org/10.1136/bmj.326.7382.219">Altman and Bland (2003)</see>.
    /// </para>
    /// <para>
    /// There is no change in these cases. The replication does not name the first record as the run that it replicates. A study
    /// has no estimate, or not one that this method gives. The two studies have the same counts. The plans differ in something
    /// other than their name, another method or another estimand.
    /// </para>
    /// <para>
    /// The replication request records the study, revision, fingerprints, plan, seed and which methods started. It keeps no earlier
    /// estimates, so this check cannot tell two runs apart if they agree on all those facts.
    /// </para>
    /// </remarks>
    /// <param name="original">The record of the first study.</param>
    /// <param name="replication">The record of a run from <see cref="RunRequest.Replicate"/>.</param>
    /// <param name="methodId">The name of the method in both plans.</param>
    /// <param name="estimandId">The name of the estimand in both plans.</param>
    /// <exception cref="ArgumentException">A plan has no such method, or does not ask it for the estimand, or the method is of another
    /// kind.</exception>
    /// <exception cref="NotSupportedException">A method has a version or settings that this library does not know.</exception>
    public static FrequentistComparison Independent(RunRecord original, RunRecord replication, string methodId, string estimandId)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(methodId);
        ArgumentNullException.ThrowIfNull(estimandId);
        var level = WaldLogit.Read(original.Plan, methodId).Level;
        var laterLevel = WaldLogit.Read(replication.Plan, methodId).Level;
        var pair = StudyPair.Check(original, replication, methodId, estimandId);
        var first = FindError(original, pair.Original, level);
        var second = FindError(replication, pair.Replication, laterLevel);
        var change = pair.Issues.Exists(issue => issue.IsBlocking) ? null : Subtract();
        return new FrequentistComparison(original, replication, methodId, estimandId, pair, change);

        // A person can record an estimate without WaldLogit, so check that it is one that WaldLogit gives.
        double FindError(RunRecord record, ReportedEffect? effect, double expected)
        {
            if (effect is null)
            {
                return double.NaN;
            }

            if (effect.Kind == EstimateKind.MaximumLikelihood && effect.Level == expected &&
                effect.Details.TryGetNumber(WaldLogit.StandardError, out var error) && error > 0)
            {
                return error;
            }

            pair.Issues.Add(new RunIssue(RunIssueCode.EstimateNotComparable, FormattableString.Invariant(
                $"The estimate of '{methodId}' for '{record.StudyId}' is not one that WaldLogit gives. It needs the kind {EstimateKind.MaximumLikelihood}, the level {expected} and a positive '{WaldLogit.StandardError}'.")));
            return double.NaN;
        }

        ReportedEffect? Subtract()
        {
            var difference = pair.Replication!.Estimate - pair.Original!.Estimate;
            var error = double.Hypot(first, second);
            var (lower, upper) = StudentTInference.GetCentralInterval(difference, error,
                StudentTInference.GetCentralQuantile(MarginalEstimate.Reference(null), level));
            if (double.IsFinite(error) && double.IsFinite(lower) && double.IsFinite(upper))
            {
                return ReportedEffect.Create(estimandId, EstimateKind.MaximumLikelihood, difference, level, lower, upper,
                    MethodValues.Empty.With(WaldLogit.StandardError, error));
            }

            pair.Issues.Add(new RunIssue(RunIssueCode.EstimateNotComparable, "The change or its interval is too large for a number."));
            return null;
        }
    }

    /// <summary>Shows both estimates, the change, the evidence for independence and the issues.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the issues. All three estimates keep their places.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        (string Study, ReportedEffect? Effect)[] rows =
        [
            ($"Original '{Original.StudyId}'", OriginalEffect),
            ($"Replication '{Replication.StudyId}'", ReplicationEffect),
            ("Change", Change),
        ];
        var table = new TableBlock(TableBlock.Create(options, rows, new("Study", row => row.Study),
            new("Estimate", row => row.Effect is null ? "none" : row.Effect.Estimate),
            new("Lower", row => row.Effect?.Lower), new("Upper", row => row.Effect?.Upper),
            new("Level", row => row.Effect?.Level)))
        {
            Title = $"Estimand '{EstimandId}', method '{MethodId}'",
            Notes = ["Change is the replication estimate minus the original estimate."],
        };
        var content = RichContent.Create(table);
        if (Evidence is not null)
        {
            content = content.Add(new ParagraphBlock($"Why the studies are independent: {Evidence}"));
        }

        return content.WithIssues(options, Issues);
    }

    /// <summary>Writes the comparison as a table in the invariant culture with the default limit on issues.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
