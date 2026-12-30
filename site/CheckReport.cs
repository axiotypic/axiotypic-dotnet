// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>How sure a check is.</summary>
internal enum Outcome
{
    /// <summary>Nothing is wrong.</summary>
    Passed,

    /// <summary>The check could not find out, so somebody has to look.</summary>
    Uncertain,

    /// <summary>Something is certainly wrong.</summary>
    Failed,
}

/// <summary>The result for one link or one work.</summary>
internal sealed record Finding(Outcome Outcome, string Text);

/// <summary>The results of a check, for the log and the summary of a workflow.</summary>
internal static class CheckReport
{
    /// <summary>Lists every failure, then what is uncertain, then the failures that we accept.</summary>
    /// <param name="subject">What the check covers, such as links.</param>
    /// <param name="findings">The result for each one.</param>
    /// <param name="accepted">The text of each failure that does not count.</param>
    /// <returns>The report, and whether a failure counts.</returns>
    public static (string Text, bool HasFailed) Write(
        string subject, IReadOnlyCollection<Finding> findings, IReadOnlySet<string> accepted)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(accepted);

        var texts = findings
            .Select(static finding => finding with { Text = Clean(finding.Text) })
            .OrderBy(static finding => finding.Text, StringComparer.Ordinal)
            .ToLookup(
                finding => (finding.Outcome, IsAccepted: accepted.Contains(finding.Text)),
                static finding => finding.Text);
        string[] failed = [.. texts[(Outcome.Failed, false)]];
        string[] uncertain = [.. texts[(Outcome.Uncertain, false)], .. texts[(Outcome.Uncertain, true)]];
        string[] known = [.. texts[(Outcome.Failed, true)]];

        string[] lines =
        [
            $"{subject}: {findings.Count} checked, {failed.Length} failed, {uncertain.Length} uncertain, "
                + $"{known.Length} accepted",
            .. List("Failed", failed),
            .. List("Uncertain", uncertain),
            .. List("Accepted", known),
        ];
        return (string.Concat(lines.Select(static line => $"{line}{Environment.NewLine}")), failed.Length > 0);

        static IEnumerable<string> List(string heading, string[] results)
        {
            return results.Length == 0 ? [] : ["", $"{heading}:", .. results.Select(static result => $"  {result}")];
        }
    }

    // Some of the text comes from other servers. Keep it on one line, so that it cannot look like part of the report or
    // like a command to the runner. The runner also accepts an older form, ##[command], anywhere in a line.
    private static string Clean(string text)
    {
        var visible = string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c));
        return string.Join(' ', visible.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Replace("##[", "## [", StringComparison.Ordinal);
    }
}
