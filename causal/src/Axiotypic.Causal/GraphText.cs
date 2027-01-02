// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>Describes graphs, implied independencies and identification reports for the writers of content.</summary>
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
    public static RichContent Describe(AdjustmentReport report, ContentOptions options) =>
        Describe(report.Diagnostics.Count(item => !item.IsAdvisory), options,
            report.Diagnostics.Select(d => Callout(d.Code.ToString(), d.Message, d.Variables, d.FindPath(), d.IsForward, d.IsAdvisory, options)));

    public static RichContent Describe(FrontDoorReport report, ContentOptions options) =>
        Describe(report.Diagnostics.Count, options,
            report.Diagnostics.Select(d => Callout(d.Code.ToString(), d.Message, d.Variables, d.Path, d.IsForward, false, options)));

    private static RichContent Describe(int failures, ContentOptions options, IEnumerable<CalloutBlock> findings)
    {
        // A report can also come from a question alone, so the verdict must not say that a set of variables passed.
        var verdict = failures switch
        {
            0 => "Passed. The report has no failures.",
            1 => "Failed. The report has 1 failure.",
            _ => options.Text($"Failed. The report has {failures} failures."),
        };
        return RichContent.Create([new ParagraphBlock(verdict), .. findings]);
    }

    /// <summary>The number of independent pairs, a list of them, and what the list leaves out.</summary>
    public static RichContent Describe(IndependenceReport report, ContentOptions options)
    {
        var count = report.Statements.Count;
        if (count == 0 && report.IsComplete)
        {
            return RichContent.Create(new ParagraphBlock("The graph implies no independence between observed variables."));
        }

        // The search stops at its limit only when it has found one more pair.
        var number = report.IsComplete ? count : count + 1;
        var pairs = number == 1 ? "pair" : "pairs";
        List<Block> blocks = [new ParagraphBlock(report.IsComplete
            ? options.Text($"The graph implies an independence for {number} {pairs} of observed variables.")
            : options.Text($"The graph implies an independence for at least {number} {pairs} of observed variables. The search stopped at its limit of {count}."))];
        var shown = Math.Min(count, options.MaxRows ?? count);
        if (shown > 0)
        {
            blocks.Add(new ListBlock(ListKind.Bulleted, [.. report.Statements.Take(shown).Select(Describe)]));
        }

        var hidden = count - shown;
        if (hidden > 0)
        {
            blocks.Add(new ParagraphBlock(options.Text($"{hidden} more {(hidden == 1 ? "pair is" : "pairs are")} not shown.")));
        }

        return RichContent.Create([.. blocks]);
    }

    /// <summary>The ID as every writer shows it, with an escape for each line break or other control character.</summary>
    /// <remarks>The ID must not be empty. That of a variable in a graph never is.</remarks>
    public static string Shown(DagVariable variable) => Shown(variable, variable.Id);

    /// <summary>The same for a variable that no build has accepted. Quotation marks make a blank ID visible.</summary>
    public static string ShownOrQuoted(DagVariable variable) =>
        Shown(variable, string.IsNullOrWhiteSpace(variable.Id) ? $"\"{variable.Id}\"" : variable.Id);

    private static string Shown(DagVariable variable, string id) =>
        // The ID is not empty here, so its text is one line and the line break that ends it. Empty text has no line.
        TextContentWriter.Render(RichText.FromString(id))[..^1] + (variable.IsLatent ? LatentMark : "");

    /// <summary>The names of the variables of a finding, with commas between them.</summary>
    public static RichText Names(IReadOnlyList<DagVariable> variables) => Join(variables.Select(Name), ", ");

    /// <summary>
    /// A path of at least two variables, with the direction of each arrow. If it has more than
    /// <see cref="ContentOptions.MaxRows"/>, a count stands for those in the middle. Both endpoints always show.
    /// </summary>
    public static RichText Route(IReadOnlyList<DagVariable> path, Func<DagVariable, DagVariable, bool> isForward, ContentOptions options)
    {
        var shown = Math.Min(path.Count, Math.Max(2, options.MaxRows ?? path.Count));
        var hidden = path.Count - shown;
        var head = shown - (shown / 2);
        List<RichText> parts = [Name(path[0])];
        for (var i = 1; i < path.Count; i++)
        {
            parts.Add(Step(i));
            if (i == head && hidden > 0)
            {
                // The arrows on each side of the count are those that join the variables shown to the ones left out.
                parts.Add(options.Text($"({hidden} more {(hidden == 1 ? "variable" : "variables")} not shown)"));
                i += hidden;
                parts.Add(Step(i));
            }

            parts.Add(Name(path[i]));
        }

        return Join(parts, "");

        string Step(int index) => isForward(path[index - 1], path[index]) ? " -> " : " <- ";
    }

    private static CalloutBlock Callout(string code, string message, IReadOnlyList<DagVariable> variables,
        IReadOnlyList<DagVariable> path, Func<DagVariable, DagVariable, bool> isForward, bool advisory, ContentOptions options)
    {
        var text = options.Text($"{RichText.Code(code)}: {message}");
        if (variables.Count > 0)
        {
            text += (variables.Count == 1 ? " Variable: " : " Variables: ") + Names(variables) + ".";
        }

        if (path.Count > 1)
        {
            text += " Path: " + Route(path, isForward, options) + ".";
        }

        return new CalloutBlock(advisory ? CalloutKind.Note : CalloutKind.Warning, text);
    }

    private static RichText Describe(IndependenceStatement statement) =>
        // Plain text does not mark an ID, so a reader would take any words after "given" for one.
        Name(statement.First) + " and " + Name(statement.Second)
            + (statement.Given.Count == 0 ? " are unconditionally independent" : " given " + Names(statement.Given));

    private static IEnumerable<RichText> Arrows(Dag graph) =>
        graph.Variables.SelectMany(from => graph.Children(from).Select(to => Name(from) + " -> " + Name(to)));

    private static IEnumerable<RichText> Isolated(Dag graph) =>
        graph.Variables.Where(variable => graph.Parents(variable).Count == 0 && graph.Children(variable).Count == 0).Select(Name);

    private static RichText Name(DagVariable variable) =>
        variable.IsLatent ? RichText.Code(variable.Id) + LatentMark : RichText.Code(variable.Id);

    private static RichText Join(IEnumerable<RichText> parts, string separator) =>
        RichText.FromRuns([.. parts.SelectMany((part, index) =>
            index == 0 ? part.Runs : [new TextRun(separator), .. part.Runs])]);
}
