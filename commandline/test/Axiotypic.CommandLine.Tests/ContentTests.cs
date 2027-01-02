// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;

namespace Axiotypic.CommandLine.Tests;

public sealed class ContentTests
{
    [Fact]
    public async Task Redirecting_a_frame_keeps_every_row_and_every_digit()
    {
        var values = Enumerable.Range(1, 1_000).Select(row => row / 7d).ToArray();
        var frame = DataFrame.Create(Series.Create(values, name: "value"));
        var formatters = ContentFormatters.Empty.With<DataFrame>((data, options) =>
            RichContent.Create(new HeadingBlock(1, "Results")).Add(options.GetContent(data)));
        var writer = new ResultWriter<DataFrame>
        {
            Content = (data, options) => (options with { Formatters = formatters }).GetContent(data),
        };
        using var output = new StringWriter { NewLine = "\n" };

        await writer.WriteAsync(frame, OutputFormat.Text, output, TestContext.Current.CancellationToken);

        var lines = output.ToString().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Results", lines[0]);
        Assert.Equal(values.Select(value => value.ToString("R", CultureInfo.InvariantCulture)), lines[4..^1]);
    }

    [Fact]
    public async Task Redirecting_a_wide_frame_keeps_every_column()
    {
        var frame = DataFrame.Create([.. Enumerable.Range(1, 150).Select(column => Series.Create([column], name: $"c{column}"))]);
        var writer = new ResultWriter<DataFrame> { Content = (data, options) => options.GetContent(data) };
        foreach (var format in new[] { OutputFormat.Text, OutputFormat.Markdown, OutputFormat.Html })
        {
            using var output = new StringWriter();
            await writer.WriteAsync(frame, format, output, TestContext.Current.CancellationToken);
            Assert.All(Enumerable.Range(1, 150), column => Assert.Matches($@"\bc{column}\b", output.ToString()));
        }
    }

