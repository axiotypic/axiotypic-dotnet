// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The checks that every comparison of a study with its replication needs, whatever the method.</summary>
internal sealed class StudyPair
{
    private StudyPair(IReadOnlyList<PlanDifference> planDifferences, string? evidence, List<RunIssue> issues, ReportedEffect? original, ReportedEffect? replication)
    {
        PlanDifferences = planDifferences;
        Evidence = evidence;
        Issues = issues;
        Original = original;
        Replication = replication;
    }

    /// <summary>Gets what differs between the two plans.</summary>
    public IReadOnlyList<PlanDifference> PlanDifferences { get; }

    /// <summary>Gets why the two studies are independent, or null if the second does not replicate the first.</summary>
    public string? Evidence { get; }

    /// <summary>Gets each reason to hold back the comparison, and the notes to report with it.</summary>
    public List<RunIssue> Issues { get; }

    /// <summary>Gets the estimate of the first study, or null if the method gave none.</summary>
    public ReportedEffect? Original { get; }

    /// <summary>Gets the estimate of the second study, or null if the method gave none.</summary>
    public ReportedEffect? Replication { get; }

    /// <summary>Checks two records. Each plan must have the method.</summary>
    /// <exception cref="ArgumentException">A plan does not ask the method for the estimand.</exception>
    public static StudyPair Check(RunRecord original, RunRecord replication, string methodId, string estimandId)
    {
        foreach (var record in (ReadOnlySpan<RunRecord>)[original, replication])
        {
            if (!record.Plan.FindMethod(methodId)!.EstimandIds.Contains(estimandId, StringComparer.Ordinal))
            {
                throw new ArgumentException(PlanText.Escape($"The plan of '{record.StudyId}' does not ask '{methodId}' for the estimand '{estimandId}'."),
                    nameof(estimandId));
            }
        }

        var differences = PlanDifference.Find(original.Plan, replication.Plan);
        var issues = new List<RunIssue>();
        var parent = replication.Request.Parent;
        var mismatch = parent?.FindMismatch(original);
        if (replication.Request.Reanalyzed is not null)
        {
            issues.Add(new RunIssue(RunIssueCode.NotAReplication, original.StudyId == replication.StudyId
                ? $"The later record analyzes the study '{replication.StudyId}' again. Both estimates come from the same data, so they are not independent."
                : $"The record of '{replication.StudyId}' analyzes that study again, and does not say that it is independent of '{original.StudyId}'."));
        }
        else if (parent is null)
        {
            issues.Add(new RunIssue(RunIssueCode.NotAReplication,
                $"The record of '{replication.StudyId}' does not say that it replicates another study, so nothing says that the two are independent. " +
                "Make the request with RunRequest.Replicate."));
        }
        else if (mismatch is not null)
        {
            issues.Add(new RunIssue(RunIssueCode.NotAReplication,
                $"The study '{replication.StudyId}' replicates another run. The {mismatch} of that run differs from the one in the record of '{original.StudyId}'."));
        }
        else
        {
            issues.AddRange(replication.Notes.Where(note => note.Scope == IssueScope.Comparison).Select(note =>
                note.Code != RunIssueCode.PlanChanged || differences.Any(IsUsed) ? note
                    : new RunIssue(RunIssueCode.PlanChanged,
                        $"The plan differs from that of '{original.StudyId}', in parts that this comparison does not use. The differences: {PlanBinder.List(differences)}.",
                        isBlocking: false)));
        }

        return new StudyPair(differences, mismatch is null ? parent?.Evidence : null, issues,
            FindEffect(original), FindEffect(replication));

        // Another method or another estimand has no effect on this one. The rest of the plan can.
        bool IsUsed(PlanDifference difference) => difference.Part switch
        {
            PlanPart.Id => false,
            PlanPart.Method => difference.Name == methodId,
            PlanPart.Estimand => difference.Name == estimandId,
            _ => true,
        };

        ReportedEffect? FindEffect(RunRecord record)
        {
            if (record.MethodSucceeded(methodId))
            {
                return record.Effect(methodId, estimandId);
            }

            var outcome = record.Outcomes.First(outcome => outcome.MethodId == methodId);
            issues.Add(new RunIssue(RunIssueCode.EstimateUnavailable,
                $"The method '{methodId}' gave no estimate for '{record.StudyId}'. Its status is {outcome.Status}.{(outcome.Reason is { } reason ? $" {reason}" : "")}"));
            return null;
        }
    }

    /// <summary>Shows both estimates and the change in a table, then a sentence about the change, the evidence and each issue.</summary>
    /// <param name="options">Its limit on rows applies to the issues, and never to the estimates.</param>
    /// <param name="original">The record of the first study.</param>
    /// <param name="replication">The record of the second study.</param>
    /// <param name="methodId">The name of the method.</param>
    /// <param name="estimandId">The name of the estimand.</param>
    /// <param name="change">The change, or null if there is none.</param>
    /// <param name="aboutChange">What else to say about the change, or null for nothing.</param>
    public RichContent ToContent(ContentOptions options, RunRecord original, RunRecord replication, string methodId, string estimandId,
        ReportedEffect? change, RichText? aboutChange = null)
    {
        (string Study, ReportedEffect? Effect)[] rows =
        [
            ($"Original '{original.StudyId}'", Original),
            ($"Replication '{replication.StudyId}'", Replication),
            ("Change", change),
        ];

        // A narrow terminal keeps a number on one line only in a column that is aligned at the end. "none" would change that.
        var content = RichContent.Create(new TableBlock(TableBlock.Create(options, rows, new("Study", row => row.Study),
            new("Estimate", row => row.Effect is null ? "none" : row.Effect.Estimate) { Alignment = CellAlignment.End },
            new("Lower", row => row.Effect?.Lower), new("Upper", row => row.Effect?.Upper),
            new("Level", row => row.Effect?.Level)))
        {
            Title = $"Estimand '{estimandId}', method '{methodId}'",
            Notes = ["Change is the replication estimate minus the original estimate."],
        });
        if (aboutChange is not null)
        {
            content = content.Add(new ParagraphBlock(aboutChange));
        }

        if (Evidence is not null)
        {
            content = content.Add(new ParagraphBlock($"Why the studies are independent: {Evidence}"));
        }

        return content.WithIssues(options, Issues, inComparison: true);
    }
}
