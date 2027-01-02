// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Processes;

namespace Axiotypic.Guides;

/// <summary>
/// Checks <c>content/Guide.md</c> and the README of the package. The compiler checks each C# and F# example, because it is also in
/// <c>GuideExamples.cs</c> or <c>GuideExamples.fs</c>. The F# tests of the family compare the output of the F# examples.
/// </summary>
public sealed class GuideTests
{
    // The other blocks of the guide hold code or commands.
    private static readonly string[] s_outputFences = ["text", "markdown", "html"];

    [Theory]
    [InlineData("Guide.md", "csharp", "GuideExamples.cs")]
    [InlineData("Guide.md", "fsharp", "GuideExamples.fs")]
    [InlineData("README.md", "csharp", "GuideExamples.cs")]
    [InlineData("README.md", "fsharp", "GuideExamples.fs")]
    public void EveryExampleIsInTheSourceThatTheCompilerChecks(string page, string language, string file)
    {
        var source = GuidePage.ReadLines(file);
        var examples = GuidePage.Read(page).Where(block => block.Fence == language && !IsForInteractive(block)).ToArray();

        Assert.NotEmpty(examples);
        Assert.All(examples, example => Assert.True(
            GuidePage.Holds(source, example.Lines), $"The example at line {example.Line} of {page} is not in {file}:\n{example.Text}"));
    }

    [Fact]
    public void BothLanguagesHaveEachExample()
    {
        string[] fences = [.. GuidePage.Blocks.Where(block => !IsForInteractive(block)).Select(block => block.Fence).Where(fence => fence is "csharp" or "fsharp")];

        Assert.All(fences.Chunk(2), pair => Assert.Equal(["csharp", "fsharp"], pair));
    }

    [Fact]
    public void ABlockThatDiffersFromTheSourceIsFound()
    {
        string[] source = ["using System;", "    {", "        a();", "", "        b();", "    }"];

        Assert.True(GuidePage.Holds(source, ["using System;", "", "a();", "", "b();"]));
        Assert.False(GuidePage.Holds(source, ["using System.IO;", "", "a();"]));
        Assert.False(GuidePage.Holds(source, ["a();", "b();"]));
        Assert.False(GuidePage.Holds(source, ["a();", "", "    b();"]));
        Assert.False(GuidePage.Holds(source, ["b", "}"]));
    }

