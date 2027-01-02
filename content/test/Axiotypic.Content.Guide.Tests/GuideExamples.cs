// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot;

namespace Axiotypic.Guides;

/// <summary>
/// The C# examples of <c>content/Guide.md</c>, in its order. <see cref="GuideTests"/> fails if an example there is not here, word
/// for word, or if its output differs.
/// </summary>
/// <param name="output">Gets what an example writes to the console.</param>
internal sealed class GuideExamples(TextWriter output)
{
    // An example that writes to Console.Out writes here instead, so no test depends on the console that runs it.
    private GuideConsole Console { get; } = new(output);

    public void PrintAFrame()
    {
        DataFrame trial =
        [
            Series.Create([5, 10, 20], name: "Dose"),
            Series.Create([9.5, 23.7, 41.25], name: "Response"),
        ];

        using var page = new ConsoleContentWriter(Console.Out);
        page.Write(trial);
    }

    public void WriteAReport(DataFrame trial)
    {
        double[] responses = [9.5, 23.7, 41.25];

        using var page = new MarkdownContentWriter(Console.Out);
        page.WriteHeading(1, "Dose study");
        page.WriteLine($"The {RichText.Strong("mean")} of {responses.Length} responses is {responses.Average():F1}.");
        page.WriteLine("Each dose is in milligrams.");
        page.Write(trial);
    }

    public void RenderText()
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
        var dose = RichText.Strong("dose");
        var protocol = RichText.Link("protocol", new Uri("https://example.com/protocol"));
        var mean = 1.4567;

        var html = HtmlContentWriter.Render(
            options.Text($"The {dose} in the {protocol} is {mean:F2} mg for ages < 65."), options);
        Console.Out.Write(html);
    }

    public void WriteAHeading(ContentOptions options, RichText dose, double mean)
    {
        using var page = new MarkdownContentWriter(Console.Out, options);
        page.WriteHeading(1, $"The {dose} is {mean:F2} mg");
    }

    public static void SaveAPage(DataFrame trial)
    {
        HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page =>
        {
            page.WriteHeading(1, "Dose study");
            page.Write(trial);
        });
    }

    public static void SaveImages()
    {
        var figure = new ImageBlock("The response rises with the dose.", ImageSource.Svg(DrawResponse))
        {
            Title = "Response by dose",
        };

        MarkdownContentWriter.Save(
            "docs/report.md",
            page =>
            {
                page.WriteHeading(1, "Dose study");
                page.Write(figure);
            },
            new ImageFolder("docs/images", "images"));

        static void DrawResponse(Stream image) => image.Write(
            """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 50">
              <path d="M5 45 95 5" stroke="black"/>
            </svg>
            """u8);
    }

    public static void SaveARun(ImageBlock figure)
    {
        var run = $"{Guid.NewGuid():N}";
        MarkdownContentWriter.Save(
            "docs/report.md", page => page.Write(figure), new ImageFolder($"docs/images/{run}", $"images/{run}"));
    }

#pragma warning disable CA2007 // The examples are for a program, which seldom needs ConfigureAwait.
    public static Task SaveAfterAWait(Task<DataFrame> loading)
    {
        return SaveWhenReadyAsync(loading);

        static async Task SaveWhenReadyAsync(Task<DataFrame> loading)
        {
            var trial = await loading;
            HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page => page.Write(trial));
        }
    }

    public static Task SaveWhileWaiting(Func<string, CancellationToken, Task<DataFrame>> load, CancellationToken cancellationToken)
    {
        return SaveSitesAsync(load, cancellationToken);

        static async Task SaveSitesAsync(
            Func<string, CancellationToken, Task<DataFrame>> load, CancellationToken cancellationToken)
        {
            await TextContentWriter.SaveAsync("sites.txt", WriteAsync, cancellationToken: cancellationToken);
            await MarkdownContentWriter.SaveAsync("sites.md", WriteAsync, cancellationToken: cancellationToken);
            await HtmlContentWriter.SaveAsync(
                "sites.html", new HtmlPage("Sites"), WriteAsync, cancellationToken: cancellationToken);

            async Task WriteAsync(ContentWriter page, CancellationToken token)
            {
                foreach (var site in new[] { "North", "South" })
                {
                    page.WriteHeading(1, site);
                    page.Write(await load(site, token));
                }
            }
        }
    }

    public static Task<ImmutableArray<string>> SaveAnAwaitedImage(Func<CancellationToken, Task<byte[]>> download, CancellationToken cancellationToken)
    {
        return SavePhotoAsync(download, cancellationToken);

        static Task<ImmutableArray<string>> SavePhotoAsync(
            Func<CancellationToken, Task<byte[]>> download, CancellationToken cancellationToken) =>
            MarkdownContentWriter.SaveWithImagesAsync(
                "docs/photo.md",
                async (page, token) =>
                {
                    var bytes = await download(token);
                    var png = ImageSource.Png(image => image.Write(bytes));
                    page.Write(new ImageBlock("The North site.", png) { Title = "North" });
                },
                new ImageFolder("docs/photos", "photos"),
                cancellationToken: cancellationToken);
    }
