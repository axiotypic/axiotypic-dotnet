// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using static StudyDesigner.Core.Causal.GraphText;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Causal;

/// <summary>Everything that the causal graph page says. An app only has to lay it out.</summary>
public sealed record CausalPage
{
    private const int ShownValidChoices = 4;
    private const int ShownBadChoices = 2;

    /// <summary>The inputs that the page belongs to.</summary>
    public required CausalInputs Inputs { get; init; }

    /// <summary>The results behind the page, or null if the inputs have problems.</summary>
    public CausalAnalysis? Analysis { get; init; }

    /// <summary>Whether the analysis answers the question.</summary>
    public required CausalNotice Notice { get; init; }

    /// <summary>The most important numbers.</summary>
    public ImmutableArray<CausalTile> Tiles { get; init; } = [];

    /// <summary>The variables that the analysis could adjust for.</summary>
    public required ImmutableArray<CandidateRow> Candidates { get; init; }

    /// <summary>The regression of the analysis, or an empty text.</summary>
    public string Regression { get; init; } = "";

    /// <summary>Changes to the valid choice that needs the fewest people. It is null if there is none or it is chosen.</summary>
    public Suggestion? UseBest { get; init; }

    /// <summary>How to read <see cref="Choices"/>, or <see cref="Remedies"/> if there are any.</summary>
    public string ChoicesSubtitle { get; init; } = "";

    /// <summary>The headings of <see cref="Choices"/>.</summary>
    public ImmutableArray<string> ChoiceHeadings { get; init; } = [];

    /// <summary>What each choice costs. It is empty if no choice is valid.</summary>
    public ImmutableArray<ChoiceRow> Choices { get; init; } = [];

    /// <summary>The heading of <see cref="Remedies"/>.</summary>
    public string RemediesTitle { get; init; } = "";

    /// <summary>The changes to the study after which a choice is valid. It is empty if one is valid already.</summary>
    public ImmutableArray<RemedyRow> Remedies { get; init; } = [];

    /// <summary>What to do with <see cref="FrontDoor"/>, and what it finds.</summary>
    public string FrontDoorSubtitle { get; init; } = "";

    /// <summary>The regressions of an analysis that works although no choice is valid. It is empty if there is none.</summary>
    public ImmutableArray<FrontDoorRow> FrontDoor { get; init; } = [];

    /// <summary>What has to be true for <see cref="FrontDoor"/>.</summary>
    public string FrontDoorCaution { get; init; } = "";

    /// <summary>How to read <see cref="Predictions"/>.</summary>
    public string PredictionsSubtitle { get; init; } = "";

    /// <summary>What the data should show if the graph is right.</summary>
    public ImmutableArray<PredictionRow> Predictions { get; init; } = [];

    /// <summary>The page before there are results: what is still missing.</summary>
    /// <param name="inputs">Inputs with a problem.</param>
    public static CausalPage ForProblems(CausalInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var problems = inputs.GetProblems();
        var missing = (inputs.Cause, inputs.Outcome) switch
        {
            (null, null) => "the cause and the outcome",
            (null, _) => "the cause",
            (_, null) => "the outcome",
            _ => null,
        };
        return new()
        {
            Inputs = inputs,
            Candidates = GetCandidates(inputs),
            Notice = missing is not null
                ? new(NoticeLevel.Information, "Start with the question",
                    $"Choose {missing}. The results appear here.")
                : problems is [var only]
                    ? new(NoticeLevel.Problem, "One input needs a change", only.Message)
                    : new(NoticeLevel.Problem, "Some inputs need a change", "Each of them says what to enter."),
        };
    }

