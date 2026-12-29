// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>Describes graphs, and what an adjustment check found, for the writers of content.</summary>
internal static class GraphText
{
    private const string LatentMark = " (latent)";

    /// <summary>The diagram for Markdown and the list of arrows for the rest.</summary>
    public static RichContent Describe(Dag graph)
    {
        if (graph.Variables.Count == 0)
        {
            return RichContent.Create(new ParagraphBlock("The graph has no variables."));
        }

        var list = RichContent.Create(new ListBlock(ListKind.Bulleted, [.. Arrows(graph), .. Isolated(graph)]));
        return MermaidDiagram.TryWrite(graph) is { } diagram
            ? RichContent.Create(new RawBlock("text/markdown", diagram, otherwise: list))
            : list;
    }

    /// <summary>The verdict and a callout for each finding.</summary>
    public static RichContent Describe(AdjustmentReport report, ContentOptions options)
    {
        var failures = report.Diagnostics.Count(finding => !finding.IsAdvisory);
        // A report can also come from a question alone, so the verdict must not say that a set of variables passed.
        var verdict = failures switch
        {
            0 => "Passed. The report has no failures.",
            1 => "Failed. The report has 1 failure.",
            _ => options.Text($"Failed. The report has {failures} failures."),
        };
        return RichContent.Create(
            [new ParagraphBlock(verdict), .. report.Diagnostics.Select(finding => Callout(finding, options))]);
    }

    /// <summary>The ID as every writer shows it, with an escape for each line break or other control character.</summary>
    public static string Shown(DagVariable variable) =>
        // The ID is never blank, so its text is one line and the line break that ends it.
        TextContentWriter.Render(RichText.FromString(variable.Id))[..^1] + (variable.IsLatent ? LatentMark : "");

    /// <summary>The variables of a finding, as a sentence to follow its message. No variables give no text.</summary>
    public static RichText VariablesSentence(IReadOnlyList<DagVariable> variables) => variables.Count == 0
        ? RichText.Empty
        : (variables.Count == 1 ? " Variable: " : " Variables: ") + Join(variables.Select(Name), ", ") + ".";

    /// <summary>The path of a finding with the direction of each arrow, as a sentence. A finding without a path gives no text.</summary>
    public static RichText PathSentence(AdjustmentDiagnostic finding) =>
        finding.Path is { Count: > 1 } path ? " Path: " + Follow(path, finding.Arrows) + "." : RichText.Empty;

    private static CalloutBlock Callout(AdjustmentDiagnostic finding, ContentOptions options) =>
        new(finding.IsAdvisory ? CalloutKind.Note : CalloutKind.Warning,
            options.Text($"{RichText.Code(finding.Code.ToString())}: {finding.Message}")
                + VariablesSentence(finding.Variables) + PathSentence(finding));

    private static IEnumerable<RichText> Arrows(Dag graph) =>
        graph.Variables.SelectMany(from => graph.Children(from).Select(to => Name(from) + " -> " + Name(to)));

    private static IEnumerable<RichText> Isolated(Dag graph) =>
        graph.Variables.Where(variable => graph.Parents(variable).Count == 0 && graph.Children(variable).Count == 0).Select(Name);

    private static RichText Follow(IReadOnlyList<DagVariable> path, IReadOnlyList<(DagVariable From, DagVariable To)> arrows)
    {
        List<RichText> parts = [Name(path[0])];
        for (var i = 1; i < path.Count; i++)
        {
            parts.Add(arrows[i - 1].To == path[i] ? " -> " : " <- ");
            parts.Add(Name(path[i]));
        }

        return Join(parts, "");
    }

    private static RichText Name(DagVariable variable) =>
        variable.IsLatent ? RichText.Code(variable.Id) + LatentMark : RichText.Code(variable.Id);

    private static RichText Join(IEnumerable<RichText> parts, string separator) =>
        RichText.FromRuns([.. parts.SelectMany((part, index) =>
            index == 0 ? part.Runs : [new TextRun(separator), .. part.Runs])]);
}
