// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine.Tests;

public sealed class ProgressLinesTests
{
    // This must not erase from the top left corner down, because tmux would then copy the screen to its history.
    internal const string Erase = "\r\u001B[1C\u001B[J\r\u001B[2K";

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
        const string Frame = "A  1  1:12\r\nB  2  1:12\r\u001B[1A" + Erase;
        Assert.Equal(Frame + @"Done\nfirst" + Environment.NewLine + Frame, error.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_window_that_becomes_narrower_keeps_no_old_row(bool wraps)
    {
        using var error = new StringWriter();
        var console = new ProgressTerminalTests.TestConsole(error);
        var lines = new ProgressLines(error, ProgressTerminal.For(error, console, "xterm"));
        var screen = new Screen(wraps);
        ProgressStep[] steps = [new("Chain 1", 2000, 4000), new("Chain 2", 2000, 4000)];
        error.WriteLine("Before");
        lines.Show(steps, s_elapsed);
        screen.Write(error);

        console.WindowWidth = 40;
        screen.Narrow(40);
        lines.Show(steps, s_elapsed);
        screen.Write(error);
        Assert.Equal(["Before", "Chain 1  2,000 of 4,000  1:12", "Chain 2  2,000 of 4,000  1:12"], screen.Lines);

        console.WindowWidth = 20;
        screen.Narrow(20);
        lines.Clear();
        error.WriteLine("Result");
        screen.Write(error);
        Assert.Equal(["Before", "Result"], screen.Lines);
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

    [Fact]
    public void A_console_without_escapes_erases_the_whole_line_after_its_window_becomes_narrower()
    {
        using var error = new StringWriter();
        var console = new ProgressTerminalTests.TestConsole(error) { AcceptsEscapes = false };
        var lines = new ProgressLines(error, ProgressTerminal.For(error, console, "xterm"));
        lines.Show([new("Files", 1234)], s_elapsed);
        console.WindowWidth = 10;
        lines.Clear();
        Assert.Equal("Files  1,234  1:12\r" + new string(' ', 18) + "\r", error.ToString());
    }

    [Fact]
    public void A_drawing_replaces_the_last_one_in_a_single_write()
    {
        using var error = new Writes();
        var lines = new ProgressLines(error, ProgressTerminalTests.Terminal());
        lines.Show([new("A", 1)], s_elapsed);
        lines.Show([new("A", 2)], s_elapsed);
        Assert.Equal(["A  1  1:12\r", Erase + "A  2  1:12\r"], error.Values);
    }

    [Fact]
    public void What_a_command_writes_stays_above_the_counts()
    {
        using var error = new StringWriter();
        var lines = new ProgressLines(error, ProgressTerminalTests.Terminal());
        var screen = new Screen(wraps: true);
        lines.Show([new("A", 1), new("B", 2)], s_elapsed);

        lines.Write("warning", endsLine: true, s_elapsed);
        screen.Write(error);
        Assert.Equal(["warning", "A  1  1:12", "B  2  1:12"], screen.Lines);

        lines.Write("one\ntwo\n", endsLine: false, s_elapsed);
        screen.Write(error);
        Assert.Equal(["warning", "one", "two", "A  1  1:12", "B  2  1:12"], screen.Lines);
    }

    [Fact]
    public void Nothing_draws_over_a_line_that_has_not_ended()
    {
        using var error = new StringWriter();
        var lines = new ProgressLines(error, ProgressTerminalTests.Terminal());
        var screen = new Screen(wraps: true);
        lines.Show([new("A", 1)], s_elapsed);

        lines.Write("Reading", endsLine: false, s_elapsed);
        lines.Show([new("A", 2)], s_elapsed);
        lines.Write("", endsLine: false, s_elapsed);
        screen.Write(error);
        Assert.Equal(["Reading"], screen.Lines);

        lines.Write(" is done", endsLine: true, s_elapsed);
        screen.Write(error);
        Assert.Equal(["Reading is done", "A  2  1:12"], screen.Lines);
    }

    private sealed class Writes : StringWriter
    {
        public List<string?> Values { get; } = [];

        public override void Write(string? value) => Values.Add(value);
    }

    /// <summary>
    /// The text of a terminal. When its window becomes narrower, a line that no longer fits either wraps or loses its end.
    /// The cursor stays with its text.
    /// </summary>
    private sealed class Screen(bool wraps)
    {
        private readonly List<string> _lines = [""];
        private int _row;
        private int _column;

        public IEnumerable<string> Lines => _lines.Select(line => line.TrimEnd()).Where(line => line.Length > 0);

        public void Narrow(int width)
        {
            var above = _lines.Take(_row).Sum(line => Pieces(line).Length);
            var lines = _lines.SelectMany(Pieces).ToList();
            _row = above + (wraps ? _column / width : 0);
            _column = wraps ? _column % width : Math.Min(_column, width - 1);
            _lines.Clear();
            _lines.AddRange(lines);

            string[] Pieces(string line) =>
                line.Length <= width ? [line] : wraps ? [.. line.Chunk(width).Select(piece => new string(piece))] : [line[..width]];
        }

        public void Write(StringWriter output)
        {
            var text = output.ToString();
            _ = output.GetStringBuilder().Clear();
            for (var i = 0; i < text.Length; i++)
            {
                switch (text[i])
                {
                    case '\r':
                        _column = 0;
                        break;
                    case '\n':
                        _column = 0;
                        _row++;
                        if (_row == _lines.Count)
                        {
                            _lines.Add("");
                        }

                        break;
                    case '\u001B':
                        var end = text.AsSpan(i).IndexOfAny("ACJK") + i;
                        Control(text[end], int.TryParse(text.AsSpan(i + 2, end - i - 2), out var number) ? number : 0);
                        i = end;
                        break;
                    default:
                        var line = _lines[_row].PadRight(_column + 1);
                        _lines[_row] = $"{line[.._column]}{text[i]}{line[(_column + 1)..]}";
                        _column++;
                        break;
                }
            }
        }

        private void Control(char command, int number)
        {
            switch (command, number)
            {
                case ('A', > 0):
                    _row = Math.Max(0, _row - number);
                    break;
                case ('C', > 0):
                    _column += number;
                    break;
                case ('J', 0):
                    _lines[_row] = _lines[_row][..Math.Min(_column, _lines[_row].Length)];
                    _lines.RemoveRange(_row + 1, _lines.Count - _row - 1);
                    break;
                case ('K', 2):
                    _lines[_row] = "";
                    break;
                default:
                    throw new NotSupportedException($"{command} {number}");
            }
        }
    }
}
