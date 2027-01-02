// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Sql.Deployment.Tool;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OutputFormat = Axiotypic.CommandLine.OutputFormat;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What status writes from the journals, without a server.</summary>
public sealed class StatusCommandTests
{
    [Fact]
    public async Task Markdown_keeps_each_journal_value_in_its_cell_and_shows_every_row_when_redirected()
    {
        var markdown = await WriteAsync(Status(22), OutputFormat.Markdown);
        var document = Markdown.Parse(markdown, new MarkdownPipelineBuilder().UsePipeTables().Build());

        Assert.Equal(5, document.Count);
        Heading(document[0], 1, "shop on server");
        Heading(document[1], 2, "Releases");
        var releases = Assert.IsType<Table>(document[2]);
        Assert.Equal(23, releases.Count);
        Assert.Equal(["Release", "Repository", "Applied (UTC)", "Commit", "DACPAC SHA-256", "Run URL"], Cells(releases, 0));
        Assert.Equal(["v1", @"team|shop\nnext", "2026-12-27 23:02:03Z", "abc", "def", "https://example.com/run"], Cells(releases, 1));
        Assert.Equal("v22", Cells(releases, 22)[0]);

        Heading(document[3], 2, "Once-only steps");
        var steps = Assert.IsType<Table>(document[4]);
        Assert.Equal(23, steps.Count);
        Assert.Equal(["Step", "Side", "Applied (UTC)", "Applied by", "DACPAC version", "Script hash"], Cells(steps, 0));
        Assert.Equal(["s1", "Post", "2026-12-27 23:02:03Z", "Pat", "1.0", "abcd"], Cells(steps, 1));
        Assert.Equal("s22", Cells(steps, 22)[0]);
    }

    [Fact]
    public async Task HTML_is_a_complete_page_with_both_journals_and_escaped_values()
    {
        var status = Status(22) with { Target = new VerdictTarget("server", "shop <test>") };

        var html = await WriteAsync(status, OutputFormat.Html);

        Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
        Assert.Contains("<title>shop &lt;test&gt; on server</title>", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Releases</h2>", html, StringComparison.Ordinal);
        Assert.Contains("<td>v22</td>", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Once-only steps</h2>", html, StringComparison.Ordinal);
        Assert.Contains("<td>s22</td>", html, StringComparison.Ordinal);
        Assert.Contains("<td>2026-12-27 23:02:03Z</td>", html, StringComparison.Ordinal);
        Assert.EndsWith("</html>\n", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(22, 20, 2)]
    [InlineData(20, 20, 0)]
    [InlineData(22, 3, 19)]
    public void Each_journal_keeps_the_newest_rows_and_counts_the_older_ones(int count, int limit, int omitted)
    {
        var options = ContentOptions.Default with { MaxRows = limit };
        var content = StatusCommand.Describe(Status(count), options);
        var tables = content.Blocks.OfType<TableBlock>().ToArray();

        Assert.Equal(2, tables.Length);
        Assert.All(tables, table =>
        {
            Assert.Equal(limit, table.Rows.Length);
            Assert.Equal(omitted == 0 ? null : new OmittedRows(limit, omitted), table.OmittedRows);
        });
        Assert.Equal($"v{limit}", tables[0].Rows[^1][0].ToString());
        Assert.Equal($"s{limit}", tables[1].Rows[^1][0].ToString());
    }

    [Theory]
    [InlineData(true, "No release has been recorded.", "No step has been recorded.")]
    [InlineData(false, "It has no release journal.", "It has no step journal.")]
    public async Task Missing_journals_are_distinct_from_empty_ones(bool exists, string releases, string steps)
    {
        var status = Status(0) with { HasReleaseJournal = exists, HasStepJournal = exists };

        var markdown = await WriteAsync(status, OutputFormat.Markdown);

        Assert.Equal($"shop on server\n  {releases}\n", await WriteAsync(status, OutputFormat.Text));
        Assert.Contains(releases, markdown, StringComparison.Ordinal);
        Assert.Contains(steps, markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_keeps_the_five_latest_entries_and_JSON_keeps_all_of_them()
    {
        var status = Status(6);
        var text = await WriteAsync(status, OutputFormat.Text);

        Assert.StartsWith("shop on server\n  v1 of team|shop\\nnext, 2026-12-27 23:02:03Z, commit abc\n    DACPAC SHA-256 def, https://example.com/run\n", text, StringComparison.Ordinal);
        Assert.Contains("  and 1 earlier release(s). Use --json for all of them.\n  Step s1, 2026-12-27 23:02:03Z\n", text, StringComparison.Ordinal);
        Assert.EndsWith("  Step s5, 2026-12-23 23:02:03Z\n  and 1 earlier step(s). Use --json for all of them.\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("v6", text, StringComparison.Ordinal);
        Assert.Equal(status.ToJson() + "\n", await WriteAsync(status, OutputFormat.Json));
    }

    [Fact]
    public async Task Text_keeps_a_step_name_with_a_line_break_on_one_line()
    {
        var status = Status(1);
        status = status with { Steps = [status.Steps[0] with { Id = "s1\n  Step s2" }] };

        var text = await WriteAsync(status, OutputFormat.Text);

        Assert.EndsWith("  Step s1\\n  Step s2, 2026-12-27 23:02:03Z\n", text, StringComparison.Ordinal);
    }

    private static DatabaseStatus Status(int count)
    {
        var time = new DateTimeOffset(2026, 12, 28, 1, 2, 3, TimeSpan.FromHours(2));
        var rows = Enumerable.Range(1, count);
        return new DatabaseStatus
        {
            Target = new VerdictTarget("server", "shop"),
            HasReleaseJournal = true,
            HasStepJournal = true,
            Releases = [.. rows.Select(i => new AppliedRelease("team|shop\nnext", $"v{i}", "abc", "def", time.AddDays(1 - i), "https://example.com/run"))],
            Steps = [.. rows.Select(i => new AppliedStep($"s{i}", StepSide.Post, time.AddDays(1 - i), "Pat", "1.0", "abcd"))],
        };
    }

    private static async Task<string> WriteAsync(DatabaseStatus status, OutputFormat format)
    {
        using var output = new StringWriter { NewLine = "\n" };
        await StatusCommand.WriteAsync(status, format, output, TestContext.Current.CancellationToken);
        return output.ToString();
    }

    private static void Heading(Markdig.Syntax.Block block, int level, string text)
    {
        var heading = Assert.IsType<Markdig.Syntax.HeadingBlock>(block);
        Assert.Equal(level, heading.Level);
        Assert.Equal(text, Text(heading));
    }

    private static string[] Cells(Table table, int row) =>
        [.. Assert.IsType<TableRow>(table[row]).Cast<TableCell>().Select(cell => Text(Assert.IsType<Markdig.Syntax.ParagraphBlock>(Assert.Single(cell))))];

    // The Markdown writer puts an empty HTML comment in a URL to keep it from becoming a link.
    private static string Text(LeafBlock block) => string.Concat(block.Inline!.OfType<LiteralInline>().Select(part => part.Content.ToString()));
}