    [Fact]
    public void TheGuideShowsWhatEachExampleWrites() => InNewDirectory(() =>
    {
        DataFrame trial = [Series.Create([5, 10, 20], name: "Dose"), Series.Create([9.5, 23.7, 41.25], name: "Response")];
        var figure = new ImageBlock("The response rises with the dose.", ImageSource.Svg(image => image.Write("<svg/>"u8))) { Title = "Response by dose" };
        _ = Directory.CreateDirectory("docs");
        var withImages = Saved("docs/report.md", GuideExamples.SaveImages);
        Assert.StartsWith("<svg ", File.ReadAllText("docs/images/response-by-dose.svg"), StringComparison.Ordinal);
        File.WriteAllText("docs/images/an-earlier-figure.svg", "<svg/>");
        ContentReport? report = null;

        string[] written =
        [
            Written(examples => examples.PrintAFrame()),
            Written(examples => examples.WriteAReport(trial)),
            Written(examples => examples.RenderText()),
            Written(WriteAGermanHeading),
            withImages,
            Written(examples => examples.WriteACallout()),
            Saved("report.qmd", GuideExamples.SavePngImages),
            Written(examples => examples.ShowAFigure(figure)).Replace(
                Path.GetFullPath("figures/response-by-dose.html"), "/home/ann/figures/response-by-dose.html", StringComparison.Ordinal),
            Written(examples => report = examples.ShowAReport(trial, figure)),
            Saved("progress.md", GuideExamples.ShowAParagraph),
            Saved("docs/report.md", () => GuideExamples.SaveAReport(report!)),
            Written(examples => examples.DescribeAType()),
            Written(examples => examples.WriteATable()),
            Written(examples => examples.TitleATable([("North", 12, 24.816667), ("South", 9, 19.5)])),
            Written(examples => examples.WriteAnEquation()),
            WrittenModel(output => new ConsoleContentWriter(output)),
            WrittenModel(output => new HtmlContentWriter(output)),
            Written(examples => examples.FormatAType()),
            Written(examples => examples.AddToAType(trial)),
            Written(examples => examples.CombineAFormatterAndACulture()),
            Written(examples => examples.AddAFormat()),
            WrittenTo(output => output.Write(GuideExamples.ReturnHtml(trial))),
            Written(examples => examples.DescribeAgain(trial)),
            Written(examples => examples.KeepStyles()),
            Written(examples => examples.WriteMarkup()),
        ];

        Assert.Equal(
            GuidePage.Blocks.Where(block => s_outputFences.Contains(block.Fence) && !IsForInteractive(block)).Select(block => block.Text),
            written);

        // A PNG file starts with 8 bytes that name the format. Its width is at byte 16. See https://www.w3.org/TR/png-3/.
        var png = File.ReadAllBytes("images/response-by-dose.png");
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        Assert.Equal(1280, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));

        Assert.Equal(["response-by-dose.svg"], Directory.GetFiles("docs/images").Select(Path.GetFileName));
        var page = File.ReadAllText("report.html");
        Assert.True(page.IndexOf("<h2>Findings</h2>", StringComparison.Ordinal) < page.IndexOf("<h2>Checks</h2>", StringComparison.Ordinal));
        Assert.DoesNotContain("(continued)", page, StringComparison.Ordinal);
        Assert.Equal("Response by dose\nThe response rises with the dose.\n", Written(examples => examples.SaveNoFigure(figure)));
    });

    /// <summary>Each row of the table has TeX in its second cell and the text of the same equations in its third.</summary>
    [Fact]
    public void TheGuideShowsTheTextOfEachEquation()
    {
        var rows = GuidePage.ReadLines("Guide.md").SkipWhile(line => line is not "| What | TeX | Text |").Skip(2).TakeWhile(line => line.StartsWith("| ", StringComparison.Ordinal))
            .Select(row => row.Split('|')[2..4].Select(cell => cell.Split('`').Where((_, index) => index % 2 is 1).ToArray()).ToArray()).ToArray();

        Assert.True(rows.Length > 5);
        Assert.All(rows, row => Assert.Equal(row[1], row[0].Select(tex => RichText.Equation(tex).ToString())));
    }

    /// <summary>The other tests run as a machine set to German would, which would hide a number that ignores the writer.</summary>
    [Fact]
    public void TheExamplesWithAGermanWriterGiveTheSameTextOnEveryMachine()
    {
        Assert.Equal(Written(examples => examples.RenderText()), WrittenTo(output => new GuideExamples(output).RenderText(), "en-US"));
        Assert.Equal(Written(WriteAGermanHeading), WrittenTo(output => WriteAGermanHeading(new GuideExamples(output)), "en-US"));
    }

    [Fact]
    public void EachRunHasImagesOfItsOwn() => InNewDirectory(() =>
    {
        _ = Directory.CreateDirectory("docs");
        var old = Save("old");
        var current = Save("new");

        Assert.Equal("old", File.ReadAllText(old));
        Assert.Equal("new", File.ReadAllText(current));

        // The path of the image that the document links to.
        static string Save(string content)
        {
            GuideExamples.SaveARun(new ImageBlock("a", ImageSource.Svg(image => image.Write(Encoding.UTF8.GetBytes(content)))));
            var document = File.ReadAllText("docs/report.md");
            Assert.StartsWith("![a](images/", document, StringComparison.Ordinal);
            return Path.Combine("docs", document["![a](".Length..document.IndexOf(')', StringComparison.Ordinal)]);
        }
    });

    [Fact]
    public Task AnExampleThatWaitsSavesNothingBeforeItsDataIsThere() => InNewDirectoryAsync(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        DataFrame trial = [Series.Create([5, 10], name: "Dose")];
        var loading = new TaskCompletionSource<DataFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

        var page = GuideExamples.SaveAfterAWait(loading.Task);
        var sites = GuideExamples.SaveWhileWaiting((site, _) => site is "South" ? loading.Task : Task.FromResult(trial), token);
        Assert.False(File.Exists("report.html"));
        Assert.False(File.Exists("sites.txt"));

        loading.SetResult(trial);
        await Task.WhenAll(page, sites).WaitAsync(TimeSpan.FromSeconds(30), token).ConfigureAwait(false);
        var (text, markdown, html) = (TextContentWriter.Render(trial), MarkdownContentWriter.Render(trial), HtmlContentWriter.Render(trial));
        Assert.EndsWith($"<body>\n{html}</body>\n</html>\n", Text("report.html"), StringComparison.Ordinal);
        Assert.Equal($"North\n=====\n\n{text}\nSouth\n=====\n\n{text}", Text("sites.txt"));
        Assert.Equal($"# North\n\n{markdown}\n# South\n\n{markdown}", Text("sites.md"));
        Assert.EndsWith($"<body>\n<h1>North</h1>\n{html}<h1>South</h1>\n{html}</body>\n</html>\n", Text("sites.html"), StringComparison.Ordinal);

        _ = Directory.CreateDirectory("docs");
        var images = await GuideExamples.SaveAnAwaitedImage(_ => Task.FromResult(new byte[] { 1, 2 }), token).ConfigureAwait(false);
        Assert.Equal([Path.Combine("docs/photos", "north.png")], images);
        Assert.Equal("**North**\n\n![The North site.](photos/north.png)\n", Text("docs/photo.md"));
        Assert.Equal("\u0001\u0002", Text(images[0]));
    });

    [Fact]
    public void TheReadmeShowsWhatItsExampleWrites() =>
        Assert.Equal(
            Assert.Single(GuidePage.Read("README.md"), block => block.Fence is "markdown").Text,
            Written(examples => examples.WriteTheReadme()));

    /// <summary>No other handle can be open, or this way to open the file fails.</summary>
    [Fact]
    public void TheSavedPageIsCompleteAndAnotherProgramCanOpenIt() => InNewDirectory(() =>
    {
        GuideExamples.SaveAPage([Series.Create([5, 10], name: "Dose")]);

        using var file = new FileStream("report.html", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var reader = new StreamReader(file);
        var page = reader.ReadToEnd();
        Assert.StartsWith("<!DOCTYPE html>", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<h1>Dose study</h1>", page, StringComparison.Ordinal);
        Assert.EndsWith("</html>", page.TrimEnd(), StringComparison.Ordinal);
    });

    /// <summary>
    /// Types the F# Interactive examples of the guide into <c>dotnet fsi</c>. Only the lines that name packages differ, because a
    /// test cannot need the network.
    /// </summary>
    [Fact]
    [Trait("Tier", "Functional")]
    public async Task InteractiveShowsContentAndLeavesAListAlone()
    {
        string[] references =
        [
            "System.Numerics.Tensors", "Axiotypic.Core", "Axiotypic.Collections", "Axiotypic.Content", "Axiotypic.Numerics",
            "Axiotypic.DataFrames",
        ];
        var input = new StringBuilder().Append(CultureInfo.InvariantCulture, $"#I @\"{AppContext.BaseDirectory.TrimEnd('\\', '/')}\"\n");
        _ = input.AppendJoin("", references.Select(name => $"#r \"{name}.dll\"\n"));
        var examples = GuidePage.Blocks.Where(IsForInteractive).ToArray();
        _ = input.AppendJoin("", examples.Where(block => block.Fence is "fsharp").SelectMany(block => block.Lines)
            .Where(line => line is not ['#', ..]).Select(line => line + "\n"))
            .Append("#quit;;\n"); // Without this, the end of the input counts as an error.

        var result = await new ProcessRunner().RunAsync(
            new ProcessCommand("dotnet", ["fsi", "--nologo"]) { Input = input.ToString(), Timeout = TimeSpan.FromMinutes(5) },
            TestContext.Current.CancellationToken);

        // F# Interactive gives the reason in its output, which EnsureSuccess leaves out.
        Assert.True(result.ExitCode is 0, $"{result.StandardOutput}\n{result.StandardError}");
        var shown = string.Concat(result.StandardOutput.Split('\n').Select(line => line.TrimEnd() + "\n"));
        string[] expected = [.. examples.Where(block => block.Fence is "text").Select(block => block.Text)];
        Assert.Equal(2, expected.Length);
        Assert.Contains("[1; 2; 3]", expected[0], StringComparison.Ordinal);
        Assert.All(expected, text => Assert.Contains(text, shown.Replace("> ", "", StringComparison.Ordinal), StringComparison.Ordinal));
    }

    private static bool IsForInteractive(GuidePage.Block block) =>
        block.Has("fsi.") || block.Has(";;") || block.Has("val it");

    /// <summary>
    /// Types into <c>dotnet fsi</c> the strings that the guide says do not compile in F#. Only a compiler can show that, and a call
    /// that does compile comes last, so that an error about something else cannot pass the test.
    /// </summary>
    [Fact]
    [Trait("Tier", "Functional")]
    public async Task FSharpRefusesAStringWhereTheGuideSaysSo()
    {
        string[] refused =
        [
            "page.WriteHeadingFormat(1, made);;",
            "page.WriteHeadingFormat(1, $\"{dose} \" + $\"{1.5:F1}\");;",
            "page.WriteHeadingFormat(1, $\"{dose} {1.5:F1}\" + \" mg\");;",
            "page.WriteHeadingFormat(1, if known then $\"{dose} {1.5:F1}\" else \"none\");;",
            "page.WriteLineFormat(made);;",
            "page.Options.Format(made);;",
        ];
        string[] before =
        [
            $"#r @\"{Path.Combine(AppContext.BaseDirectory, "Axiotypic.Content.dll")}\";;",
            "open Axiotypic.Content;;",
            "let page = new MarkdownContentWriter(System.Console.Out);;",
            "let dose, known = RichText.Strong \"dose\", true;;",
            "let made = $\"{dose} {1.5:F1}\";;",
        ];
        string[] after = ["page.WriteHeadingFormat(1, if known then $\"{dose} {1.5:F1}\" else $\"none\");;", "#quit;;"];

        var result = await new ProcessRunner().RunAsync(
            new ProcessCommand("dotnet", ["fsi", "--nologo"])
            {
                Input = string.Concat(before.Concat(refused).Concat(after).Select(line => line + "\n")),
                Timeout = TimeSpan.FromMinutes(5),
            },
            TestContext.Current.CancellationToken);

        var errors = result.StandardError.Split('\n').Where(line => line.Contains("error FS", StringComparison.Ordinal)).ToArray();
        Assert.Equal(refused.Length, errors.Length);
        Assert.All(errors, error => Assert.Contains("FormattableString", error, StringComparison.Ordinal));
        Assert.Contains("# **dose** 1.5\n", result.StandardOutput.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    private static void WriteAGermanHeading(GuideExamples examples) =>
        examples.WriteAHeading(
            new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") }, RichText.Strong("dose"), 1.4567);

    private static string Written(Action<GuideExamples> example) => WrittenTo(output => example(new GuideExamples(output)));

    /// <summary>What the example with an equation writes in another format.</summary>
    private static string WrittenModel(Func<TextWriter, ContentWriter> start) => WrittenTo(output =>
    {
        using var page = start(output);
        GuideExamples.WriteModel(page, "hours_slept", 2.4);
    });

    /// <summary>What a program writes on a machine set to German, where a number has a comma, or to another culture.</summary>
    private static string WrittenTo(Action<TextWriter> write, string culture = "de-DE")
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
            write(output);
            return output.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static string Saved(string path, Action example)
    {
        example();
        return File.ReadAllText(path).ReplaceLineEndings("\n");
    }

    private static string Text(string path) => File.ReadAllText(path);

    private static void InNewDirectory(Action test) => InNewDirectoryAsync(() =>
    {
        test();
        return Task.CompletedTask;
    }).GetAwaiter().GetResult();

    /// <summary>Runs a test in an empty directory, because the examples use short paths. The tests of one class never overlap.</summary>
    private static async Task InNewDirectoryAsync(Func<Task> test)
    {
        var previous = Environment.CurrentDirectory;
        var directory = Directory.CreateTempSubdirectory("axiotypic-guide-");
        try
        {
            Environment.CurrentDirectory = directory.FullName;
            await test().ConfigureAwait(false);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            directory.Delete(recursive: true);
        }
    }
}
