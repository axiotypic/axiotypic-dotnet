// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Pages;

/// <summary>Writes the inputs and the results of a page as a short report that a person can paste into a document.</summary>
public static class StudyReport
{
    /// <summary>The report as Markdown.</summary>
    /// <param name="page">A page with results.</param>
    public static string ToMarkdown(StudyPage page)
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
    public static string ToHtml(StudyPage page)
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
    public static void Write(StudyPage page, ContentWriter writer)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteHeading(1, "Power and assurance");
        writer.WriteHeading(2, "Assumptions");
        writer.WriteTable(GetAssumptions(page.Inputs), new("Assumption", row => row.Name), new("Value", row => row.Value));

        writer.WriteHeading(2, "Results");
        if (page.Notice is { } notice)
        {
            writer.WriteLine($"{notice.Title}. {notice.Message}");
        }

        if (!page.Tiles.IsEmpty)
        {
            writer.WriteTable(page.Tiles, new("Result", tile => tile.Label), new("Value", tile => tile.Value),
                new("Note", tile => tile.Caption));
        }

        foreach (var chart in page.Charts)
        {
            writer.WriteHeading(3, chart.Title);
            writer.WriteLine(chart.Subtitle);
        }

        if (page.Table is { } table)
        {
            writer.WriteHeading(2, table.Title);
            if (table.Subtitle.Length > 0)
            {
                writer.WriteLine(table.Subtitle);
            }

            writer.WriteTable(table.Rows,
                [.. table.Headings.Select((heading, i) => new ContentColumn<System.Collections.Immutable.ImmutableArray<string>>(
                    heading, row => row[i]))]);
        }
    }

    private static IEnumerable<(string Name, string Value)> GetAssumptions(StudyInputs inputs)
    {
        yield return ("Design", Name(inputs.Design));
        if (inputs is { Design: StudyDesign.Regression, Regression: { } regression })
        {
            yield return ("Regression", regression.ToFormula());
            yield return ("Meaning of the gain", InputLabels.Regression(inputs)!);
            yield return ("Spread of the coefficient", $"{regression.Spread.ToString("0.######", Culture)} times the standard deviation " +
                "of scores. The standard error is about this divided by the square root of the number of people.");
        }

        yield return ("Expected gain", Points(inputs.Gain));
        yield return ("Standard deviation of plausible gains",
            inputs.GainIsUncertain ? Points(inputs.GainStandardDeviation) : "None. The gain is exactly the one that is expected.");
        yield return (inputs.Design == StudyDesign.Paired ? "Standard deviation of changes" : "Standard deviation of scores",
            Points(inputs.StandardDeviation));
        if (inputs.Analysis == AnalysisKind.PValue)
        {
            yield return ("Analysis", (inputs.Claim == StudyClaim.GainOnly ? "One-sided t test" : "Two-sided t test")
                + (inputs is not { Design: StudyDesign.Regression, Regression: { } tested } ? ""
                    : inputs.Claim == StudyClaim.GainOrLoss ? " of the cause's coefficient"
                    : $" for a {(tested.LowersOutcome ? "negative" : "positive")} coefficient of the cause"));
            yield return ("Significance level", Entered(inputs.Level));
            yield return (SizeName(inputs.Design), Count(inputs.PlannedSize));
        }
        else
        {
            yield return ("Analysis", "Bayesian model");
            yield return ("Prior for the gain", $"Normal, mean {Entered(inputs.PriorMean)}, SD {Entered(inputs.PriorStandardDeviation)}");
            yield return ("Claims a gain if", $"its probability is above {Entered(inputs.ClaimAbove)}");
            yield return ("A narrow interval is", $"at most {Points(inputs.NarrowWidth)}");
            yield return ("Simulated studies", $"{Count((int)inputs.Studies)} for each size and truth, with seed {inputs.Seed.ToString("F0", Culture)}");
        }

        yield return ("Target chance of success", Target(inputs));
    }
}
