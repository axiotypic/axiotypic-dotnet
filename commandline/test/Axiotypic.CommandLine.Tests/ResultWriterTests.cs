// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Content;
using Spectre.Console;

namespace Axiotypic.CommandLine.Tests;

/// <summary>Results as text, tables and JSON, and the option that chooses.</summary>
public sealed class ResultWriterTests : IDisposable
{
    private static readonly Place[] s_places = [new("Åbo", 1234.5, new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero)), new("Rome", 7, null)];

    private readonly StringWriter _output = new() { NewLine = "\n" };
    private readonly StringWriter _error = new();

    private static ResultWriter<Place[]> EveryFormat => new()
    {
        Content = static (places, options) => RichContent.Create(
            TableBlock.Create(options, places, new("Name", place => place.Name), new("Distance", place => place.Distance) { Alignment = CellAlignment.Start })),
        Json = PlaceJson.Default.PlaceArray,
    };

    [Theory]
    [InlineData("list", "Name  Distance\n----  --------\nÅbo   1234.5\nRome  7\n")]
    [InlineData("list --output text", "Name  Distance\n----  --------\nÅbo   1234.5\nRome  7\n")]
    [InlineData("list -o json", """[{"Name":"\u00C5bo","Distance":1234.5,"Seen":"2026-03-04T05:06:07+00:00"},{"Name":"Rome","Distance":7,"Seen":null}]""" + "\n")]
    public async Task The_option_chooses_the_format(string arguments, string expected)
    {
        Assert.Equal(0, await RunAsync(EveryFormat, results => results.CreateOption(OutputFormat.Text), arguments));

        Assert.Equal(expected, _output.ToString());
        Assert.Empty(_error.ToString());
    }

    [Theory]
    [InlineData("table")]
    [InlineData("JSON")]
    [InlineData("1")]
    public async Task The_parser_refuses_a_format_that_the_command_does_not_support(string format)
    {
        var results = new ResultWriter<Place[]> { Json = PlaceJson.Default.PlaceArray };

        Assert.Equal(64, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Json), $"list --output {format}"));

        Assert.Empty(_output.ToString());
        Assert.Equal(
            ["Argument '" + format + "' not recognized. Must be one of:", "'json'"],
            _error.ToString().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData("list --output")]
    [InlineData("list --output text --output json")]
    public async Task The_option_takes_one_format(string arguments)
    {
        Assert.Equal(64, await RunAsync(EveryFormat, results => results.CreateOption(OutputFormat.Text), arguments));

        Assert.Empty(_output.ToString());
        Assert.Contains("--output", _error.ToString().TrimEnd(), StringComparison.Ordinal);
        Assert.DoesNotContain('\n', _error.ToString().TrimEnd());
    }

    // System.CommandLine runs the command's validators before it checks the option.
    [Fact]
    public async Task A_wrong_format_is_reported_even_if_a_validator_of_the_command_reads_the_option()
    {
        var format = EveryFormat.CreateOption(OutputFormat.Text);
        var list = new Command("list") { format };
        list.Validators.Add(result =>
        {
            if (result.GetValue(format) == OutputFormat.Markdown)
            {
                result.AddError("No Markdown.");
            }
        });
        list.SetAction((_, _) => Task.CompletedTask);
        var tool = new CommandLineRunner(new RootCommand { list }) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };

        Assert.Equal(64, await tool.RunAsync(["list", "-o", "csv"], _output, _error, TestContext.Current.CancellationToken));
        Assert.StartsWith("Argument 'csv' not recognized. Must be one of:", _error.ToString(), StringComparison.Ordinal);
        Assert.Equal(64, await tool.RunAsync(["list", "-o", "markdown"], _output, _error, TestContext.Current.CancellationToken));
        Assert.EndsWith("No Markdown.", _error.ToString().TrimEnd(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(64, "Argument 'csv' not recognized. Must be one of: 'text' 'markdown' 'html' 'json'", "--output", "csv")]
    [InlineData(64, "Argument 'csv' not recognized. Must be one of: 'text' 'markdown' 'html' 'json'", "-o", "csv")]
    [InlineData(3, "")] // System.CommandLine runs the validator before it adds the default.
    [InlineData(64, "No text.", "-o", "text")]
    [InlineData(64, "Required argument missing for option: '--output'.", "--output")]
    [InlineData(64, "Option '--output' expects a single argument but 2 were provided.", "--output", "json", "-o", "html")]
    [InlineData(3, "", "-o", "json")]
    [InlineData(0, "", "-o", "csv", "--help")]
    [InlineData(0, "", "[suggest:11]", "--output ma")]
    public async Task A_validator_that_refuses_the_default_never_hides_a_wrong_format(int exitCode, string error, params string[] args)
    {
        var (root, ran) = WithoutDefault(EveryFormat, OutputFormat.Text, "--output", "-o");

        Assert.Equal(exitCode, await RunAsync(root, args));

        Assert.Equal(error, OneLine(_error));
        Assert.Equal(exitCode == 3, ran());
    }

    [Theory]
    [InlineData("--format")]
    [InlineData("-f")]
    public async Task A_wrong_format_is_named_for_a_writer_with_one_format_and_an_option_with_another_name(string option)
    {
        var results = new ResultWriter<Place[]> { Json = PlaceJson.Default.PlaceArray };
        var (root, ran) = WithoutDefault(results, OutputFormat.Json, "--format", "-f");

        Assert.Equal(64, await RunAsync(root, option, "text"));

        Assert.Equal("Argument 'text' not recognized. Must be one of: 'json'", OneLine(_error));
        Assert.False(ran());
    }

    [Fact]
    public void A_validator_gets_the_format_that_the_user_gave()
    {
        var format = EveryFormat.CreateOption(OutputFormat.Text);
        var root = new RootCommand { format };
        var seen = new List<OutputFormat?>();
        root.Validators.Add(result => seen.Add(result.GetValue(format)));

        var omitted = root.Parse([]);
        var text = root.Parse(["-o", "text"]);

        Assert.Equal([null, OutputFormat.Text], seen);
        Assert.Empty(omitted.Errors);
        Assert.Empty(text.Errors);
        Assert.Equal([OutputFormat.Text, OutputFormat.Text], [omitted.GetValue(format), text.GetValue(format)]);
    }

    // A tool can parse without the runner. Its validator then gets the error, as it does for any other bad value.
    [Fact]
    public void Reading_a_wrong_format_names_it_and_the_choices()
    {
        var format = EveryFormat.CreateOption(OutputFormat.Text);
        var root = new RootCommand { format };
        var problem = "";
        root.Validators.Add(result => problem = Assert.Throws<InvalidOperationException>(() => result.GetValue(format)).Message);

        var error = Assert.Single(root.Parse(["-o", "csv"]).Errors);

        Assert.Equal("Argument 'csv' not recognized. Must be one of:\n\t'text'\n\t'markdown'\n\t'html'\n\t'json'", problem.ReplaceLineEndings("\n"));
        Assert.Equal(problem, error.Message);
    }

    private static string OneLine(StringWriter writer) =>
        string.Join(' ', writer.ToString().Split((char[])['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A command that refuses the default format, and whether it ran.</summary>
    private static (RootCommand Root, Func<bool> Ran) WithoutDefault<T>(
        ResultWriter<T> results, OutputFormat defaultFormat, string name, params string[] aliases)
    {
        var ran = false;
        var format = results.CreateOption(defaultFormat, name, aliases);
        var root = new RootCommand { format };
        root.Validators.Add(result =>
        {
            if (result.GetValue(format) == defaultFormat)
            {
                result.AddError($"No {defaultFormat}.");
            }
        });
        root.SetAction(_ =>
        {
            ran = true;
            return 3;
        });
        return (root, () => ran);
    }

    [Fact]
    public async Task Help_and_completion_list_only_the_formats_of_the_command()
    {
        var results = new ResultWriter<Place[]> { Json = PlaceJson.Default.PlaceArray };

        Assert.Equal(0, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Json), "list --help"));

        Assert.Contains("-o, --output <json>  How to write the result. [default: json]", _output.ToString(), StringComparison.Ordinal);
        var root = new RootCommand { new Command("list") { results.CreateOption(OutputFormat.Json) } };
        Assert.Equal(["json"], root.Parse("list --output ").GetCompletions().Select(completion => completion.Label));
    }

    [Theory]
    [InlineData(false, "html|markdown|text")]
    [InlineData(true, "html|json|markdown|text")]
    public async Task Content_adds_three_formats_and_JSON_remains_optional(bool json, string formats)
    {
        var results = new ResultWriter<Place[]>
        {
            Content = (places, options) => options.GetContent(places.Length),
            Json = json ? PlaceJson.Default.PlaceArray : null,
        };

        Assert.Equal(0, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Markdown), "list --help"));
        Assert.Contains($"--output <{formats}>", _output.ToString(), StringComparison.Ordinal);
        var root = new RootCommand { new Command("list") { results.CreateOption(OutputFormat.Html) } };
        Assert.Equal(formats, string.Join('|', root.Parse("list --output ").GetCompletions().Select(completion => completion.Label)));
        Assert.Equal(64, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Text), "list -o table"));
    }

    [Fact]
    public async Task A_command_can_write_consecutive_lines_without_treating_a_name_as_another_line()
    {
        var results = new ResultWriter<Place[]>
        {
            Content = (places, options) => ResultContent.Lines(places.Select(place => options.Text($"{place.Name} is {place.Distance} km away"))),
        };
        await results.WriteAsync([s_places[0], new("a\nb", 7, null)], OutputFormat.Text, _output, TestContext.Current.CancellationToken);
        Assert.Equal("Åbo is 1234.5 km away\na\\nb is 7 km away\n", _output.ToString());
        Assert.Empty(ResultContent.Lines([]).Blocks);
        Assert.Throws<ArgumentException>("lines", () => ResultContent.Lines([null!]));
    }

    [Fact]
    public async Task A_tool_can_give_the_option_another_name()
    {
        Assert.Equal(0, await RunAsync(EveryFormat, results => results.CreateOption(OutputFormat.Text, "--format", "-f"), "list -f text"));

        Assert.StartsWith("Name", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal(64, await RunAsync(EveryFormat, results => results.CreateOption(OutputFormat.Text, "--format"), "list -o text"));
    }

    [Fact]
    public async Task A_tool_keeps_its_own_switch_exit_codes_and_JSON()
    {
        // Another shape, another naming policy, characters as they are, and lines: all of it is the tool's own.
        var results = new ResultWriter<Report>
        {
            Content = (report, options) => options.GetContent(options.Text($"{report.AllPlaces.Count} places")),
            Json = ReportJson.Default.Report,
        };
        var json = new Option<bool>("--json");
        var command = new Command("report") { json };
        command.SetAction(async (parsed, cancellationToken) =>
        {
            await results.WriteAsync(
                new Report(["Åbo"], 2), parsed.GetValue(json) ? OutputFormat.Json : OutputFormat.Text, parsed.InvocationConfiguration.Output, cancellationToken);
            return 12;
        });
        var tool = new CommandLineRunner(new RootCommand { command }) { ParseErrorExitCode = 10, FailureExitCode = 11, CancellationExitCode = 13 };
        using var bytes = new MemoryStream();
        await using (var output = new StreamWriter(bytes, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { NewLine = "\n" })
        {
            Assert.Equal(12, await tool.RunAsync(["report", "--json"], output, _error, TestContext.Current.CancellationToken));
        }

        Assert.Equal(12, await tool.RunAsync(["report"], _output, _error, TestContext.Current.CancellationToken));
        Assert.Equal(10, await tool.RunAsync(["report", "--jason"], _output, _error, TestContext.Current.CancellationToken));

        Assert.Equal("{\n  \"all_places\": [\n    \"Åbo\"\n  ],\n  \"schema\": 2\n}\n"u8, bytes.ToArray());
        Assert.Equal("1 places\n", _output.ToString());
    }

    // The console of Windows often has a code page such as 850. Latin-1 also has the letter, and stores it in its own way.
    [Fact]
    public async Task JSON_uses_only_ASCII_for_a_Latin_1_writer()
    {
        var results = new ResultWriter<Report> { Json = ReportJson.Default.Report };
        using var bytes = new MemoryStream();
        await using (var output = new StreamWriter(bytes, Encoding.Latin1))
        {
            await results.WriteAsync(new Report(["Åbo", "東京", "🏛"], 2), OutputFormat.Json, output, TestContext.Current.CancellationToken);
        }

        Assert.True(Ascii.IsValid(bytes.ToArray()));
        Assert.Equal(["Åbo", "東京", "🏛"], JsonSerializer.Deserialize(bytes.ToArray(), ReportJson.Default.Report)!.AllPlaces);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("markdown")]
    [InlineData("html")]
    [InlineData("json")]
    public async Task A_result_that_fails_part_way_writes_nothing(string format)
    {
        var results = new ResultWriter<Broken[]>
        {
            Content = (items, options) => RichContent.Create(TableBlock.Create(options, items, new ContentColumn<Broken>("Name", item => item.Name))),
            Json = PlaceJson.Default.BrokenArray,
        };

        Assert.Equal(70, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Text), $"list -o {format}", [new(false), new(true)]));

        Assert.Empty(_output.ToString());
        Assert.Contains("The name is broken.", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_canceled_command_writes_no_result()
    {
        using var cancellation = new CancellationTokenSource();
        var results = new ResultWriter<Place[]>
        {
            Content = (_, options) =>
            {
                cancellation.Cancel();
                return options.GetContent("one");
            },
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => results.WriteAsync([], OutputFormat.Text, _output, cancellation.Token));

        Assert.Empty(_output.ToString());
    }

    [Fact]
    public async Task A_cancellation_while_making_the_table_stops_a_custom_writer()
    {
        using var cancellation = new CancellationTokenSource();
        var results = new ResultWriter<Place[]>
        {
            Content = (places, options) =>
            {
                cancellation.Cancel();
                return EveryFormat.Content!(places, options);
            },
            TableWriter = (_, _) => Assert.Fail("The writer ran."),
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => results.WriteAsync(s_places, OutputFormat.Text, _output, cancellation.Token));
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public async Task Cancellation_in_the_custom_writer_discards_the_buffered_table()
    {
        using var cancellation = new CancellationTokenSource();
        var results = new ResultWriter<Place[]>
        {
            Content = EveryFormat.Content,
            TableWriter = (table, output) =>
            {
                output.WriteLine(table.Rows.Length);
                cancellation.Cancel();
            },
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => results.WriteAsync(s_places, OutputFormat.Text, _output, cancellation.Token));
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public async Task Text_escapes_directional_marks_in_values()
    {
        var results = new ResultWriter<string> { Content = (value, options) => options.GetContent(options.Text(value)) };

        await results.WriteAsync("a\u061C\u200E\u200Fb", OutputFormat.Text, _output, TestContext.Current.CancellationToken);

        Assert.Equal("a\\u061C\\u200E\\u200Fb\n", _output.ToString());
    }

    // .NET puts the mark before the minus sign in Hebrew. The same mark in a string can come from somebody else.
    [Theory]
    [InlineData(65001, "\u200E-1.5")]
    [InlineData(1255, "\u200E-1.5")]
    [InlineData(1252, "-1.5")] // lacks the mark
    [InlineData(437, "-1.5")]
    public async Task A_number_in_Hebrew_keeps_its_direction_mark_but_a_string_shows_one_as_an_escape(int codePage, string number)
    {
        var results = new ResultWriter<double>
        {
            Content = (value, options) => RichContent.Create(
                new ParagraphBlock(options.Text($"{value}|{"\u200E-1.5"}|{value,6:F1}")),
                TableBlock.Create(options, [value], new("n", item => item), new("s", item => "\u200E-1.5"),
                    new("date", item => new DateOnly(2026, 12, 8)) { Format = "d" })),
            Culture = CultureInfo.GetCultureInfo("he-IL"),
        };

        // Alignment counts the mark in the number before a code page can drop it.
        var text = await EncodeAsync(results, -1.5, OutputFormat.Text, codePage);
        Assert.StartsWith($"{number}|\\u200E-1.5| {number}\n", text, StringComparison.Ordinal);
        Assert.EndsWith($"\n{number}  \\u200E-1.5  8.12.2026\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_writer_of_the_tool_gets_the_direction_mark_of_a_number_too()
    {
        var results = new ResultWriter<double>
        {
            Content = (value, options) => RichContent.Create(TableBlock.Create(options, [value], new("n", item => item), new("s", item => "\u200E"))),
            TableWriter = (table, output) => output.Write(string.Join('|', table.Rows[0])),
            Culture = CultureInfo.GetCultureInfo("he-IL"),
        };

        Assert.Equal("\u200E-1.5|\\u200E", await EncodeAsync(results, -1.5, OutputFormat.Text, 65001));
        Assert.Equal("-1.5|\\u200E", await EncodeAsync(results, -1.5, OutputFormat.Text, 437));
    }

    [Fact]
    public async Task A_code_block_can_indent_escaped_values_with_a_tab()
    {
        var results = new ResultWriter<string>
        {
            Content = (value, options) =>
            {
                var line = options.Text($"{value}|{'\a'}|{value.Length:D3}");
                return RichContent.Create(new CodeBlock("\t" + TextContentWriter.Render(line, options)));
            },
        };

        await results.WriteAsync("red\e[31m\r\n\tC:\\new\u0085\u202Etxt\u2028é", OutputFormat.Text, _output, TestContext.Current.CancellationToken);

        Assert.Equal("""red\u001B[31m\r\n\tC:\new\u0085\u202Etxt\u2028é|\u0007|024""", _output.ToString().Trim());
        Assert.StartsWith("    \t", _output.ToString(), StringComparison.Ordinal);
    }

    // The code pages of a Windows console, such as the first four, write an arrow or a note as a control character.
    [Theory]
    [InlineData(437)]
    [InlineData(850)]
    [InlineData(852)]
    [InlineData(866)]
    [InlineData(932)]
    [InlineData(1252)]
    public async Task No_character_of_a_value_becomes_a_control_character_in_the_encoding_of_the_output(int codePage)
    {
        var value = string.Concat(Enumerable.Range(0, 0x10000).Select(number => (char)number).Where(character => !char.IsSurrogate(character))) + "🏛";
        var results = new ResultWriter<string> { Content = (item, options) => options.GetContent(options.Text(item)) };
        var tables = new ResultWriter<string>
        {
            Content = (item, _) => RichContent.Create(new TableBlock([new(item)], [[item]]) { Title = item, Notes = [item], EmptyText = item }),
        };
        var own = new ResultWriter<string>
        {
            Content = tables.Content,
            TableWriter = (table, output) => output.Write($"{table.Title}{table.EmptyText}{table.Notes[0]}{table.Columns[0].Text}{table.Rows[0][0]}"),
        };

        // A table has a title, a heading, dashes, a row, a note and two empty lines.
        foreach (var (writer, lines) in new[] { (results, 1), (tables, 7), (own, 0) })
        {
            var text = await EncodeAsync(writer, value, OutputFormat.Text, codePage);
            Assert.Equal(Enumerable.Repeat('\n', lines), text.Where(char.IsControl));
        }

        // An encoding that refuses what it lacks gets an escape in its place.
        var strict = await EncodeAsync(results, value, OutputFormat.Text, codePage, isStrict: true);
        Assert.Equal("\n", string.Concat(strict.Where(char.IsControl)));
        Assert.EndsWith("\\uD83C\\uDFDB\n", strict, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_character_that_would_become_a_control_character_is_shown_as_an_escape_and_others_as_the_encoding_has_them()
    {
        var results = new ResultWriter<string> { Content = (value, options) => options.GetContent(options.Text($"Name: {value}")) };

        Assert.Equal("Name: \\u2190[31mé\\u266A Ω ??\n", await EncodeAsync(results, "←[31mé♪ Ω 東京", OutputFormat.Text, 437));
        Assert.Equal("Name: ←[31mé♪ Ω 東京\n", await EncodeAsync(results, "←[31mé♪ Ω 東京", OutputFormat.Text, 65001));
    }

    [Fact]
    public async Task Numbers_and_dates_use_the_invariant_culture_unless_the_tool_chooses_another()
    {
        var invariant = new ResultWriter<Place[]> { Content = Describe };
        var german = new ResultWriter<Place[]> { Content = Describe, Culture = CultureInfo.GetCultureInfo("de-DE") };
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        try
        {
            foreach (var (results, number, date) in new[] { (invariant, "1,234.5", "03/04/2026"), (german, "1.234,5", "04.03.2026") })
            {
                await results.WriteAsync(s_places, OutputFormat.Text, _output, TestContext.Current.CancellationToken);
                var text = _output.ToString();
                Assert.StartsWith($"Farthest: {number}\n{number}  {date}\n\n", text, StringComparison.Ordinal);
                Assert.Contains($"\n{number}  {date}\n", text, StringComparison.Ordinal);
                _ = _output.GetStringBuilder().Clear();
            }

            Assert.Equal("fr-FR", CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        static RichContent Describe(Place[] places, ContentOptions options)
        {
            // C# formats the inner string by itself, in the current culture.
            var farthest = $"{places[0].Distance:N1}";
            return ResultContent.Lines([
                options.Text($"Farthest: {farthest}"),
                options.Text($"{places[0].Distance:N1}  {places[0].Seen:d}"),
            ]).Add(TableBlock.Create(options, places,
                new("Distance", place => place.Distance) { Format = "N1" },
                new("Seen", place => place.Seen) { Format = "d" }));
        }
    }

    [Fact]
    public async Task A_tool_can_replace_the_table_writer()
    {
        var results = new ResultWriter<Place[]>
        {
            Content = (places, options) => RichContent.Create(new TableBlock(
                TableBlock.Create(options, places, new("Name\t", place => place.Name), new("Distance", place => place.Distance)))
            {
                Title = "Places\a",
            }),
            TableWriter = (table, output) =>
            {
                output.WriteLine($"# {table.Title}");
                output.WriteLine(string.Join('|', table.Columns.Select(column => $"{column.Text}:{column.Alignment}")));
                foreach (var row in table.Rows)
                {
                    output.WriteLine(string.Join('|', row));
                }
            },
        };

        await results.WriteAsync([new("a\nb", 1.5, null)], OutputFormat.Text, _output, TestContext.Current.CancellationToken);

        Assert.Equal("# Places\\u0007\nName\\t:Start|Distance:End\na\\nb|1.5\n", _output.ToString());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task A_table_writer_can_tell_whether_a_column_that_it_shows_lost_digits(int rounded, bool hasNote)
    {
        var results = new ResultWriter<int>
        {
            Content = (_, options) => RichContent.Create(new TableBlock(TableBlock.Create(
                options with { MaxDigits = 6 },
                [1],
                [.. Enumerable.Range(0, 3).Select(column => new ContentColumn<int>($"c{column}", _ => column == rounded ? 1.23456789 : 1))]))
            {
                CanDropColumns = true,
            }),
            TableWriter = (table, output) => output.Write(TextContentWriter.Render(table, new() { MaxColumns = 2 })),
        };

        await results.WriteAsync(1, OutputFormat.Text, _output, TestContext.Current.CancellationToken);

        Assert.Contains("1 of 3 columns is not shown.", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal(hasNote, _output.ToString().Contains("Some numbers are rounded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_tool_can_write_each_text_table_with_Spectre_Console()
    {
        var results = new ResultWriter<string>
        {
            Content = (value, _) =>
            {
                var table = new TableBlock([new("Place")], [[value]]);
                return RichContent.Create(new ParagraphBlock("Before"), table, new RawBlock("text/html", "<hr>", RichContent.Create(table)), new ParagraphBlock("After"));
            },
            TableWriter = DrawTable,
        };
        Assert.Equal(0, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Text), "list", "[red]a\nb"));
        var text = _output.ToString().ReplaceLineEndings("\n");
        Assert.StartsWith("Before\n\n", text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split(@"[red]a\nb", StringSplitOptions.None).Length);
        Assert.EndsWith("\n\nAfter\n", text, StringComparison.Ordinal);
        _ = _output.GetStringBuilder().Clear();
        Assert.Equal(0, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Text), "list -o markdown", "Rome"));
        Assert.Contains("| Rome |", _output.ToString(), StringComparison.Ordinal);
        _ = _output.GetStringBuilder().Clear();
        Assert.Equal(0, await RunAsync(results, writer => writer.CreateOption(OutputFormat.Text), "list -o html", "Rome"));
        Assert.Contains("<td>Rome</td>", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("<hr>", _output.ToString(), StringComparison.Ordinal);
    }

    // Recursion this deep ends the process, and with it the test run.
    [Fact]
    public async Task Deeply_nested_alternatives_keep_their_order_and_the_layout_of_their_tables()
    {
        const int Depth = 100_000;
        var table = new TableBlock([new("Place"), new("Country")], [["Rome", "Italy"]]) { Title = "The largest cities" };
        var content = RichContent.Create(
            new ParagraphBlock("first"), new RawBlock("text/html", "<hr>", RichContent.Create(table)), new ParagraphBlock("last"));
        for (var depth = 0; depth < Depth; depth++)
        {
            content = RichContent.Create(new RawBlock("application/xml", "<other/>", content));
        }

        content = RichContent.Create(new ParagraphBlock("before"), content.Blocks[0], new ParagraphBlock("after"));
        var plain = new ResultWriter<RichContent> { Content = (value, _) => value };
        var narrow = new ResultWriter<RichContent> { Content = plain.Content, TableWidth = 14 };
        var own = new ResultWriter<RichContent> { Content = plain.Content, TableWriter = (rows, output) => output.WriteLine($"{rows.Rows.Length} row") };

        Assert.Equal("before\n\nfirst\n\nThe largest cities\n\nPlace  Country\n-----  -------\nRome   Italy\n\nlast\n\nafter\n", await WriteAsync(plain));
        Assert.Equal("before\n\nfirst\n\n1 row\n\nlast\n\nafter\n", await WriteAsync(own));
        Assert.Equal("before\n\nfirst\n\nThe largest\ncities\n\nPlace  Country\n-----  -------\nRome   Italy\n\nlast\n\nafter\n", await WriteAsync(narrow));

        async Task<string> WriteAsync(ResultWriter<RichContent> results)
        {
            await using var output = new StringWriter { NewLine = "\n" };
            await results.WriteAsync(content, OutputFormat.Text, output, TestContext.Current.CancellationToken);
            return output.ToString();
        }
    }

    [Fact]
    public async Task A_cancellation_before_a_nested_block_stops_the_writer_there()
    {
        using var cancellation = new CancellationTokenSource();
        var tables = 0;
        var nested = RichContent.Create(new RawBlock("text/html", "<hr>", RichContent.Create(new TableBlock([new("n")], [["1"]]), new TableBlock([new("n")], [["2"]]))));
        var results = new ResultWriter<RichContent>
        {
            Content = (value, _) => value,
            TableWriter = (_, _) =>
            {
                tables++;
                cancellation.Cancel();
            },
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => results.WriteAsync(nested, OutputFormat.Text, _output, cancellation.Token));

        Assert.Equal(1, tables);
        Assert.Empty(_output.ToString());
    }

    private static void DrawTable(TableBlock table, TextWriter output)
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(output),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
        });

        // The default width comes from the terminal. With TERM=linux and no terminal it is -1, and the table is only "…".
        console.Profile.Width = 80;
        var view = new Table();
        foreach (var column in table.Columns)
        {
            view.AddColumn(new TableColumn(new Spectre.Console.Text(column.Text.ToString())));
        }

        foreach (var row in table.Rows)
        {
            view.AddRow(row.Select(cell => new Spectre.Console.Text(cell.ToString())));
        }

        console.Write(view);
    }
    [Fact]
    public async Task A_format_that_is_not_set_cannot_be_the_default_or_be_written()
    {
        var results = new ResultWriter<Place[]> { Json = PlaceJson.Default.PlaceArray };

        Assert.Equal("defaultFormat", Assert.Throws<ArgumentException>(() => results.CreateOption(OutputFormat.Text)).ParamName);
        var problem = await Assert.ThrowsAsync<ArgumentException>(() => results.WriteAsync([], OutputFormat.Html, _output, TestContext.Current.CancellationToken));
        Assert.StartsWith("This result cannot be written as html.", problem.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResultWriter<int> { TableWidth = 0 });
    }

    [Theory]
    [InlineData(true, false, "text", "markdown", "html")]
    [InlineData(false, true, "json")]
    [InlineData(true, true, "text", "markdown", "html", "json")]
    [InlineData(false, false)]
    public async Task The_supported_formats_are_those_of_the_option_help_completion_and_writes(bool content, bool json, params string[] expected)
    {
        var results = new ResultWriter<Place[]>
        {
            Content = content ? EveryFormat.Content : null,
            Json = json ? PlaceJson.Default.PlaceArray : null,
        };

        Assert.Equal(expected, results.SupportedFormats.Select(format => format.ToString()));

        var sorted = expected.Order(StringComparer.Ordinal).ToArray();
        foreach (var format in (OutputFormat[])[OutputFormat.Text, OutputFormat.Markdown, OutputFormat.Html, OutputFormat.Json])
        {
            using var output = new StringWriter();
            Assert.Equal(expected.Contains(format.ToString()), results.Supports(format));
            if (!results.Supports(format))
            {
                Assert.Throws<ArgumentException>("defaultFormat", () => results.CreateOption(format));
                await Assert.ThrowsAsync<ArgumentException>("format", () => results.WriteAsync(s_places, format, output, TestContext.Current.CancellationToken));
                Assert.Empty(output.ToString());
                continue;
            }

            await results.WriteAsync(s_places, format, output, TestContext.Current.CancellationToken);
            Assert.NotEmpty(output.ToString());
            var option = results.CreateOption(format);
            var root = new RootCommand { option };
            Assert.Equal(sorted, root.Parse("--output ").GetCompletions().Select(completion => completion.Label));
            Assert.All(results.SupportedFormats, other => Assert.Same(other, root.Parse(["-o", other.ToString()]).GetRequiredValue(option)));
            Assert.Equal(0, await new CommandLineRunner(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 }
                .RunAsync(["--help"], output, _error, TestContext.Current.CancellationToken));
            Assert.Contains($"--output <{string.Join('|', sorted)}>", output.ToString(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_caller_cannot_change_the_supported_formats(bool content, bool json)
    {
        var results = new ResultWriter<Place[]>
        {
            Content = content ? EveryFormat.Content : null,
            Json = json ? PlaceJson.Default.PlaceArray : null,
        };

        // Writers share the lists, so a cast must not give a way in.
        var formats = Assert.IsType<IList<OutputFormat>>(results.SupportedFormats, exactMatch: false);

        Assert.True(formats.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => formats.Add(OutputFormat.Text));
        Assert.Throws<NotSupportedException>(formats.Clear);
        Assert.False(results.SupportedFormats is OutputFormat[] { Length: > 0 });
        Assert.Throws<ArgumentNullException>("format", () => results.Supports(null!));
    }

    [Fact]
    public void Parsing_a_name_gives_the_existing_format()
    {
        Assert.Same(OutputFormat.Text, Parse("text"));
        Assert.Same(OutputFormat.Markdown, Parse("markdown"));
        Assert.Same(OutputFormat.Html, Parse("html"));
        Assert.Same(OutputFormat.Json, Parse("json"));

        static OutputFormat? Parse(string name) => OutputFormat.TryParse(name, out var format) ? format : null;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("csv")]
    [InlineData("JSON")]
    [InlineData("Text")]
    [InlineData(" json")]
    [InlineData("json ")]
    [InlineData("3")]
    public void Parsing_refuses_a_name_that_the_option_refuses(string? name)
    {
        Assert.False(OutputFormat.TryParse(name, out var format));
        Assert.Null(format);
        if (name is not null)
        {
            var root = new RootCommand { EveryFormat.CreateOption(OutputFormat.Text) };
            Assert.StartsWith($"Argument '{name}' not recognized.", Assert.Single(root.Parse(["--output", name]).Errors).Message, StringComparison.Ordinal);
        }
    }

    // The package's README has this command.
    [Theory]
    [InlineData(null, 0, "text")]
    [InlineData("markdown", 0, "markdown")]
    [InlineData("markdown", 0, "html", "-o", "html")]
    [InlineData("markdown", 0, "text", "-o", "text")] // The default, but the user gave it.
    [InlineData("markdown", 0, "json", "--json")]
    [InlineData("markdown", 0, "json", "--json", "-o", "json")]
    [InlineData("markdown", 0, "html", "--json", "false", "-o", "html")]
    [InlineData("csv", 0, "json", "--json")]
    [InlineData("csv", 65, "COUNTER_FORMAT has an unsupported value. Choose one of: text, markdown, html, json.")]
    [InlineData("JSON", 65, "COUNTER_FORMAT has an unsupported value. Choose one of: text, markdown, html, json.")]
    [InlineData("csv\nDone.", 65, "COUNTER_FORMAT has an unsupported value. Choose one of: text, markdown, html, json.")]
    [InlineData("", 65, "COUNTER_FORMAT has an unsupported value. Choose one of: text, markdown, html, json.")]
    [InlineData(null, 64, "--json conflicts with --output html.", "--json", "-o", "html")]
    [InlineData(null, 64, "Required argument missing for option: '--output'.", "--json", "--output")]
    [InlineData(null, 64, "Option '-o' expects a single argument but 2 were provided.", "--json", "-o", "json", "-o", "html")]
    [InlineData(null, 64, "Option '--json' expects a single argument but 2 were provided.", "--json", "true", "--json", "false", "-o", "html")]
    [InlineData(null, 64, "Argument 'csv' not recognized. Must be one of: 'text' 'markdown' 'html' 'json'", "--json", "-o", "csv")]
    public async Task A_command_can_combine_the_option_with_a_setting_and_a_second_flag(
        string? setting, int exitCode, string expected, params string[] args)
    {
        var results = EveryFormat;
        var format = results.CreateOption(OutputFormat.Text);
        var json = new Option<bool>("--json");
        var root = new RootCommand { format, json };
        root.Validators.Add(result =>
        {
            if (result.GetResult(format) is { Implicit: false, Tokens: [var value] }
                && OutputFormat.TryParse(value.Value, out var given) && results.Supports(given) && given != OutputFormat.Json
                && result.GetResult(json) is { Tokens.Count: <= 1 } flag && flag.GetValueOrDefault<bool>())
            {
                result.AddError($"--json conflicts with --output {given}.");
            }
        });
        root.SetAction(parsed => parsed.InvocationConfiguration.Output.Write(Choose(parsed, setting)));
        var tool = new CommandLineRunner(root)
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 65,
            CancellationExitCode = 75,
            IsExpected = exception => exception is FormatException,
        };

        Assert.Equal(exitCode, await tool.RunAsync(args, _output, _error, TestContext.Current.CancellationToken));

        Assert.Equal(exitCode == 0 ? (expected, "") : ("", expected), (_output.ToString(), OneLine(_error)));
        if (exitCode == 65)
        {
            // The runner keeps the line breaks of a message, so one from the setting would look like a second error.
            Assert.DoesNotContain('\n', _error.ToString().TrimEnd());
        }

        OutputFormat Choose(ParseResult parsed, string? configured)
        {
            if (parsed.GetValue(json))
            {
                return OutputFormat.Json;
            }

            if (configured is null || parsed.GetResult(format) is { Implicit: false })
            {
                return parsed.GetRequiredValue(format);
            }

            return OutputFormat.TryParse(configured, out var chosen) && results.Supports(chosen)
                ? chosen
                : throw new FormatException($"COUNTER_FORMAT has an unsupported value. Choose one of: {string.Join(", ", results.SupportedFormats)}.");
        }
    }

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
    }

    /// <summary>What a reader sees of a result in an output with this code page.</summary>
    private static async Task<string> EncodeAsync<T>(ResultWriter<T> results, T result, OutputFormat format, int codePage, bool isStrict = false)
    {
        var encoding = (isStrict ? CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            : CodePagesEncodingProvider.Instance.GetEncoding(codePage)) ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var bytes = new MemoryStream();
        await using (var output = new StreamWriter(bytes, encoding) { NewLine = "\n" })
        {
            await results.WriteAsync(result, format, output, TestContext.Current.CancellationToken);
        }

        return encoding.GetString(bytes.ToArray());
    }

    private Task<int> RunAsync(RootCommand root, params string[] args) =>
        new CommandLineRunner(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 }
            .RunAsync(args, _output, _error, TestContext.Current.CancellationToken);

    private Task<int> RunAsync(ResultWriter<Place[]> results, Func<ResultWriter<Place[]>, Option<OutputFormat>> option, string arguments) =>
        RunAsync(results, option, arguments, s_places);

    private Task<int> RunAsync<T>(ResultWriter<T> results, Func<ResultWriter<T>, Option<OutputFormat>> option, string arguments, T result)
    {
        var format = option(results);
        var list = new Command("list") { format };
        list.SetAction((parsed, cancellationToken) =>
            results.WriteAsync(result, parsed.GetRequiredValue(format), parsed.InvocationConfiguration.Output, cancellationToken));
        return new CommandLineRunner(new RootCommand { list }) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 }
            .RunAsync(arguments.Split(' '), _output, _error, TestContext.Current.CancellationToken);
    }
}

internal sealed record Place(string Name, double Distance, DateTimeOffset? Seen);

internal sealed record Broken(bool IsBroken)
{
    public string Name => IsBroken ? throw new InvalidOperationException("The name is broken.") : "whole";
}

internal sealed record Report(IReadOnlyList<string> AllPlaces, int Schema);

[JsonSerializable(typeof(Place[]))]
[JsonSerializable(typeof(Broken[]))]
internal sealed partial class PlaceJson : JsonSerializerContext;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true, NewLine = "\n")]
[JsonSerializable(typeof(Report))]
internal sealed partial class ReportJsonBase : JsonSerializerContext;

internal static class ReportJson
{
    public static ReportJsonBase Default { get; } = new(new JsonSerializerOptions(ReportJsonBase.Default.Options)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
