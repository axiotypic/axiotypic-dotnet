// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Tables shared by the check, the record and the comparisons.</summary>
internal static class PlanContent
{
    public static TableBlock Table<T>(ContentOptions options, IEnumerable<T> rows, long count, params ContentColumn<T>[] columns)
    {
        var shown = options.MaxRows ?? int.MaxValue;
        return new TableBlock(TableBlock.Create(options, rows.Take(shown), columns))
        {
            Omitted = count > shown ? new OmittedRows(shown, count - shown) : null,
        };
    }

    public static RichContent WithIssues(this RichContent content, ContentOptions options, IReadOnlyList<RunIssue> issues) =>
        issues.Count == 0 ? content : content.Add(Table(options, issues, issues.Count,
            new("Effect", issue => issue.StopsBinding ? "Stops binding" : !issue.IsBlocking ? "Note"
                : issue.Scope == IssueScope.Method ? "Blocks method" : "Blocks comparison"),
            new("Issue", issue => issue.Code),
            new("Message", issue => issue.Message)));
}
