// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Causal.Modeling;

namespace Axiotypic.Causal.Plot;

// A view changes the annotation and visibility of the original graph, never the graph used for placement.
internal sealed record DiagramView
{
    internal DagVariable? Treatment { get; init; }
    internal DagVariable? Outcome { get; init; }
    internal ImmutableHashSet<DagVariable> Adjusted { get; init; } = [];
    internal string? Decision { get; init; }
    internal IReadOnlyList<DagVariable> Path { get; init; } = [];
    internal AdjustmentCode? PathCode { get; init; }

    // The trail that the path came from, if it did. A route that opens one of its colliders is not part of the path.
    internal OpenTrail? Trail { get; init; }

    // Whether the highlight comes from a report about this treatment and outcome. A trail or a mechanism does not.
    internal bool IsAboutQuestion { get; init; }

    internal string? Caption { get; init; }

    // Whether the hidden arrows are the first on each causal path, and so depend on the outcome too.
    internal bool IsAdjustmentView { get; init; }
    internal ImmutableHashSet<(DagVariable From, DagVariable To)> Hidden { get; init; } = [];

    internal static DiagramView From(AdjustmentCheck report, AdjustmentDiagnostic? diagnostic = null)
    {
        var view = new DiagramView
        {
            Treatment = report.Question.Treatment,
            Outcome = report.Question.Outcome,
            Adjusted = [.. report.Variables],
            Decision = DiagramText.Decision(report),
            IsAboutQuestion = true,
        };
        return view.WithPath(diagnostic is null ? report.Report.Diagnostics : [diagnostic]);
    }

    internal static DiagramView From(ModelCheck report, ModelDiagnostic? diagnostic = null)
    {
        var question = report.Question;
        // A declared set can disagree with the actual design. Groups, offsets and trial counts are not predictors.
        var predictors = report.Mapping.Where(s => s.Role is SourceRole.Predictor or SourceRole.VaryingPredictor)
            .Select(s => s.Variable).OfType<DagVariable>();
        var view = new DiagramView
        {
            Treatment = question?.Treatment,
            Outcome = question?.Outcome,
            Adjusted = question is null ? [] : [.. predictors.Where(v => v != question.Treatment && v != question.Outcome)],
            Decision = DiagramText.Decision(report),
            IsAboutQuestion = question is not null,
        };
        var findings = diagnostic is null ? report.Diagnostics : [diagnostic];
        return view.WithPath(findings.Select(d => d.Adjustment).OfType<AdjustmentDiagnostic>());
    }

    // Moves the view to a treatment. Keeps the highlight unless it reports on another question.
    internal DiagramView For(DagVariable treatment, DagVariable? outcome)
    {
        bool matches = Treatment == treatment && (outcome is null || Outcome is null || Outcome == outcome);
        return matches || !IsAboutQuestion
            ? this with { Treatment = treatment, Outcome = outcome ?? (matches ? Outcome : null) }
            : new() { Treatment = treatment, Outcome = outcome };
    }

    // Replaces the highlight of another view, and keeps its hidden arrows and caption. Keeps its treatment and outcome too
    // unless this highlight has its own.
    internal DiagramView Over(DiagramView view) => this with
    {
        Treatment = Treatment ?? view.Treatment,
        Outcome = Treatment is null ? view.Outcome : Outcome,
        Caption = view.Caption,
        Hidden = view.Hidden,
        IsAdjustmentView = view.IsAdjustmentView,
    };

    internal bool PathUsesHiddenArrow()
    {
        // Opening routes are built on request, so do not ask for one without a reason.
        return !Hidden.IsEmpty && (Uses(Path) || (Trail is { } trail && trail.Colliders.Any(collider => Uses(trail.OpeningRoute(collider)))));

        // Arrows have one direction, so a step can match in only one of the two.
        bool Uses(IReadOnlyList<DagVariable> path) => path.Zip(path.Skip(1))
            .Any(step => Hidden.Contains(step) || Hidden.Contains((step.Second, step.First)));
    }

    private DiagramView WithPath(IEnumerable<AdjustmentDiagnostic> findings)
    {
        // A collider can also be an outcome descendant. Prefer the open trail over a directed path to one input.
        var result = this;
        foreach (var finding in findings)
        {
            if (finding.Trail is { } trail)
            {
                return this with { Path = trail.Variables, PathCode = finding.Code, Trail = trail };
            }

            if (result.Path.Count == 0 && finding.Path is { Count: > 0 } path)
            {
                result = this with { Path = path, PathCode = finding.Code };
            }
        }

        return result;
    }
}