    /// <summary>Puts the results into words.</summary>
    /// <param name="analysis">The results.</param>
    public static CausalPage Create(CausalAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        var inputs = analysis.Inputs;
        var page = new CausalPage
        {
            Inputs = inputs,
            Analysis = analysis,
            Candidates = GetCandidates(inputs, analysis),
            Notice = GetNotice(analysis),
            Regression = $"{Lower(inputs.Outcome!.Value)} ~ {string.Join(" + ",
                analysis.Current.Adjusted.Prepend(inputs.Cause!.Value).Select(Lower))}",
            UseBest = analysis.Best is { } best && !inputs.Adjusted.SetEquals(best.Adjusted)
                ? new("Use the best choice", inputs with { Adjusted = [.. best.Adjusted] })
                : null,
            PredictionsSubtitle = analysis.Predictions.IsEmpty
                ? "Every pair of measured variables can have a link in this graph, so data cannot show that it is wrong."
                : "If the graph is right, these pairs have no link. Test them before you trust it.",
            Predictions = [.. analysis.Predictions.Select(DescribePair)],
        };
        if (analysis.Impossible is not null)
        {
            return page;
        }

        page = page with { Tiles = GetTiles(analysis) };
        string[] sizes = [$"Power with {Count((int)inputs.People)}", $"People for {Target(inputs)}"];
        return analysis.HasAnswer
            ? page with
            {
                ChoicesSubtitle = GetChoicesSubtitle(analysis),
                ChoiceHeadings = ["Adjust for", "Finds", .. sizes],
                Choices = GetChoices(analysis),
            }
            : (analysis.FrontDoor is { } frontDoor ? Describe(page, frontDoor) : page) with
            {
                RemediesTitle = analysis.FrontDoor is null ? "What would make adjusting work" : "Other ways to answer it",
                ChoicesSubtitle = (analysis.Remedies.IsEmpty
                    ? "No choice works in this graph, and measuring more would not help."
                    : analysis.Remedies.Length == 1
                        ? "No choice works in this graph. This change gives one that does."
                        : "No choice works in this graph. Each of these changes gives one that does.") +
                    (analysis.FrontDoor is null && !analysis.EffectArrows.IsEmpty
                        ? " Another kind of analysis may work without a change, because the page does not look for all of them."
                        : ""),
                ChoiceHeadings = ["Change", "Then", .. sizes],
                Remedies = [.. analysis.Remedies.Select(remedy => Describe(analysis, remedy))],
            };

        string Lower(int id) => InSentence(inputs.Graph[id].Name);

        PredictionRow DescribePair(Prediction prediction) => new(
            $"{inputs.Graph[prediction.First].Name} and {Lower(prediction.Second)}",
            prediction.Alike.IsEmpty ? "among all people" : $"among people with the same {Names(inputs, prediction.Alike)}");
    }

    /// <summary>
    /// The same study for the power and assurance page. A gain there is in points, for one standard deviation more of the cause.
    /// </summary>
    /// <param name="inputs">The inputs of that page. They say how many points one standard deviation of the outcome is.</param>
    /// <returns>The inputs, or null if the analysis does not answer the question or has nothing to find.</returns>
    public StudyInputs? CreateStudy(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (Analysis is not { Current: { IsValid: true, Spread: > 0 } choice } || !HasEffect(Analysis))
        {
            return null;
        }

        // If the gain would be too small or too large for that page, the study gets the usual points. Every effect fits those.
        var effect = double.Abs(Analysis.Effect);
        var points = inputs.StandardDeviation is >= StudyInputs.SmallestAmount and <= StudyInputs.LargestAmount
            && effect * inputs.StandardDeviation is >= StudyInputs.SmallestRegressionAmount and <= StudyInputs.LargestAmount
            ? inputs.StandardDeviation
            : new StudyInputs().StandardDeviation;
        var gain = Round(effect * points);
        return inputs with
        {
            Design = StudyDesign.Regression,
            Regression = new(Inputs.Graph[Inputs.Cause!.Value].Name, Inputs.Graph[Inputs.Outcome!.Value].Name,
                [.. choice.Adjusted.Select(id => Inputs.Graph[id].Name)], choice.Spread, LowersOutcome: Analysis.Effect < 0),
            Gain = gain,
            StandardDeviation = points,
            GainStandardDeviation = double.Max(StudyInputs.SmallestRegressionAmount, Round(gain / 2)),
            Analysis = AnalysisKind.PValue,
            Claim = StudyClaim.GainOnly,
            Level = CausalInputs.Level,
            Size = Inputs.People,
            TargetPercent = Inputs.TargetPercent,
        };

        // Six decimals, or six digits if the amount is small.
        static double Round(double amount) =>
            double.Round(amount, int.Clamp(5 - (int)double.Floor(double.Log10(amount)), 6, 15));
    }

    internal static string Target(CausalInputs inputs) => Entered(inputs.TargetPercent) + "%";

    /// <summary>The names of a choice at the start of a line: "Prior grade and exam version".</summary>
    internal static string Title(CausalInputs inputs, IReadOnlyList<int> ids) => ids.Count == 0
        ? "Nothing"
        : List([.. ids.Select((id, i) => i == 0 ? inputs.Graph[id].Name : InSentence(inputs.Graph[id].Name))]);

    private static string Names(CausalInputs inputs, IEnumerable<int> ids) =>
        List([.. ids.Select(id => InSentence(inputs.Graph[id].Name))]);

    private static bool HasEffect(CausalAnalysis analysis) => double.Abs(analysis.Effect) > CausalAnalyst.SmallestEffect;

    /// <summary>
    /// The variables that an analysis could adjust for. This needs no results, so the page can show it at once. With results, it also
    /// says which variables save people.
    /// </summary>
    /// <param name="inputs">The inputs, complete or not.</param>
    /// <param name="analysis">The last results, or null. They can belong to earlier inputs.</param>
    public static ImmutableArray<CandidateRow> GetCandidates(CausalInputs inputs, CausalAnalysis? analysis = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var best = analysis?.Inputs.HasSameNeeds(inputs) == true ? analysis.Best : null;
        return [.. inputs.Others.Select(variable =>
            new CandidateRow(variable, GetCaption(inputs, variable, GetSaving(variable.Id)), inputs.Adjusted.Contains(variable.Id)))];

        // How many people the best choice saves with the variable. It is negative if the variable costs people, and zero if one of the
        // two choices is not valid.
        int GetSaving(int id) => best is not null && Find(best.Adjusted.Where(other => other != id)) is { } without
            && Find(best.Adjusted.Append(id)) is { } with
                ? (without.PeopleNeeded ?? int.MaxValue) - (with.PeopleNeeded ?? int.MaxValue)
                : 0;

        Choice? Find(IEnumerable<int> ids)
        {
            var set = ids.ToHashSet();
            return analysis!.Choices.FirstOrDefault(choice => choice.IsValid && set.SetEquals(choice.Adjusted));
        }
    }

    private static string GetCaption(CausalInputs inputs, GraphVariable variable, int saving)
    {
        if (!variable.IsMeasured || inputs is not { Cause: { } cause, Outcome: { } outcome })
        {
            return variable.IsMeasured ? "" : "Not measured";
        }

        var (graph, id) = (inputs.Graph, variable.Id);
        if (graph.Follows(id, outcome))
        {
            return "Follows from " + Names(inputs, graph.Follows(id, cause, without: outcome) ? [cause, outcome] : [outcome]);
        }

        if (graph.Follows(id, cause))
        {
            var carrier = graph.GetBetween(cause, outcome).FirstOrDefault(between => graph.Follows(id, between.Id));
            return !graph.Follows(outcome, id) ? "Follows from " + Names(inputs, [carrier?.Id ?? cause])
                : $"Carries {(graph.Follows(outcome, cause, without: id) ? "part of the" : "the whole")} effect";
        }

        // What only affects the outcome usually saves people, and what only affects the cause costs them. If the effect is small, the
        // number of people hardly changes, and another coefficient can cost more than it saves.
        return (graph.Follows(cause, id), graph.Follows(outcome, id, without: cause)) switch
        {
            (true, true) => "Affects " + Names(inputs, [cause, outcome]),
            (true, false) => $"Affects only {Names(inputs, [cause])}" + (saving < 0 ? ", so it costs people" : ""),
            (false, true) => $"Affects only {Names(inputs, [outcome])}" + (saving > 0 ? ", so it saves people" : ""),
            _ => $"Affects neither {InSentence(graph[cause].Name)} nor {InSentence(graph[outcome].Name)}",
        };
    }

    private static CausalNotice GetNotice(CausalAnalysis analysis)
    {
        var inputs = analysis.Inputs;
        var (cause, outcome) = (InSentence(inputs.Graph[inputs.Cause!.Value].Name), InSentence(inputs.Graph[inputs.Outcome!.Value].Name));
        if (analysis.Impossible is { } impossible)
        {
            return new(NoticeLevel.Problem, "Some effects are too strong",
                $"Together, the causes of {InSentence(inputs.Graph[impossible.Variable].Name)} would explain " +
                $"{Percent(impossible.Explained)} of it. Make one of their effects smaller.");
        }

        if (analysis is { FrontDoor: { } frontDoor, Obstacle: { } obstacle })
        {
            var isOne = frontDoor.Carriers.Length == 1;
            return new(NoticeLevel.Problem, "Adjusting does not work, but a front-door analysis does",
                $"{Explain(inputs, obstacle, isObstacle: true)} But {Names(inputs, frontDoor.Carriers)} " +
                $"{(isOne ? "carries" : "carry")} the whole effect, and an analysis through {(isOne ? "it" : "them")} answers the question.");
        }

        if (analysis.MainFault is { } fault)
        {
            return new(NoticeLevel.Problem,
                analysis.HasAnswer ? "This analysis is biased" : "Adjusting does not answer the question",
                Explain(inputs, fault, isObstacle: !analysis.HasAnswer), GetSuggestion(inputs, fault));
        }

        if (!HasEffect(analysis))
        {
            return new(NoticeLevel.Information, "There is no effect to find", analysis.EffectArrows.IsEmpty
                ? $"Nothing in this graph leads from {cause} to {outcome}."
                : $"The effects of {cause} on {outcome} cancel.");
        }

        return new(NoticeLevel.Success, "This analysis answers the question", inputs.Adjusted.IsEmpty
            ? "No path adds bias, so there is nothing that it has to adjust for."
            : $"Adjusting for {Names(inputs, analysis.Current.Adjusted)} leaves no path that adds bias.");
    }

    private static string Explain(CausalInputs inputs, ChoiceFault fault, bool isObstacle)
    {
        var graph = inputs.Graph;
        var name = graph[fault.Variable].Name;
        var question = Names(inputs, [inputs.Cause!.Value, inputs.Outcome!.Value]);
        return fault.Kind switch
        {
            ChoiceFaultKind.Reversed =>
                $"{name} affects {InSentence(graph[inputs.Cause.Value].Name)}. An analysis cannot tell that from an effect the other way.",
            ChoiceFaultKind.CommonCause when fault.Fix == fault.Variable =>
                $"{name} affects both {question}, and the analysis ignores it.",
            ChoiceFaultKind.CommonCause => $"{name} affects both {question}, and " +
                (graph[fault.Variable].IsMeasured ? "the analysis ignores it." : "it is not measured.") + CloseWithAnother(),
            ChoiceFaultKind.Mediator => $"{name} carries part of the effect, and the analysis removes that part.",
            ChoiceFaultKind.Result => $"{name} follows from {Names(inputs, fault.Sources)}, so adjusting for it adds bias.",
            ChoiceFaultKind.MediatorResult =>
                $"{name} follows from {Names(inputs, fault.Sources)}, which carries part of the effect. Adjusting for it adds bias.",
            _ => $"{name} follows from {Names(inputs, fault.Sources)}. Adjusting for it links the two, and that adds bias." +
                (isObstacle ? " Ignoring it leaves another path open." : CloseWithAnother()),
        };

        string CloseWithAnother() => fault.Fix is { } fix && fix != fault.Variable
            ? $" Adjusting for {InSentence(graph[fix].Name)} closes this path."
            : "";
    }

    private static Suggestion? GetSuggestion(CausalInputs inputs, ChoiceFault fault) => fault switch
    {
        { Fix: null } => null,
        { Fix: { } fix } when !inputs.Adjusted.Contains(fix) => new(
            fix == fault.Variable ? "Adjust for it" : $"Adjust for {InSentence(inputs.Graph[fix].Name)}", inputs.WithAdjusted(fix, true)),
        { Fix: { } fix } => new("Do not adjust for it", inputs.WithAdjusted(fix, false)),
    };

    private static string GetReason(CausalInputs inputs, ChoiceFault fault)
    {
        var name = inputs.Graph[fault.Variable].Name;
        return fault.Kind switch
        {
            ChoiceFaultKind.Reversed => $"{name} affects {InSentence(inputs.Graph[inputs.Cause!.Value].Name)}",
            ChoiceFaultKind.CommonCause => $"{name} affects both",
            ChoiceFaultKind.Mediator => $"{name} carries part of the effect",
            ChoiceFaultKind.Result when fault.Sources.Length == 2 => $"{name} follows from both",
            ChoiceFaultKind.Collider => $"{name} links {Names(inputs, fault.Sources)}",
            _ => $"{name} follows from {Names(inputs, fault.Sources)}",
        };
    }

    private static ImmutableArray<CausalTile> GetTiles(CausalAnalysis analysis)
    {
        var (inputs, choice) = (analysis.Inputs, analysis.Current);
        var (cause, outcome) = (InSentence(inputs.Graph[inputs.Cause!.Value].Name), InSentence(inputs.Graph[inputs.Outcome!.Value].Name));
        var size = $"Size for {Target(inputs)} power";
        ImmutableArray<CausalTile> tiles =
        [
            new("Effect", Effect(analysis.Effect), $"SD of {outcome} per SD of {cause}", ArrowKind.Effect),
            new("This analysis finds", Effect(choice.Finds), GetBias(analysis), choice.IsValid ? null : ArrowKind.Bias),
        ];
        if (!choice.IsValid)
        {
            var wrong = !HasEffect(analysis) ? "would find an effect that is not there"
                : double.Sign(choice.Finds) != double.Sign(analysis.Effect) ? "would point the wrong way"
                : "would still look significant";
            return [.. tiles, new("Power", "Not valid", $"{Percent(choice.Power)} {wrong}"),
                new(size, "None", "More people do not remove bias.")];
        }

        return !HasEffect(analysis)
            ? [.. tiles, new("Power", "None", $"{Percent(CausalInputs.Level)} would be significant by chance"),
                new(size, "None", "There is no effect to find.")]
            : [.. tiles, new("Power", Percent(choice.Power), $"with {Count((int)inputs.People)} people"),
                new(size, People(choice.PeopleNeeded), "people in total")];
    }

    // The numbers on the page add up, so this compares them as the page shows them.
    private static string GetBias(CausalAnalysis analysis)
    {
        if (analysis.Current.IsValid)
        {
            return "no bias";
        }

        var bias = double.Round(analysis.Current.Finds, 2) - double.Round(analysis.Effect, 2);
        return double.Abs(bias) < 0.005 ? "too close to see, but biased" : $"too {(bias > 0 ? "high" : "low")} by {Effect(double.Abs(bias))}";
    }

    private static string GetChoicesSubtitle(CausalAnalysis analysis)
    {
        if (!analysis.HasAllChoices)
        {
            return $"There are {Count(analysis.ChoiceCount)} choices. These are the most useful ones.";
        }

        var valid = analysis.Choices.Count(choice => choice.IsValid);
        return analysis.ChoiceCount == 1 ? "There is nothing to adjust for, so there is only one choice."
            : valid == 1 ? $"1 of the {Count(analysis.ChoiceCount)} choices is valid."
            : $"{(valid == analysis.ChoiceCount ? $"All {Count(valid)}" : $"{Count(valid)} of the {Count(analysis.ChoiceCount)}")} choices are " +
                "valid. They all find the same effect, but some need more people.";
    }

    private static ImmutableArray<ChoiceRow> GetChoices(CausalAnalysis analysis)
    {
        var inputs = analysis.Inputs;

        // The short table has the cheapest valid choices, the current one, no adjustment, and the best choice made worse by one
        // more variable.
        var worse = analysis.Choices.Where(choice => !choice.IsValid && choice.Adjusted.Length == analysis.Best!.Adjusted.Length + 1
            && analysis.Best.Adjusted.All(choice.Adjusted.Contains)).Take(ShownBadChoices);
        var shown = analysis.Choices.Take(ShownValidChoices).Where(choice => choice.IsValid)
            .Concat(analysis.Choices.Where(choice => choice.Adjusted.IsEmpty || inputs.Adjusted.SetEquals(choice.Adjusted)))
            .Concat(worse).ToHashSet();
        var hasEffect = HasEffect(analysis);
        return [.. analysis.Choices.Select(choice => new ChoiceRow(
            Title(inputs, choice.Adjusted),
            inputs.Adjusted.SetEquals(choice.Adjusted),
            Effect(choice.Finds),
            choice.IsValid ? hasEffect ? Percent(choice.Power) : "None" : "",
            choice.IsValid ? hasEffect ? People(choice.PeopleNeeded) : "None" : "",
            choice.IsValid ? null : GetReason(inputs, choice.Faults[0]),
            shown.Contains(choice)))];
    }

    private static CausalPage Describe(CausalPage page, FrontDoor frontDoor)
    {
        var inputs = page.Inputs;
        var (cause, outcome) = (Names(inputs, [inputs.Cause!.Value]), Names(inputs, [inputs.Outcome!.Value]));
        var carriers = Names(inputs, frontDoor.Carriers);
        var isOne = frontDoor.Carriers.Length == 1;
        var last = frontDoor.Carriers.AddRange(frontDoor.Others).Select(id => Names(inputs, [id]));
        return page with
        {
            FrontDoorSubtitle = (isOne
                    ? "Fit both regressions, and multiply the two coefficients."
                    : $"Fit these regressions. For each of {carriers}, multiply the two coefficients, and then add the products.") +
                $" In a large study this finds {Effect(frontDoor.Finds)}, the whole effect. The app does not say how many people it needs.",
            FrontDoor =
            [
                .. frontDoor.Carriers.Select(id => new FrontDoorRow($"{Names(inputs, [id])} ~ {cause}", $"The coefficient of {cause}")),
                new($"{outcome} ~ {string.Join(" + ", last.Prepend(cause))}", $"The coefficient{(isOne ? "" : "s")} of {carriers}"),
            ],
            FrontDoorCaution = $"This relies on arrows that the graph does not have. Check that {cause} affects {outcome} only through " +
                $"{carriers}, and that nothing you left out affects {(isOne ? carriers : "any of them")} and also {cause} or {outcome}.",
        };
    }

    private static RemedyRow Describe(CausalAnalysis analysis, Remedy remedy)
    {
        var (inputs, choice) = (analysis.Inputs, remedy.Choice);
        var hasEffect = double.Abs(choice.Finds) > CausalAnalyst.SmallestEffect;
        var then = choice.Adjusted.IsEmpty
            ? "Then there is nothing that you have to adjust for."
            : $"Then adjust for {Names(inputs, choice.Adjusted)}.";

        // The random study has the same arrows in the same order. Effects that did not change can differ by a rounding error.
        var isRescaled = remedy.IsRandom && inputs.Graph.RemoveCauses(inputs.Cause!.Value).Arrows.Zip(remedy.Inputs.Graph.Arrows)
            .Any(pair => double.Abs(pair.First.Effect - pair.Second.Effect) > 0.000001);
        return new(
            remedy.IsRandom ? $"Choose who gets {InSentence(inputs.Graph[inputs.Cause!.Value].Name)} at random"
                : remedy.Measured is { } id ? $"Measure {InSentence(inputs.Graph[id].Name)}"
                : "Measure everything",
            isRescaled ? then + " The effects are the same, but count in the standard deviations of that study." : then,
            hasEffect ? Percent(choice.Power) : "None",
            hasEffect ? People(choice.PeopleNeeded) : "None",
            new("Try", remedy.Inputs));
    }

    private static string People(int? needed) => needed is { } size ? Count(size) : "Over " + Count(CausalInputs.MostPeople);
}
