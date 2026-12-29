// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine.Tests;

public sealed class ProgressLinesTests
{
    private static readonly TimeSpan s_elapsed = TimeSpan.FromSeconds(72);

    [Fact]
    public void A_bar_shows_completed_work_and_elapsed_time()
    {
        var lines = new ProgressLines(TextWriter.Null, null);
        Assert.Equal("Chain 1  [###############---------------]   50%  2,000 of 4,000  1:12",
            lines.Line(new("Chain 1", 2000, 4000), s_elapsed, 79));
        Assert.Equal("Iterations  2,000  1:12", lines.Line(new("Iterations", 2000), s_elapsed, 79));
        Assert.Equal("Empty  0 of 0  1:12", lines.Line(new("Empty", 0, 0), s_elapsed, 79));
    }

    [Fact]
    public void A_log_shows_plain_counts_and_escapes_the_name()
    {
        using var error = new StringWriter();
        var lines = new ProgressLines(error, null);
        lines.Show([new("a\u001B[2J\t\n", 1, 2)], s_elapsed);
        lines.Clear();
        Assert.Equal(@"a\u001B[2J\t\n  1 of 2  1:12" + Environment.NewLine, error.ToString());
    }

    [Fact]
    public void A_console_encoding_cannot_turn_a_name_into_an_escape()
    {
        using var error = new StreamWriter(Stream.Null, CodePagesEncodingProvider.Instance.GetEncoding(437)!);
        var lines = new ProgressLines(error, null);
        Assert.Equal(@"\u2190[31m  42  1:12", lines.Line(new("←[31m", 42), s_elapsed, 35));
    }

    [Fact]
    public void A_narrow_window_never_splits_a_wide_character_or_shows_part_of_a_count()
    {
        var lines = new ProgressLines(TextWriter.Null, null);
        var name = "東👩‍💻\u001B[2J" + new string('a', 10000);
        for (var width = 1; width < 100; width++)
        {
            var line = lines.Line(new(name, 1234, long.MaxValue), s_elapsed, width);
            Assert.InRange(DisplayText.Width(line), 1, width);
            Assert.DoesNotContain('\u001B', line);
            Assert.DoesNotContain('\uFFFD', line);
            if (width < 5)
            {
                Assert.All(line, character => Assert.Equal('.', character));
            }
            else
            {
                Assert.Contains("1,234", line, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void The_display_draws_only_the_rows_that_fit_and_clears_them_before_a_line()
    {
        using var error = new StringWriter();
        var lines = new ProgressLines(error, ProgressTerminalTests.Terminal(height: 2));
        lines.Show([new("A", 1), new("B", 2), new("C", 3)], s_elapsed);
        lines.WriteLine("Done\nfirst", s_elapsed);
        lines.Clear();
        const string Frame = "A  1  1:12\r\nB  2  1:12\r\u001B[2K\u001B[1A\u001B[2K";
        Assert.Equal(Frame + @"Done\nfirst" + Environment.NewLine + Frame, error.ToString());
    }

    [Fact]
    public void A_console_without_escapes_erases_one_line_with_spaces()
    {
        using var error = new StringWriter();
        var lines = new ProgressLines(error, ProgressTerminalTests.Terminal(escapes: false));
        lines.Show([new("東", 1), new("B", 2)], s_elapsed);
        lines.Clear();
        Assert.Equal("東  1  1:12\r" + new string(' ', 11) + "\r", error.ToString());
    }
}