    [Fact]
    public async Task HTML_takes_the_first_heading_as_its_title_and_uses_the_output_encoding_and_line_ending()
    {
        var writer = new ResultWriter<int>
        {
            Content = (_, _) => RichContent.Create(
                new ParagraphBlock("Start"),
                new HeadingBlock(2, RichText.Strong("A & é")),
                new HeadingBlock(1, "Last")),
        };
        using var bytes = new MemoryStream();
        await using (var output = new StreamWriter(bytes, Encoding.ASCII) { NewLine = "\r\n" })
        {
            await writer.WriteAsync(0, OutputFormat.Html, output, TestContext.Current.CancellationToken);
        }

        var page = Encoding.ASCII.GetString(bytes.ToArray());
        Assert.StartsWith("<!DOCTYPE html>\r\n", page, StringComparison.Ordinal);
        Assert.Contains("<title>A &amp; &#xE9;</title>\r\n", page, StringComparison.Ordinal);
        Assert.Contains("<h2><strong>A &amp; &#xE9;</strong></h2>", page, StringComparison.Ordinal);
        Assert.EndsWith("</body>\r\n</html>\r\n", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_heading_HTML_uses_the_program_name_and_keeps_the_culture_of_the_tool()
    {
        var writer = new ResultWriter<double>
        {
            Culture = CultureInfo.GetCultureInfo("fr-FR"),
            Content = (value, options) => options.GetContent(value),
        };
        using var output = new StringWriter();

        await writer.WriteAsync(1.5, OutputFormat.Html, output, TestContext.Current.CancellationToken);

        Assert.Contains($"<title>{AppDomain.CurrentDomain.FriendlyName}</title>", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("<p>1,5</p>", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_buffer_uses_the_terminal_width_encoding_styles_and_limits()
    {
        var writer = new ResultWriter<string>
        {
            Content = (text, options) =>
            {
                Assert.Equal(ContentOptions.Default.MaxRows, options.MaxRows);
                Assert.Equal(ContentOptions.Default.MaxColumns, options.MaxColumns);
                Assert.Equal(ContentOptions.Default.MaxDigits, options.MaxDigits);
                return options.GetContent(RichText.Strong(text));
            },
        };
        var terminal = new TerminalSettings { Width = 5, Encoding = Encoding.ASCII, UsesEscapes = true };
        using var buffer = new StringWriter { NewLine = "\n" };

        await writer.WriteAsync("café lines", OutputFormat.Text, buffer, terminal, TestContext.Current.CancellationToken);

        Assert.Equal("\e[1mcaf?\e[22m\n\e[1mlines\e[22m\n", buffer.ToString());
    }

    [Fact]
    public async Task Redirected_output_has_the_culture_of_the_tool_and_no_limits()
    {
        var culture = CultureInfo.GetCultureInfo("fr-FR");
        var calls = 0;
        var writer = new ResultWriter<double>
        {
            Culture = culture,
            Content = (value, options) =>
            {
                calls++;
                Assert.Equal((null, null, null), (options.MaxRows, options.MaxColumns, options.MaxDigits));
                Assert.Same(culture, options.FormatProvider);
                return options.GetContent(value);
            },
        };
        foreach (var format in new[] { OutputFormat.Text, OutputFormat.Markdown, OutputFormat.Html })
        {
            using var output = new StringWriter();
            await writer.WriteAsync(1.5, format, output, TestContext.Current.CancellationToken);
        }

        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Markdown_and_redirected_text_describe_a_figure_without_making_it()
    {
        var writer = new ResultWriter<ImageBlock> { Content = (figure, _) => RichContent.Create(figure) };
        var figure = new ImageBlock("Counts by year", ImageSource.Svg(_ => Assert.Fail("The image was requested.")));
        foreach (var format in new[] { OutputFormat.Markdown, OutputFormat.Text })
        {
            using var output = new StringWriter { NewLine = "\n" };
            await writer.WriteAsync(figure, format, output, TestContext.Current.CancellationToken);
            Assert.Equal("Counts by year\n", output.ToString());
        }
    }

    [Fact]
    public async Task Failure_in_the_content_or_a_later_figure_leaves_the_output_empty()
    {
        var writer = new ResultWriter<bool>
        {
            Content = (fails, _) => fails ? throw new InvalidOperationException() : RichContent.Create(
                new HeadingBlock(1, "Results"),
                new ImageBlock("Counts", ImageSource.Png(_ => throw new InvalidOperationException()))),
        };
        using var output = new StringWriter();

        foreach (var fails in new[] { true, false })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => writer.WriteAsync(fails, OutputFormat.Html, output, TestContext.Current.CancellationToken));
            Assert.Empty(output.ToString());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancellation_while_making_the_content_or_image_stops_a_terminal_before_it_saves_the_page(bool beforeImage)
    {
        using var cancellation = new CancellationTokenSource();
        using var buffer = new StringWriter();
        var writer = new ResultWriter<int>
        {
            Content = (_, _) =>
            {
                if (beforeImage)
                {
                    cancellation.Cancel();
                }

                var source = ImageSource.Png(_ =>
                {
                    Assert.False(beforeImage);
                    cancellation.Cancel();
                });
                return RichContent.Create(new ImageBlock("Counts", source));
            },
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            writer.WriteAsync(0, OutputFormat.Text, buffer, new TerminalSettings { Width = 80 }, cancellation.Token));
        Assert.Empty(buffer.ToString());
    }

    // The table does not look at the token after it cancels, so only the check before the next block can stop the writer.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cancellation_stops_the_writer_before_the_next_block(bool isNested)
    {
        using var cancellation = new CancellationTokenSource();
        using var buffer = new StringWriter();
        var image = new ImageBlock("Counts", ImageSource.Svg(_ => Assert.Fail("The writer went on.")));
        var content = RichContent.Create(new TableBlock([new("n")], [["1"]]), image);
        var writer = new ResultWriter<RichContent>
        {
            Content = (result, _) => isNested ? RichContent.Create(new RawBlock("text/html", "<hr>", result)) : result,
            TableWriter = (_, _) => cancellation.Cancel(),
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            writer.WriteAsync(content, OutputFormat.Text, buffer, new TerminalSettings { Width = 80 }, cancellation.Token));

        Assert.Empty(buffer.ToString());
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("the second figure")]
    [InlineData("a cancellation before the next block")]
    [InlineData("a cancellation after the last block")]
    [InlineData("the output")]
    public async Task A_figure_stays_only_if_the_result_reaches_the_output(string problem)
    {
        using var cancellation = new CancellationTokenSource();
        using var buffer = new StringWriter();
        using var broken = new BrokenWriter();
        // The name of the page comes from the title, so no other test or program has a page with this name.
        var title = $"first-{Guid.NewGuid():N}";
        string? saved = null;
        var second = ImageSource.Svg(_ =>
        {
            saved = Directory.EnumerateDirectories(Path.GetTempPath(), "axiotypic-*")
                .Select(directory => Path.Combine(directory, $"{title}.html"))
                .Single(File.Exists);
            if (problem is "the second figure")
            {
                throw new InvalidOperationException();
            }

            if (problem.StartsWith("a cancellation", StringComparison.Ordinal))
            {
                cancellation.Cancel();
            }
        });
        var content = RichContent.Create(new ImageBlock("One", ImageSource.Svg(_ => { })) { Title = title }, new ImageBlock("Two", second));
        if (problem is "a cancellation before the next block")
        {
            content = content.Add(new ParagraphBlock("End"));
        }

        var writer = new ResultWriter<RichContent> { Content = (result, _) => result };

        var error = await Record.ExceptionAsync(() => writer.WriteAsync(
            content, OutputFormat.Text, problem is "the output" ? broken : buffer, new TerminalSettings { Width = 80 }, cancellation.Token));

        Assert.NotNull(saved);
        var directory = Path.GetDirectoryName(saved)!;
        if (problem is "nothing")
        {
            Assert.Null(error);
            Assert.Contains(saved, buffer.ToString(), StringComparison.Ordinal);
            Assert.Equal(2, Directory.GetFiles(directory).Length);
            Directory.Delete(directory, recursive: true);
            return;
        }

        var expected = problem is "the output" ? typeof(IOException)
            : problem is "the second figure" ? typeof(InvalidOperationException) : typeof(OperationCanceledException);
        Assert.IsType(expected, error);
        Assert.Empty(buffer.ToString());
        Assert.False(Directory.Exists(directory));
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData(SavedFiles.AtTerminal, true, true)]
    [InlineData(SavedFiles.AtTerminal, false, false)]
    [InlineData(SavedFiles.Always, true, true)]
    [InlineData(SavedFiles.Always, false, true)]
    [InlineData(SavedFiles.Never, true, false)]
    [InlineData(SavedFiles.Never, false, false)]
    public async Task The_policy_decides_whether_text_makes_and_saves_a_figure(SavedFiles? files, bool isTerminal, bool saves)
    {
        var requests = 0;
        var title = $"counts-{Guid.NewGuid():N}";
        var figure = new ImageBlock("Counts by year", ImageSource.Svg(_ => requests++)) { Title = title };
        var writer = files is { } policy
            ? new ResultWriter<ImageBlock> { Content = Show, Files = policy }
            : new ResultWriter<ImageBlock> { Content = Show };
        using var output = new StringWriter { NewLine = "\n" };

        // Without settings for a terminal, the writer sees that a StringWriter is not one.
        await writer.WriteAsync(
            figure, OutputFormat.Text, output, isTerminal ? new TerminalSettings { Width = 80 } : null, TestContext.Current.CancellationToken);

        // The writer makes the image before the directory, so without a request there is no directory either.
        Assert.Equal(saves ? 1 : 0, requests);
        var lines = output.ToString().Split('\n');
        Assert.Equal([title, "Counts by year"], lines[..2]);
        if (!saves)
        {
            Assert.Equal([""], lines[2..]);
            return;
        }

        Assert.Equal(4, lines.Length);
        // Delete only the page with this title, and a directory only if it is empty.
        Assert.Equal($"{title}.html", Path.GetFileName(lines[2]));
        var directory = Path.GetDirectoryName(lines[2])!;
        var saved = Directory.GetFileSystemEntries(directory);
        File.Delete(lines[2]);
        Assert.Equal([lines[2]], saved);
        Assert.StartsWith("axiotypic-", Path.GetFileName(directory), StringComparison.Ordinal);
        Assert.Equal(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(directory));
        Directory.Delete(directory);

        static RichContent Show(ImageBlock image, ContentOptions options) => RichContent.Create(image);
    }

    [Fact]
    public async Task Always_saves_nothing_for_formats_other_than_text()
    {
        var title = $"other-{Guid.NewGuid():N}";
        var requests = 0;
        var writer = new ResultWriter<int>
        {
            Content = (_, _) => RichContent.Create(new ImageBlock("Counts by year", ImageSource.Svg(_ => requests++)) { Title = title }),
            Json = JsonSerializerOptions.Web.GetTypeInfo<int>(),
            Files = SavedFiles.Always,
        };
        foreach (var (format, images) in new[] { (OutputFormat.Json, 0), (OutputFormat.Markdown, 0), (OutputFormat.Html, 1) })
        {
            using var output = new StringWriter();
            await writer.WriteAsync(0, format, output, new TerminalSettings { Width = 80 }, TestContext.Current.CancellationToken);
            Assert.Equal(images, requests);
        }

        Assert.DoesNotContain(
            Directory.EnumerateDirectories(Path.GetTempPath(), "axiotypic-*"), directory => File.Exists(Path.Combine(directory, $"{title}.html")));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void A_policy_that_does_not_exist_is_refused(int files) =>
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new ResultWriter<int> { Files = (SavedFiles)files });

    [Theory]
    [InlineData("the second figure")]
    [InlineData("a cancellation")]
    [InlineData("the output")]
    public async Task A_page_that_cannot_be_deleted_does_not_hide_the_first_error(string problem)
    {
        using var cancellation = new CancellationTokenSource();
        using var buffer = new StringWriter();
        using var broken = new BrokenWriter();
        var title = $"kept-{Guid.NewGuid():N}";
        string? directory = null;
        var second = ImageSource.Svg(_ =>
        {
            directory = Directory.EnumerateDirectories(Path.GetTempPath(), "axiotypic-*")
                .Single(candidate => File.Exists(Path.Combine(candidate, $"{title}.html")));
            // A file in place of the directory makes its deletion fail on every system, also for an administrator.
            Directory.Delete(directory, recursive: true);
            File.WriteAllText(directory, "");
            if (problem is "the second figure")
            {
                throw new InvalidOperationException("first");
            }

            if (problem is "a cancellation")
            {
                cancellation.Cancel();
            }
        });
        var writer = new ResultWriter<RichContent> { Content = (result, _) => result, Files = SavedFiles.Always };
        var content = RichContent.Create(new ImageBlock("One", ImageSource.Svg(_ => { })) { Title = title }, new ImageBlock("Two", second));
        try
        {
            var error = await Record.ExceptionAsync(() => writer.WriteAsync(
                content, OutputFormat.Text, problem is "the output" ? broken : buffer, cancellation.Token));

            if (problem is "a cancellation")
            {
                Assert.Equal(cancellation.Token, Assert.IsType<OperationCanceledException>(error).CancellationToken);
            }
            else
            {
                Assert.Equal(problem is "the output" ? typeof(IOException) : typeof(InvalidOperationException), error?.GetType());
                Assert.Equal("first", error?.Message);
            }

            Assert.Empty(buffer.ToString());
            Assert.True(File.Exists(directory));
        }
        finally
        {
            if (directory is not null)
            {
                File.Delete(directory);
            }
        }
    }

    private sealed class BrokenWriter : StringWriter
    {
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) => throw new IOException("first");
    }
}
