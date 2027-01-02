// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class PlanContentTests
{
    [Fact]
    public void TheCheckSeparatesBlockersFromNotesAndCountsOmissions()
    {
        RunIssue note = new(RunIssueCode.TransformLearned, "Learned", isBlocking: false);
        RunIssue blocked = new(RunIssueCode.StreamOverlap, "Same seed");
        var valid = new PlanCheck([note, blocked]);
        Assert.StartsWith("The study can be bound", valid.ToString(), StringComparison.Ordinal);
        var issues = Assert.IsType<TableBlock>(valid.ToContent(ContentOptions.Default).Blocks[1]);
        Assert.Equal(["Note", "Blocks method"], issues.Rows.Select(row => row[0].ToString()));
        var check = new PlanCheck([note, blocked, new RunIssue(RunIssueCode.MissingValue, "No age")]);
        var limited = check.ToContent(new ContentOptions { MaxRows = 1 });
        Assert.Equal(new OmittedRows(1, 2), Assert.IsType<TableBlock>(limited.Blocks[1]).OmittedRows);
        Assert.Contains("Issues that stop binding: 1.", limited.ToString(), StringComparison.Ordinal);
        Assert.Contains("Stops binding", check.ToString(), StringComparison.Ordinal);
        Assert.Contains("No age", check.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRecordShowsEachAnswerAndFailureWithoutTheFingerprints()
    {
        var bound = Bind(Original);
        var record = Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]), MethodOutcome.Failed(bound, Nuts, "a|b\n\u202Ec"));
        var content = record.ToContent(ContentOptions.Default);
        var table = Assert.IsType<TableBlock>(content.Blocks[2]);
        Assert.Equal([Wald, Effect, "Succeeded", "1.239", "-0.452", "2.93", "0.95", ""], table.Rows[0].Select(cell => cell.ToString()));
        Assert.Equal([Nuts, Effect, "Failed", "", "", "", "", "a|b\\u000A\u202Ec"], table.Rows[1].Select(cell => cell.ToString()));
        var text = record.ToString();
        Assert.Contains("Study 'study', revision 'v1'. 9 rows. Seed: 4101. Status: Partial.", text, StringComparison.Ordinal);
        Assert.Contains("can quote numbers from the study", text, StringComparison.Ordinal);
        Assert.Contains(@"a|b\u000A\u202Ec", text, StringComparison.Ordinal);
        Assert.Contains(@"a\|b\\u000A\\u202Ec", MarkdownContentWriter.Render(record), StringComparison.Ordinal);
        Assert.Contains(@"a|b\u000A\u202Ec", HtmlContentWriter.Render(record), StringComparison.Ordinal);
        Assert.NotNull(record.ObservedCellFingerprint);
        foreach (var output in new[] { text, MarkdownContentWriter.Render(record), HtmlContentWriter.Render(record) })
        {
            Assert.DoesNotContain(record.RowFingerprint, output, StringComparison.Ordinal);
            Assert.DoesNotContain(record.ObservedCellFingerprint, output, StringComparison.Ordinal);
        }

        var limited = record.ToContent(new ContentOptions { MaxRows = 1 });
        Assert.Equal(new OmittedRows(1, 1), Assert.IsType<TableBlock>(limited.Blocks[2]).OmittedRows);
    }
}
