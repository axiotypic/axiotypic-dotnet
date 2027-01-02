// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# examples of content/Guide.md, in its order. The C# tests of the guide fail if an example there is not here, word
/// for word. GuideTests.fs compares what each one writes with the guide.
module Axiotypic.Content.FSharp.Tests.GuideExamples

open System
open System.Globalization
open System.IO
open System.Net
open System.Threading
open System.Threading.Tasks
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Drawing.Raster
open Axiotypic.Plot
open Axiotypic.Statistics

/// Takes the place of the console, so that no test depends on the one that runs it.
type GuideConsole = { Out: TextWriter }

// A later example of the guide can use the frame, the figure or the rows of an earlier one, so those are here too.
let trial =
    DataFrame.Create(
        Series.Create([| 5; 10; 20 |], name = "Dose"),
        Series.Create([| 9.5; 23.7; 41.25 |], name = "Response")
    )

let printAFrame (Console: GuideConsole) =
    let trial =
        DataFrame.Create(
            Series.Create([| 5; 10; 20 |], name = "Dose"),
            Series.Create([| 9.5; 23.7; 41.25 |], name = "Response")
        )

    do
        use page = new ConsoleContentWriter(Console.Out)
        page.Write trial

let writeAReport (Console: GuideConsole) =
    let responses = [ 9.5; 23.7; 41.25 ]
    let mean = List.average responses
    let strong = RichText.Strong "mean"

    do
        use page = new MarkdownContentWriter(Console.Out)
        page.WriteHeading(1, "Dose study")
        page.WriteLineFormat $"The {strong} of {responses.Length} responses is {mean:F1}."
        page.WriteLine "Each dose is in milligrams."
        page.Write trial

let renderText (Console: GuideConsole) =
    let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE")
    let dose = RichText.Strong "dose"
    let protocol = RichText.Link("protocol", Uri "https://example.com/protocol")
    let mean = 1.4567

    let html =
        HtmlContentWriter.Render(options.Format $"The {dose} in the {protocol} is {mean:F2} mg for ages < 65.", options)
    Console.Out.Write html

let writeAHeading (options: ContentOptions) (dose: RichText) (mean: float) (Console: GuideConsole) =
    do
        use page = new MarkdownContentWriter(Console.Out, options)
        page.WriteHeadingFormat(1, $"The {dose} is {mean:F2} mg")

let saveAPage () =
    HtmlContentWriter.Save(
        "report.html",
        HtmlPage "Dose study",
        fun page ->
            page.WriteHeading(1, "Dose study")
            page.Write trial
    )

let figure =
    ImageBlock(
        "The response rises with the dose.",
        ImageSource.Svg(fun image -> image.Write "<svg/>"B),
        Title = "Response by dose"
    )

let saveImages () =
    let drawResponse (image: Stream) =
        image.Write
            """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 50"><path d="M5 45 95 5" stroke="black"/></svg>"""B

    let figure =
        ImageBlock("The response rises with the dose.", ImageSource.Svg drawResponse, Title = "Response by dose")

    MarkdownContentWriter.Save(
        "docs/report.md",
        (fun page ->
            page.WriteHeading(1, "Dose study")
            page.Write figure),
        ImageFolder("docs/images", "images")
    )

let saveARun (figure: ImageBlock) =
    let run = Guid.NewGuid().ToString "N"
    MarkdownContentWriter.Save(
        "docs/report.md",
        (fun page -> page.Write figure),
        ImageFolder($"docs/images/{run}", $"images/{run}")
    )

let saveWhenReady (loading: Task<DataFrame>) =
    task {
        let! trial = loading
        HtmlContentWriter.Save("report.html", HtmlPage "Dose study", (fun page -> page.Write trial))
    }

let saveSites (load: string -> CancellationToken -> Task<DataFrame>) (cancellationToken: CancellationToken) =
    let write (page: ContentWriter) (token: CancellationToken) =
        task {
            for site in [ "North"; "South" ] do
                page.WriteHeading(1, site)
                let! results = load site token
                page.Write results
        }

    task {
        do!
            TextContentWriter.SaveAsync(
                "sites.txt",
                (fun page token -> write page token),
                cancellationToken = cancellationToken
            )

        do!
            MarkdownContentWriter.SaveAsync(
                "sites.md",
                (fun page token -> write page token),
                cancellationToken = cancellationToken
            )

        do!
            HtmlContentWriter.SaveAsync(
                "sites.html",
                HtmlPage "Sites",
                (fun page token -> write page token),
                cancellationToken = cancellationToken
            )
    }

