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
            OmittedRows = count > shown ? new OmittedRows(shown, count - shown) : null,
        };
    }

    /// <summary>Adds a table of the issues, if there are any.</summary>
    /// <param name="content">What comes before the table.</param>
    /// <param name="options">The limit on rows, and how to write each cell.</param>
    /// <param name="issues">The issues.</param>
    /// <param name="inComparison">Whether the issues are those of a comparison. Each one that blocks then holds back the
    /// change, even if its <see cref="RunIssue.Scope"/> is a method.</param>
    public static RichContent WithIssues(this RichContent content, ContentOptions options, IReadOnlyList<RunIssue> issues,
        bool inComparison = false) =>
        issues.Count == 0 ? content : content.Add(Table(options, issues, issues.Count,
            new("Effect", issue => issue.StopsBinding ? "Stops binding" : !issue.IsBlocking ? "Note"
                : issue.Scope == IssueScope.Method && !inComparison ? "Blocks method" : "Blocks comparison"),
            new("Issue", issue => issue.Code),
            new("Message", issue => issue.Message)));
}
