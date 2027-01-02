// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Causal;

/// <summary>Writes a causal graph and what it says as a short report that a person can paste into a document.</summary>
public static class CausalReport
{
    /// <summary>The report as Markdown.</summary>
    /// <param name="page">A page with results.</param>
    public static string ToMarkdown(CausalPage page)
    {
        using var text = new StringWriter(Culture);
        using (var writer = new MarkdownContentWriter(text))
        {
            Write(page, writer);
        }

        return text.ToString();
    }

    /// <summary>The report as a fragment of HTML.</summary>
    /// <param name="page">A page with results.</param>
    public static string ToHtml(CausalPage page)
    {
        using var text = new StringWriter(Culture);
        using (var writer = new HtmlContentWriter(text))
        {
            Write(page, writer);
        }

        return text.ToString();
    }

    /// <summary>Writes the report to any output that Axiotypic.Content supports.</summary>
    /// <param name="page">A page with results.</param>
    /// <param name="writer">The output.</param>
    public static void Write(CausalPage page, ContentWriter writer)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(writer);
        if (page.Analysis is not { } analysis)
        {
            throw new ArgumentException("The page has no results.", nameof(page));
        }

        var (inputs, graph) = (page.Inputs, page.Inputs.Graph);
        writer.WriteHeading(1, "Causal graph");
        writer.WriteHeading(2, "Question");
        writer.WriteTable(
            new (string Name, string Value)[]
            {
                ("Cause", graph[inputs.Cause!.Value].Name),
                ("Outcome", graph[inputs.Outcome!.Value].Name),
                ("Adjusted for", CausalPage.Title(inputs, analysis.Current.Adjusted)),
                ("Regression", page.Regression),
                ("People", Count((int)inputs.People)),
                ("Target power", CausalPage.Target(inputs)),
                ("Test", $"One-sided, in the direction of the effect, at level {Entered(CausalInputs.Level)}"),
            },
            new("Input", row => row.Name), new("Value", row => row.Value));

        writer.WriteHeading(2, "Result");
        writer.WriteLine($"{page.Notice.Title}. {page.Notice.Message}");
        if (!page.Tiles.IsEmpty)
        {
            writer.WriteTable(page.Tiles, new("Result", tile => tile.Label), new("Value", tile => tile.Value),
                new("Note", tile => tile.Caption));
        }

        if (!page.FrontDoor.IsEmpty)
        {
            writer.WriteHeading(2, "Front-door analysis");
            writer.WriteLine(page.FrontDoorSubtitle);
            writer.WriteTable(page.FrontDoor, new("Regression", row => row.Regression), new("Keep", row => row.Keep));
            writer.WriteLine(page.FrontDoorCaution);
        }

        writer.WriteHeading(2, "What affects what");
        writer.WriteTable(graph.Arrows, new("Cause", arrow => Name(arrow.From)), new("Affects", arrow => Name(arrow.To)),
            new("Effect (SD)", arrow => GraphText.Effect(arrow.Effect)));

        if (!page.Choices.IsEmpty)
        {
            writer.WriteHeading(2, "What each choice costs");
            writer.WriteLine(page.ChoicesSubtitle);
            writer.WriteTable(page.Choices.Where(row => row.IsKey), new(page.ChoiceHeadings[0], row => row.Name),
                new(page.ChoiceHeadings[1], row => row.Finds), new(page.ChoiceHeadings[2], row => row.Reason ?? row.Power),
                new(page.ChoiceHeadings[3], row => row.People));
        }

        if (!page.Remedies.IsEmpty)
        {
            writer.WriteHeading(2, page.RemediesTitle);
            writer.WriteLine(page.ChoicesSubtitle);
            writer.WriteTable(page.Remedies, new(page.ChoiceHeadings[0], row => row.Title), new(page.ChoiceHeadings[1], row => row.Message),
                new(page.ChoiceHeadings[2], row => row.Power), new(page.ChoiceHeadings[3], row => row.People));
        }

        writer.WriteHeading(2, "What your data should show");
        writer.WriteLine(page.PredictionsSubtitle);
        if (!page.Predictions.IsEmpty)
        {
            writer.WriteTable(page.Predictions, new("No link between", row => row.Pair), new("Among", row => row.Among));
        }

        string Name(int id) => graph[id].Name + (graph[id].IsMeasured ? "" : " (not measured)");
    }
}
