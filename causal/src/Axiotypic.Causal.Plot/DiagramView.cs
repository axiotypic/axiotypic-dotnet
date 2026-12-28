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
    internal string? Caption { get; init; }
    internal ImmutableHashSet<(DagVariable From, DagVariable To)> Hidden { get; init; } = [];

    internal static DiagramView From(AdjustmentCheck report, AdjustmentDiagnostic? diagnostic = null)
    {
        var view = new DiagramView
        {
            Treatment = report.Question.Treatment,
            Outcome = report.Question.Outcome,
            Adjusted = [.. report.Variables],
            Decision = DiagramText.Decision(report),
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
        };
        var findings = diagnostic is null ? report.Diagnostics : [diagnostic];
        return view.WithPath(findings.Select(d => d.Adjustment).OfType<AdjustmentDiagnostic>());
    }

    private DiagramView WithPath(IEnumerable<AdjustmentDiagnostic> findings)
    {
        // A collider can also be an outcome descendant. Prefer the open trail over a directed path to one input.
        var result = this;
        foreach (var finding in findings)
        {
            if (finding.Trail is { } trail)
            {
                return this with { Path = trail.Variables, PathCode = finding.Code };
            }

            if (result.Path.Count == 0 && finding.Path is { Count: > 0 } path)
            {
                result = this with { Path = path, PathCode = finding.Code };
            }
        }

        return result;
    }
}
