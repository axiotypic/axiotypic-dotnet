// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// Everything a person enters on the causal graph page: the graph, the question and the study. Only <see cref="GetProblems"/>
/// says whether there can be results.
/// </summary>
public sealed record CausalInputs
{
    /// <summary>The fewest people in a study. An analysis that adjusts for every variable still needs some to spare.</summary>
    public const int FewestPeople = 20;

    /// <summary>The most people in a study.</summary>
    public const int MostPeople = 100_000;

    /// <summary>The significance level of the one-sided test.</summary>
    public const double Level = 0.025;

    /// <summary>What affects what.</summary>
    public required CausalGraph Graph { get; init; }

    /// <summary>The variable whose effect is the question, or null before a person chooses one.</summary>
    public int? Cause { get; init; }

    /// <summary>The variable that it may change, or null before a person chooses one.</summary>
    public int? Outcome { get; init; }

    /// <summary>The variables in which the analysis compares like with like.</summary>
    public ImmutableSortedSet<int> Adjusted { get; init; } = [];

    /// <summary>The number of people in the study. It is <see cref="double.NaN"/> while its box is empty.</summary>
    public double People { get; init; } = 150;

    /// <summary>The power that is wanted, in percent.</summary>
    public double TargetPercent { get; init; } = 80;

    /// <summary>A made-up study of tutoring, for a first look at the page.</summary>
    public static CausalInputs Example { get; } = CreateExample();

    internal double Target => TargetPercent / 100;

    /// <summary>The variables that the analysis could adjust for, whether or not they are measured.</summary>
    public IEnumerable<GraphVariable> Others => Graph.Variables.Where(variable => variable.Id != Cause && variable.Id != Outcome);

    /// <summary>The variables that a person can choose as the cause.</summary>
    public IEnumerable<GraphVariable> CauseChoices => GetChoices(Cause, Outcome);

    /// <summary>The variables that a person can choose as the outcome.</summary>
    public IEnumerable<GraphVariable> OutcomeChoices => GetChoices(Outcome, Cause);

    /// <summary>What a person has to change before there can be results. It is empty if the inputs are complete.</summary>
    public ImmutableArray<InputProblem> GetProblems()
    {
        var problems = ImmutableArray.CreateBuilder<InputProblem>();
        Require(nameof(Cause), Cause is not null, "Choose the cause.");
        Require(nameof(Outcome), Outcome is not null, "Choose the outcome.");
        foreach (var (field, id) in new[] { (nameof(Cause), Cause), (nameof(Outcome), Outcome) })
        {
            Require(field, id is null || Graph[id.Value].IsMeasured, "The study has to measure this variable.");
        }

        Require(nameof(People), People is >= FewestPeople and <= MostPeople && double.IsInteger(People),
            $"Enter a whole number from {FewestPeople} to {StudyText.Count(MostPeople)}.");
        Require(nameof(TargetPercent), Target > Level && TargetPercent <= 99.9, "Enter a target above 2.5, up to 99.9.");
        return problems.ToImmutable();

        void Require(string field, bool isMet, string message)
        {
            if (!isMet)
            {
                problems.Add(new(field, message));
            }
        }
    }

    // The study can only ask about what it measures. A variable that is no longer measured stays until somebody chooses. If one end of
    // the question is open, the other end is not a choice for it, because it would only move and leave its own place open.
    private IEnumerable<GraphVariable> GetChoices(int? selected, int? other) => Graph.Variables.Where(variable =>
        (variable.IsMeasured || variable.Id == selected) && (selected is not null || variable.Id != other));

    /// <summary>Uses another graph. The question loses the variables that the graph no longer has.</summary>
    /// <param name="graph">The new graph.</param>
    public CausalInputs WithGraph(CausalGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return this with
        {
            Graph = graph,
            Cause = Cause is { } cause && graph.Find(cause) is not null ? cause : null,
            Outcome = Outcome is { } outcome && graph.Find(outcome) is not null ? outcome : null,
            Adjusted = [.. Adjusted.Where(id => graph.Find(id) is { IsMeasured: true })],
        };
    }

    /// <summary>Asks about another cause. If it was the outcome, the two change places.</summary>
    /// <param name="id">The cause.</param>
    public CausalInputs WithCause(int id) => this with
    {
        Cause = Graph[id].Id,
        Outcome = Outcome == id ? Cause : Outcome,
        Adjusted = Adjusted.Remove(id),
    };

    /// <summary>Asks about another outcome. If it was the cause, the two change places.</summary>
    /// <param name="id">The outcome.</param>
    public CausalInputs WithOutcome(int id) => this with
    {
        Outcome = Graph[id].Id,
        Cause = Cause == id ? Outcome : Cause,
        Adjusted = Adjusted.Remove(id),
    };

    /// <summary>Adjusts for a variable, or stops doing so.</summary>
    /// <param name="id">A measured variable that is not part of the question.</param>
    /// <param name="isAdjusted">Whether to adjust for it.</param>
    /// <exception cref="ArgumentException">The analysis cannot adjust for the variable.</exception>
    public CausalInputs WithAdjusted(int id, bool isAdjusted) =>
        !isAdjusted ? this with { Adjusted = Adjusted.Remove(id) }
        : Graph[id].IsMeasured && id != Cause && id != Outcome ? this with { Adjusted = Adjusted.Add(id) }
        : throw new ArgumentException("The analysis cannot adjust for this variable.", nameof(id));

    /// <summary>Whether the results of other inputs also hold for these. The places of the variables make no difference.</summary>
    /// <param name="other">The other inputs.</param>
    public bool HasSameResults(CausalInputs other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return HasSameNeeds(other) && People.Equals(other.People) && Adjusted.SetEquals(other.Adjusted);
    }

    /// <summary>Whether each choice of variables needs as many people as it does with other inputs.</summary>
    /// <param name="other">The other inputs.</param>
    internal bool HasSameNeeds(CausalInputs other) => Cause == other.Cause && Outcome == other.Outcome
        && TargetPercent.Equals(other.TargetPercent) && Graph.Arrows.SequenceEqual(other.Graph.Arrows)
        && Graph.Variables.Select(IgnorePlace).SequenceEqual(other.Graph.Variables.Select(IgnorePlace));

    private static GraphVariable IgnorePlace(GraphVariable variable) => variable with { X = 0, Y = 0 };

    private static CausalInputs CreateExample()
    {
        const int Grade = 0, Version = 1, Distance = 2, Tutoring = 3, Practice = 4, Score = 5, Reply = 6;
        return new()
        {
            Graph = CausalGraph.Create(
                [
                    new(Grade, "Prior grade", true, 0.5, 0),
                    new(Version, "Exam version", true, 1, 0.02),
                    new(Distance, "Distance", true, 0, 0.02),
                    new(Tutoring, "Tutoring", true, 0.16, 0.37),
                    new(Practice, "Practice", true, 0.5, 0.68),
                    new(Score, "Score", true, 0.84, 0.37),
                    new(Reply, "Survey reply", true, 0.5, 1),
                ],
                [
                    new(Grade, Tutoring, 0.4), new(Distance, Tutoring, -0.4), new(Tutoring, Practice, 0.4),
                    new(Grade, Score, 0.4), new(Version, Score, 0.45), new(Practice, Score, 0.2), new(Tutoring, Score, 0.12),
                    new(Tutoring, Reply, 0.3), new(Score, Reply, 0.3),
                ]),
            Cause = Tutoring,
            Outcome = Score,
            Adjusted = [Grade, Version],
        };
    }
}
