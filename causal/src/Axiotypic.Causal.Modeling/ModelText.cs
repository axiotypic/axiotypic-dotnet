// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal.Modeling;

/// <summary>Describes what a check of a model or its data found, for the writers of content.</summary>
internal static class ModelText
{
    // Each missing row is a finding, so a frame can have any number of them.
    private const int MaxFindingsPerCode = 5;

    /// <summary>The result and a callout for each finding, in the words of an <see cref="AdjustmentReport"/>.</summary>
    public static RichContent Describe(IReadOnlyList<ModelDiagnostic> findings, ContentOptions options) =>
        RichContent.Create([new ParagraphBlock(Verdict(findings, options)), .. findings.Select(finding => Callout(finding, options))]);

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

    private static RichText Verdict(IReadOnlyList<ModelDiagnostic> findings, ContentOptions options)
    {
        var failures = findings.Count(finding => finding.Severity == ModelSeverity.Failure);
        var unverified = findings.Count(finding => finding.Severity == ModelSeverity.Unverified);
        var verdict = (failures, unverified) switch
        {
            (0, 0) => "Passed. The report has no failures",
            (0, _) => "Unverified. The report has no failures",
            (1, _) => "Failed. The report has 1 failure",
            _ => options.Text($"Failed. The report has {failures} failures"),
        };
        return verdict + unverified switch
        {
            0 => ".",
            1 => " and 1 unverified finding.",
            _ => options.Text($" and {unverified} unverified findings."),
        };
    }

    private static CalloutBlock Callout(ModelDiagnostic finding, ContentOptions options)
    {
        // A callout is a note or a warning, so the text must tell an unverified finding from a failure.
        var mark = finding.Severity == ModelSeverity.Unverified ? " (unverified)" : "";
        var text = options.Text($"{RichText.Code(finding.Code.ToString())}{mark}: {finding.Message}")
            + GraphText.VariablesSentence(finding.Variables);
        if (finding.Adjustment is { } adjustment)
        {
            text += GraphText.PathSentence(adjustment);
        }

        // A source usually has the ID of its variable. An unknown input has no variable, so only the source identifies it.
        if (finding.SourceName is { } source && finding.Variables.All(variable => variable.Id != source))
        {
            text += " Source: " + RichText.Code(source) + ".";
        }

        if (finding.Row is { } row)
        {
            text += options.Text($" Row: {row}.");
        }

        return new CalloutBlock(finding.Severity == ModelSeverity.Advisory ? CalloutKind.Note : CalloutKind.Warning, text);
    }
}