let savePhoto (download: CancellationToken -> Task<byte array>) (cancellationToken: CancellationToken) =
    MarkdownContentWriter.SaveWithImagesAsync(
        "docs/photo.md",
        (fun page token ->
            task {
                let! bytes = download token
                let png = ImageSource.Png(fun image -> image.Write bytes)
                page.Write(ImageBlock("The North site.", png, Title = "North"))
            }),
        ImageFolder("docs/photos", "photos"),
        cancellationToken = cancellationToken
    )

let writeACallout (Console: GuideConsole) =
    do
        use page = new MarkdownContentWriter(Console.Out, Callouts = CalloutForm.Quarto)
        page.WriteBlock(CalloutBlock(CalloutKind.Warning, "The sample is small."))

let savePngImages () =
    let options =
        ContentOptions(
            Formatters =
                ContentFormatters.Empty.With<Figure>(fun figure inner ->
                    let image = figure.ToContent(inner).Blocks[0] :?> ImageBlock
                    let png =
                        ImageSource.Png(fun stream -> PngWriter.Write(figure.Layout().Picture, stream, scale = 2.0))
                    RichContent.Create(ImageBlock(image.Description, png, Title = image.Title, Data = image.Data)))
        )

    let panel = Plots.Points([| 5; 10; 20 |], [| 9.5; 23.7; 41.25 |])
    let chart = Figure.Single(panel).WithTitle("Response by dose").WithDescription "The response rises with the dose."

    MarkdownContentWriter.Save(
        "report.qmd",
        (fun page ->
            page.Write chart
            page.WriteBlock(CalloutBlock(CalloutKind.Note, "Each dose is in milligrams."))),
        ImageFolder("images", "images"),
        options,
        CalloutForm.Quarto
    )

let showAFigure (Console: GuideConsole) =
    do
        use page = new ConsoleContentWriter(Console.Out, Files = SavedFiles.Always, FileDirectory = "figures")
        page.Write figure

let saveNoFigure (Console: GuideConsole) =
    do
        use page = new ConsoleContentWriter(Console.Out, Files = SavedFiles.Never)
        page.Write figure

let showAReport (Console: GuideConsole) =
    do
        use live = new ConsoleContentWriter(Console.Out)
        let report = ContentReport("Dose study", live)
        let findings = report.AddSection "Findings"
        let checks = report.AddSection "Checks"

        checks.WriteLineFormat $"All {trial.RowCount} rows have a response."
        findings.WriteLine "The response rises with the dose."
        findings.Write figure
        checks.WriteBlock(CalloutBlock(CalloutKind.Warning, "The sample is small."))

        HtmlContentWriter.Save("report.html", HtmlPage "Dose study", (fun page -> page.Write report))

let showAParagraph () =
    do
        use output = new StreamWriter("progress.md")
        use page = new MarkdownContentWriter(output)

        page.WriteLine "The data has 3 rows."
        page.Write "The fit starts now."
        page.EndParagraph()
        output.Flush()

        // The fit runs here, and a reader of the file can already see the first paragraph.

        page.Write "The fit is complete."

let saveReport (report: ContentReport) =
    let images =
        MarkdownContentWriter.SaveWithImages(
            "docs/report.md",
            (fun page -> page.Write report),
            ImageFolder("docs/images", "images")
        )

    if Directory.Exists "docs/images" then
        for old in Directory.GetFiles "docs/images" |> Seq.except images do
            File.Delete old

type DoseSummary(drug: string, mean: float, lower: float, upper: float) =
    interface IContentSource with
        member _.ToContent options =
            RichContent.Create(
                HeadingBlock(1, drug),
                ParagraphBlock(options.Format $"Mean {mean:F2}, 90%% interval {lower:F2} to {upper:F2}.")
            )

let describeAType (Console: GuideConsole) =
    do
        use page = new ConsoleContentWriter(Console.Out)
        page.WriteHeading(1, "Results")
        page.Write(DoseSummary("Aspirin", 12.345, 10, 14.5))

let sites = [ {| Name = "North"; Patients = 12; Mean = 24.816667 |}; {| Name = "South"; Patients = 9; Mean = 19.5 |} ]

let writeATable (Console: GuideConsole) =
    let sites =
        [ {| Name = "North"; Patients = 12; Mean = 24.816667 |}; {| Name = "South"; Patients = 9; Mean = 19.5 |} ]

    do
        use page = new ConsoleContentWriter(Console.Out)

        page.WriteTable(
            sites,
            ContentColumn("Site", _.Name),
            ContentColumn("Patients", _.Patients),
            ContentColumn("Mean", _.Mean)
        )