#pragma warning restore CA2007

    public void WriteACallout()
    {
        using var page = new MarkdownContentWriter(Console.Out) { Callouts = CalloutForm.Quarto };
        page.WriteBlock(new CalloutBlock(CalloutKind.Warning, "The sample is small."));
    }

    public static void SavePngImages()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<Figure>((figure, inner) =>
            {
                var image = (ImageBlock)figure.ToContent(inner).Blocks[0];
                var png = ImageSource.Png(stream => PngWriter.Write(figure.Layout().Picture, stream, scale: 2));
                return RichContent.Create(new ImageBlock(image.Description, png) { Title = image.Title, Data = image.Data });
            }),
        };

        var panel = Plots.Points([5, 10, 20], [9.5, 23.7, 41.25]);
        var chart = Figure.Single(panel).WithTitle("Response by dose").WithDescription("The response rises with the dose.");

        MarkdownContentWriter.Save(
            "report.qmd",
            page =>
            {
                page.Write(chart);
                page.WriteBlock(new CalloutBlock(CalloutKind.Note, "Each dose is in milligrams."));
            },
            new ImageFolder("images", "images"),
            options,
            CalloutForm.Quarto);
    }

    public void ShowAFigure(ImageBlock figure)
    {
        using var page = new ConsoleContentWriter(Console.Out)
        {
            Files = SavedFiles.Always,
            FileDirectory = "figures",
        };
        page.Write(figure);
    }

    public void SaveNoFigure(ImageBlock figure)
    {
        using var page = new ConsoleContentWriter(Console.Out) { Files = SavedFiles.Never };
        page.Write(figure);
    }

    public ContentReport ShowAReport(DataFrame trial, ImageBlock figure)
    {
        using var live = new ConsoleContentWriter(Console.Out);
        var report = new ContentReport("Dose study", live);
        var findings = report.AddSection("Findings");
        var checks = report.AddSection("Checks");

        checks.WriteLine($"All {trial.RowCount} rows have a response.");
        findings.WriteLine("The response rises with the dose.");
        findings.Write(figure);
        checks.WriteBlock(new CalloutBlock(CalloutKind.Warning, "The sample is small."));

        HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page => page.Write(report));
        return report;
    }

    public static void ShowAParagraph()
    {
        using var output = new StreamWriter("progress.md");
        using var page = new MarkdownContentWriter(output);

        page.WriteLine("The data has 3 rows.");
        page.Write("The fit starts now.");
        page.EndParagraph();
        output.Flush();

        // The fit runs here, and a reader of the file can already see the first paragraph.

        page.Write("The fit is complete.");
    }

    public static void SaveAReport(ContentReport report)
    {
        SaveReport(report);

        static void SaveReport(ContentReport report)
        {
            var images = MarkdownContentWriter.SaveWithImages(
                "docs/report.md", page => page.Write(report), new ImageFolder("docs/images", "images"));

            if (Directory.Exists("docs/images"))
            {
                foreach (var old in Directory.GetFiles("docs/images").Except(images))
                {
                    File.Delete(old);
                }
            }
        }
    }

    public void DescribeAType()
    {
        using var page = new ConsoleContentWriter(Console.Out);
        page.WriteHeading(1, "Results");
        page.Write(new DoseSummary("Aspirin", 12.345, 10, 14.5));
    }

    public void WriteATable()
    {
        (string Name, int Patients, double Mean)[] sites = [("North", 12, 24.816667), ("South", 9, 19.5)];

        using var page = new ConsoleContentWriter(Console.Out);
        page.WriteTable(
            sites,
            new("Site", site => site.Name),
            new("Patients", site => site.Patients),
            new("Mean", site => site.Mean));
    }

    public void TitleATable((string Name, int Patients, double Mean)[] sites)
    {
        using var page = new ConsoleContentWriter(Console.Out);
        var table = TableBlock.Create(page.Options, sites, new("Site", site => site.Name), new("Mean", site => site.Mean));
        page.WriteBlock(new TableBlock(table) { Title = "Response by site" });
    }

    public static void WriteModel(ContentWriter page, string predictor, double slope)
    {
        var name = Equation.Text(predictor);
        page.WriteLine("The model of a test score is:");
        page.WriteBlock(new EquationBlock($$"""\text{score}_i = \beta_0 + \beta_1 {{name}}_i + \varepsilon_i"""));
        page.WriteLine($"The slope {RichText.Equation(@"\beta_1")} is {slope:F1} points for each hour.");
    }

    public void WriteAnEquation()
    {
        using var page = new MarkdownContentWriter(Console.Out);
        WriteModel(page, "hours_slept", 2.4);
    }

    public void FormatAType()
    {
        var formatters = ContentFormatters.Empty.With<TimeSpan>((time, inner) =>
            RichContent.Create(new ParagraphBlock(inner.Text($"{time.TotalMinutes:F1} min"))));

        using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { Formatters = formatters });
        page.WriteLine($"The longest visit took {TimeSpan.FromSeconds(750)}.");
    }

    public void AddToAType(DataFrame trial)
    {
        var formatters = ContentFormatters.Empty.With<DataFrame>((frame, inner) =>
            inner.GetContent(frame).Add(new ParagraphBlock("Source: the 2026 trial.")));

        using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { Formatters = formatters });
        page.Write(trial);
    }

    public void CombineAFormatterAndACulture()
    {
        var german = new ContentOptions
        {
            FormatProvider = CultureInfo.GetCultureInfo("de-DE"),
            Formatters = ContentFormatters.Empty.With<double>((number, inner) =>
                double.IsNaN(number) ? RichContent.Create(new ParagraphBlock("not measured")) : inner.GetContent(number)),
        };

        using var page = new ConsoleContentWriter(Console.Out, german);
        page.WriteLine($"Without a format: {1234.5} and {double.NaN}.");
        page.WriteLine($"With a format: {1234.5:N2} and {double.NaN:N2}.");
    }

    public void AddAFormat()
    {
        var options = new ContentOptions { FormatProvider = new PValues(CultureInfo.InvariantCulture) };
        using var page = new ConsoleContentWriter(Console.Out, options);
        page.WriteLine($"Dose: p {0.00002:p}. Age: p {0.0421:p}. Mean: {24.8167:F1}.");
    }

    public static string ReturnHtml(DataFrame trial)
    {
        return Display(trial);

        static string Display(object result) =>
            HtmlContentWriter.Render(result, new ContentOptions { MaxRows = 2 });
    }

    public void DescribeAgain(DataFrame trial)
    {
        var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE"), MaxRows = 2 };
        var american = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("en-US") };
        var content = german.GetContent(trial);

        using var page = new TextContentWriter(Console.Out, american);
        page.WriteLine("From the content:");
        page.Write(content);
        page.WriteLine("From the data frame:");
        page.Write(trial);
    }

    public void KeepStyles()
    {
        using var page = new MarkdownContentWriter(Console.Out);
        var protocol = RichText.Link("the protocol", new Uri("https://example.org/protocol"));
        RichText advice = $"Read {RichText.Strong("all")} of {protocol}.";
        page.WriteLine(advice);
        page.WriteLine(advice.ToString());
    }

    public void WriteMarkup()
    {
        var name = "Smith & Sons";
        var markup = $"<p><mark>{WebUtility.HtmlEncode(name)}</mark></p>";

        using var page = new HtmlContentWriter(Console.Out);
        page.WriteBlock(new RawBlock("text/html", markup, RichContent.Create(new ParagraphBlock(name))));
    }

    /// <summary>The example in the README of the package.</summary>
    public void WriteTheReadme()
    {
        using var page = new MarkdownContentWriter(Console.Out);
        page.WriteHeading(1, "Dose study");
        page.WriteLine($"The mean response is {24.8167:F1}.");
        page.WriteBlock(new ListBlock(ListKind.Bulleted, "North: 12 patients", "South: 9 patients"));
    }

    private sealed record GuideConsole(TextWriter Out);
}

internal sealed class DoseSummary(string drug, double mean, double lower, double upper) : IContentSource
{
    public RichContent ToContent(ContentOptions options) => RichContent.Create(
        new HeadingBlock(1, drug),
        new ParagraphBlock(options.Text($"Mean {mean:F2}, 90% interval {lower:F2} to {upper:F2}.")));
}

internal sealed class PValues(CultureInfo culture) : IFormatProvider, ICustomFormatter
{
    public object? GetFormat(Type? formatType) =>
        formatType == typeof(ICustomFormatter) ? this : culture.GetFormat(formatType);

    public string Format(string? format, object? arg, IFormatProvider? formatProvider) =>
        format is "p" && arg is double p ? (p < 0.001 ? "< 0.001" : p.ToString("F3", culture)) : null!;
}
