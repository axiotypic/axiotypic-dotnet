// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What each attempt in a <see cref="StudyHistory"/> answered to one question. It never changes.</summary>
/// <remarks>
/// It has every attempt, also one that failed or that asked something else. Report all of them. If you
/// pick one after you have seen them, its interval does not take that choice into account.
/// </remarks>
public sealed class AttemptComparison : IContentSource
{
    internal AttemptComparison(StudyHistory history, Estimand estimand)
    {
        Estimand = estimand;
        Estimates = ImmutableCollectionsMarshal.AsImmutableArray(history.Attempts.SelectMany(attempt => Read(history.Primary, attempt)).ToArray());
        Notes = ImmutableCollectionsMarshal.AsImmutableArray(FindSharedStreams(history.Attempts).ToArray());
    }

    /// <summary>Gets the question, as the plan of the first run states it.</summary>
    public Estimand Estimand { get; }

    /// <summary>Gets one item for each method that an attempt asked, in the order of the attempts and then of the plan.</summary>
    /// <remarks>An attempt that asked no method has one item with no method.</remarks>
    public IReadOnlyList<AttemptedEstimate> Estimates { get; }

    /// <summary>Gets a note for each method that used random numbers of an earlier attempt, or that could have.</summary>
    /// <remarks>
    /// It does not make an estimate wrong. Two attempts with the same random numbers have errors from sampling that go together,
    /// so a small difference between them does not show that either has enough draws.
    /// </remarks>
    public IReadOnlyList<RunIssue> Notes { get; }

    /// <summary>Shows the attempts in a table, and then each reason for a missing estimate and each note.</summary>
    /// <param name="options">Its limit on rows applies to the reasons and notes, and never to the attempts.</param>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var content = RichContent.Create(new TableBlock(TableBlock.Create(options, Estimates,
            new("Attempt", item => item.Attempt.Number), new("Plan", item => item.Attempt.Record.Plan.Id),
            new("Kind", item => item.Attempt.Record.Request.Reanalyzed is { } link ? link.Kind.ToString() : "First run"),
            new("Method", item => item.MethodId ?? "none"),
            new("Estimate", item => item.Effect is null ? "none" : item.Effect.Estimate) { Alignment = CellAlignment.End },
            new("Lower", item => item.Effect?.Lower), new("Upper", item => item.Effect?.Upper),
            new("Level", item => item.Effect?.Level)))
        {
            Title = $"Estimand '{Estimand.Id}'",
            Notes = ["Every estimate comes from the same data, so they are not independent evidence."],
        });
        var issues = Estimates.Select(item => item.Issue).OfType<RunIssue>().Concat(Notes).ToArray();
        return issues.Length == 0 ? content : content.Add(PlanContent.Table(options, issues, issues.Length,
            new("Issue", issue => issue.Code), new("Message", issue => issue.Message)));
    }

    /// <summary>Writes the comparison in the invariant culture with the default row limit.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private IEnumerable<AttemptedEstimate> Read(StudyAttempt primary, StudyAttempt attempt)
    {
        var plan = attempt.Record.Plan;
        var methods = plan.Methods.Where(method => method.EstimandIds.Contains(Estimand.Id, StringComparer.Ordinal)).ToArray();
        if (methods.Length == 0)
        {
            yield return new AttemptedEstimate(attempt, null, null, new RunIssue(RunIssueCode.EstimateUnavailable,
                $"Attempt {attempt.Number} asked no method for '{Estimand.Id}'."));
            yield break;
        }

        var changes = PlanDifference.Find(primary.Record.Plan, plan).Where(ChangesQuestion).ToArray();
        foreach (var method in methods)
        {
            var outcome = attempt.Record.Outcomes.First(outcome => outcome.MethodId == method.Id);
            var issue = outcome.Status != MethodStatus.Succeeded
                ? Issue(RunIssueCode.EstimateUnavailable, method,
                    $"Attempt {attempt.Number}: the method '{method.Id}' gave no estimate. Its status is {outcome.Status}.{(outcome.Reason is { } reason ? $" {reason}" : "")}")
                : changes.Length == 0 ? null
                : Issue(RunIssueCode.EstimateNotComparable, method,
                    $"Attempt {attempt.Number}: '{Estimand.Id}' is not the question of the first run. The differences: {PlanBinder.List(changes)}.");
            yield return new AttemptedEstimate(attempt, method.Id, issue is null ? attempt.Record.Effect(method.Id, Estimand.Id) : null, issue);
        }
    }

    private static RunIssue Issue(RunIssueCode code, MethodSpec method, string message, bool isBlocking = true) =>
        new(code, message, isBlocking) { MethodId = method.Id };

    // The model, the priors, the coding and the method can all change and leave the question as it is. The outcome, the two
    // profiles and the units of their numbers cannot.
    private bool ChangesQuestion(PlanDifference difference) => difference.Part switch
    {
        PlanPart.Response => true,
        PlanPart.Estimand => difference.Name == Estimand.Id && difference.Field != "allowExtrapolation",
        PlanPart.Unit => Estimand.First.Names.Contains(difference.Name) || Estimand.Second.Names.Contains(difference.Name),
        _ => false,
    };

    private IEnumerable<RunIssue> FindSharedStreams(IReadOnlyList<StudyAttempt> attempts)
    {
        for (var later = 1; later < attempts.Count; later++)
        {
            var record = attempts[later].Record;
            var notes = new Dictionary<string, RunIssue>(StringComparer.Ordinal);
            for (var i = 0; i < later; i++)
            {
                var earlier = attempts[i].Record;
                foreach (var (method, other, code) in ParentRun.FindStreamIssues(Started(earlier), earlier.Request.Seed, record.Plan, record.Request.Seed))
                {
                    // One note for each method is enough to look at its seed. A sure overlap says more than an unknown one.
                    if (IsAsked(method) && Started(record).Contains(method) &&
                        (!notes.TryGetValue(method.Id, out var note) || (note.Code != code && code == RunIssueCode.StreamOverlap)))
                    {
                        notes[method.Id] = Issue(code, method, code == RunIssueCode.StreamOverlap
                            ? $"Attempt {later + 1}: the method '{method.Id}' used some of the same random numbers as '{other.Id}' in attempt {i + 1}."
                            : $"Attempt {later + 1}: nobody can tell whether the method '{method.Id}' used the same random numbers as '{other.Id}' in attempt {i + 1}.",
                            isBlocking: false);
                    }
                }
            }

            foreach (var method in record.Plan.Methods)
            {
                if (notes.TryGetValue(method.Id, out var note))
                {
                    yield return note;
                }
            }
        }

        bool IsAsked(MethodSpec method) => method.EstimandIds.Contains(Estimand.Id, StringComparer.Ordinal);
        static MethodSpec[] Started(RunRecord record) => [.. record.Plan.Methods.Where((_, i) => record.Outcomes[i].HasStarted)];
    }
}