let titleATable (Console: GuideConsole) =
    do
        use page = new ConsoleContentWriter(Console.Out)
        let table = TableBlock.Create(page.Options, sites, ContentColumn("Site", _.Name), ContentColumn("Mean", _.Mean))
        page.WriteBlock(TableBlock(table, Title = "Response by site"))

let writeModel (page: ContentWriter) predictor (slope: float) =
    let name = Equation.Text predictor
    let symbol = RichText.Equation @"\beta_1"
    page.WriteLine "The model of a test score is:"
    page.WriteBlock(EquationBlock $$"""\text{score}_i = \beta_0 + \beta_1 {{name}}_i + \varepsilon_i""")
    page.WriteLineFormat $"The slope {symbol} is {slope:F1} points for each hour."

let writeAnEquation (Console: GuideConsole) =
    do
        use page = new MarkdownContentWriter(Console.Out)
        writeModel page "hours_slept" 2.4

let formatAType (Console: GuideConsole) =
    let formatters =
        ContentFormatters.Empty.With<TimeSpan>(fun time inner ->
            RichContent.Create(ParagraphBlock(inner.Format $"{time.TotalMinutes:F1} min")))

    do
        use page = new ConsoleContentWriter(Console.Out, ContentOptions(Formatters = formatters))
        page.WriteLineFormat $"The longest visit took {TimeSpan.FromSeconds 750L}."

let addToAType (Console: GuideConsole) =
    let formatters =
        ContentFormatters.Empty.With<DataFrame>(fun frame inner ->
            inner.GetContent(frame).Add(ParagraphBlock "Source: the 2026 trial."))

    do
        use page = new ConsoleContentWriter(Console.Out, ContentOptions(Formatters = formatters))
        page.Write trial

let combineAFormatterAndACulture (Console: GuideConsole) =
    let german =
        ContentOptions(
            FormatProvider = CultureInfo.GetCultureInfo "de-DE",
            Formatters =
                ContentFormatters.Empty.With<float>(fun number inner ->
                    if Double.IsNaN number then
                        RichContent.Create(ParagraphBlock "not measured")
                    else
                        inner.GetContent number)
        )

    do
        use page = new ConsoleContentWriter(Console.Out, german)
        page.WriteLineFormat $"Without a format: {1234.5} and {Double.NaN}."
        page.WriteLineFormat $"With a format: {1234.5:N2} and {Double.NaN:N2}."

type PValues(culture: CultureInfo) =
    interface IFormatProvider with
        member this.GetFormat formatType =
            if formatType = typeof<ICustomFormatter> then box this else culture.GetFormat formatType

    interface ICustomFormatter with
        member _.Format(format, arg, _) =
            match format, arg with
            | "p", (:? float as p) -> if p < 0.001 then "< 0.001" else p.ToString("F3", culture)
            | _ -> Unchecked.defaultof<string>

let addAFormat (Console: GuideConsole) =
    do
        let options = ContentOptions(FormatProvider = PValues CultureInfo.InvariantCulture)
        use page = new ConsoleContentWriter(Console.Out, options)
        page.WriteLineFormat $"Dose: p {0.00002:p}. Age: p {0.0421:p}. Mean: {24.8167:F1}."

let display (result: obj) = HtmlContentWriter.Render(result, ContentOptions(MaxRows = 2))

let describeAgain (Console: GuideConsole) =
    let german = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE", MaxRows = 2)
    let american = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "en-US")
    let content = german.GetContent trial

    do
        use page = new TextContentWriter(Console.Out, american)
        page.WriteLine "From the content:"
        page.Write content
        page.WriteLine "From the data frame:"
        page.Write trial

let keepStyles (Console: GuideConsole) =
    do
        use page = new MarkdownContentWriter(Console.Out)
        let all = RichText.Strong "all"
        let protocol = RichText.Link("the protocol", Uri "https://example.org/protocol")
        let advice = page.Options.Format $"Read {all} of {protocol}."
        page.WriteLine advice
        page.WriteLine(advice.ToString())

let writeMarkup (Console: GuideConsole) =
    let name = "Smith & Sons"
    let markup = $"<p><mark>{WebUtility.HtmlEncode name}</mark></p>"

    do
        use page = new HtmlContentWriter(Console.Out)
        page.WriteBlock(RawBlock("text/html", markup, RichContent.Create(ParagraphBlock name)))

/// The example in the README of the package.
let writeTheReadme (Console: GuideConsole) =
    do
        use page = new MarkdownContentWriter(Console.Out)
        page.WriteHeading(1, "Dose study")
        page.WriteLineFormat $"The mean response is {24.8167:F1}."
        page.WriteBlock(ListBlock(ListKind.Bulleted, "North: 12 patients", "South: 9 patients"))
