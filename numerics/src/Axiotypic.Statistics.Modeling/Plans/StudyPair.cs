// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        if (parent is null)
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

    /// <summary>Lists both estimates, the change, other lines about the change, why the studies are independent, and each issue.</summary>
    public string Describe(RunRecord original, RunRecord replication, string methodId, string estimandId, ReportedEffect? change, params string[] aboutChange)
    {
        var lines = new List<string>
        {
            $"Estimand '{estimandId}', method '{methodId}'",
            $"Original '{original.StudyId}': {Show(Original)}",
            $"Replication '{replication.StudyId}': {Show(Replication)}",
            $"Change: {Show(change)}",
        };
        lines.AddRange(aboutChange);
        if (Evidence is not null)
        {
            lines.Add($"Why the studies are independent: {Evidence}");
        }

        lines.AddRange(Issues.Select(issue => issue.ToString()));
        return string.Join('\n', lines.Select(PlanText.Escape));

        static string Show(ReportedEffect? effect) => effect is null ? "none"
            : FormattableString.Invariant($"{effect.Estimate}, from {effect.Lower} to {effect.Upper} at level {effect.Level}");
    }
}
