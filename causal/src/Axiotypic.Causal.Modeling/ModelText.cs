// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal.Modeling;

/// <summary>Describes what a check of a model or its data found, for the writers of content.</summary>
internal static class ModelText
{
    // Each missing row is a finding, so a frame can have any number of them.
    private const int MaxFindingsPerCode = 5;

    /// <summary>The verdict and a callout for each finding.</summary>
    public static RichContent Describe(string verdict, IReadOnlyList<ModelDiagnostic> findings, ContentOptions options) =>
        RichContent.Create([new ParagraphBlock(verdict), .. findings.Select(finding => Callout(finding, options))]);

    /// <summary>The message for a binding without a plan: a line that names each code, then the findings that rule it out.</summary>
    public static string WhyNoPlan(OutcomeBinding binding)
    {
        // The data report repeats some findings of the graph report, as the same instances.
        ModelDiagnostic[] findings = [.. binding.Report.Diagnostics.Concat(binding.DataReport.Diagnostics)
            .Where(finding => finding.Severity != ModelSeverity.Advisory).Distinct()];
        var codes = findings.GroupBy(finding => finding.Code).ToArray();
        ModelDiagnostic[] shown = [.. codes.SelectMany(code => code.Take(MaxFindingsPerCode))];

        var options = ContentOptions.Default;
        List<Block> blocks =
        [
            new ParagraphBlock($"No comparison plan. Check the graph and data reports for {string.Join(", ", codes.Select(code => code.Key))}."),
            .. shown.Select(finding => Callout(finding, options)),
        ];
        if (findings.Length - shown.Length is > 0 and var hidden)
        {
            blocks.Add(new ParagraphBlock(options.Text(
                $"{hidden} more {(hidden == 1 ? "finding is" : "findings are")} in the reports of the binding.")));
        }

        return TextContentWriter.Render(RichContent.Create([.. blocks])).TrimEnd('\n');
    }

    private static CalloutBlock Callout(ModelDiagnostic finding, ContentOptions options)
    {
        var text = options.Text($"{finding.Severity} ({RichText.Code(finding.Code.ToString())}). {finding.Message}");
        if (finding.Variables.Count > 0)
        {
            text += (finding.Variables.Count == 1 ? " Affected variable " : " Affected variables ") + GraphText.Names(finding.Variables) + ".";
        }

        if (finding.Adjustment is { Path.Count: > 1 } adjustment)
        {
            text += " Path " + GraphText.Route(adjustment) + ".";
        }

        // The message of an unverified input already names its source.
        if (finding.SourceName is { } name && finding.Code != ModelCode.UnverifiedInput
            && !finding.Variables.Any(variable => variable.Id == name))
        {
            text += $" Source '{name}'.";
        }

        if (finding.Row is int row)
        {
            text += options.Text($" Row {row} (zero-based).");
        }

        return new CalloutBlock(finding.Severity == ModelSeverity.Advisory ? CalloutKind.Note : CalloutKind.Warning, text);
    }
}
