// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Compares what the F# examples write with content/Guide.md. The C# tests of the guide check that it holds these examples.
module Axiotypic.Content.FSharp.Tests.GuideTests

open System
open System.Globalization
open System.IO
open System.Threading
open System.Threading.Tasks
open Axiotypic.Content
open Axiotypic.Content.FSharp.Tests.GuideExamples
open Axiotypic.DataFrames
open Xunit

let private page name = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)).ReplaceLineEndings "\n"

let private guide = page "Guide.md"

/// The examples use short paths, so each test runs in an empty directory. The tests of one module never overlap.
let private inNewDirectory test =
    let previous = Environment.CurrentDirectory
    let directory = Directory.CreateTempSubdirectory "axiotypic-guide-"

    try
        Environment.CurrentDirectory <- directory.FullName
        test ()
    finally
        Environment.CurrentDirectory <- previous
        directory.Delete true

let private writtenIn (culture: string) example =
    let previous = CultureInfo.CurrentCulture
    CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo culture

    try
        use output = new StringWriter(NewLine = "\n")
        example { Out = output }
        output.ToString()
    finally
        CultureInfo.CurrentCulture <- previous

/// What an example writes on a machine set to German, where a number has a comma.
let private written example = writtenIn "de-DE" example

let private assertShown fence (output: string) = Assert.Contains($"```{fence}\n{output}```\n", guide)

[<Fact>]
let ``The guide shows what each F# example writes`` () =
    inNewDirectory (fun () ->
        for example in
            [
                printAFrame
                describeAType
                writeATable
                titleATable
                formatAType
                addToAType
                combineAFormatterAndACulture
                addAFormat
                describeAgain
            ] do
            assertShown "text" (written example)

        assertShown "markdown" (written writeAReport)
        assertShown "markdown" (written writeAnEquation)

        for fence, start in
            [
                "text", (fun output -> new ConsoleContentWriter(output) :> ContentWriter)
                "html", (fun output -> new HtmlContentWriter(output) :> ContentWriter)
            ] do
            let model (console: GuideConsole) =
                use page = start console.Out
                writeModel page "hours_slept" 2.4

            assertShown fence (written model)

        assertShown "markdown" (written writeACallout)
        assertShown "markdown" (written keepStyles)
        assertShown "html" (written writeMarkup)
        assertShown "html" (written (fun console -> console.Out.Write(display trial)))

        let path = Path.GetFullPath "figures/response-by-dose.html"
        assertShown "text" ((written showAFigure).Replace(path, "/home/ann/figures/response-by-dose.html"))
        Assert.True(File.Exists path)
        Assert.Equal("Response by dose\nThe response rises with the dose.\n", written saveNoFigure)

        Directory.CreateDirectory "docs" |> ignore
        saveImages ()
        assertShown "markdown" (File.ReadAllText("docs/report.md").ReplaceLineEndings "\n")
        Assert.StartsWith("<svg ", File.ReadAllText "docs/images/response-by-dose.svg")

        showAParagraph ()
        assertShown "markdown" (File.ReadAllText("progress.md").ReplaceLineEndings "\n")

        savePngImages ()
        assertShown "markdown" (File.ReadAllText("report.qmd").ReplaceLineEndings "\n")
        Assert.Equal<byte>(
            [| 0x89uy; 0x50uy; 0x4Euy; 0x47uy |],
            (File.ReadAllBytes "images/response-by-dose.png")[..3]
        ))

[<Theory>]
[<InlineData "de-DE">]
[<InlineData "en-US">]
let ``The F# examples with a German writer give the same text on every machine`` (machine: string) =
    let german = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE")
    assertShown "html" (writtenIn machine renderText)
    assertShown "markdown" (writtenIn machine (writeAHeading german (RichText.Strong "dose") 1.4567))

[<Fact>]
let ``The report in the guide shows each part at once and is saved with the first section first`` () =
    inNewDirectory (fun () ->
        assertShown "text" (written showAReport)
        let page = File.ReadAllText "report.html"
        Assert.True(page.IndexOf "<h2>Findings</h2>" < page.IndexOf "<h2>Checks</h2>")
        Assert.DoesNotContain("(continued)", page))

[<Fact>]
let ``The F# example that saves a report deletes the images of an earlier one`` () =
    inNewDirectory (fun () ->
        Directory.CreateDirectory "docs" |> ignore
        use live = new TextContentWriter(TextWriter.Null)
        let withheld = ContentReport("Dose study", live)
        withheld.AddSection("Findings").WriteLine "The checks failed."
        saveReport withheld
        Assert.False(Directory.Exists "docs/images")

        let report = ContentReport("Dose study", live)
        report.AddSection("Findings").Write figure
        saveReport report
        Assert.Contains("](images/response-by-dose.svg)", File.ReadAllText "docs/report.md")
        Assert.Single(Directory.GetFiles "docs/images") |> ignore

        saveReport withheld
        Assert.Equal("# Dose study\n\n## Findings\n\nThe checks failed.\n", File.ReadAllText "docs/report.md")
        Assert.Empty(Directory.GetFiles "docs/images"))

[<Fact>]
let ``The F# example that keeps runs apart leaves the images of an earlier one`` () =
    inNewDirectory (fun () ->
        Directory.CreateDirectory "docs" |> ignore
        saveARun figure
        saveARun figure
        let runs = Directory.GetDirectories "docs/images"
        Assert.Equal(2, runs.Length)
        Assert.All(runs, fun run -> Assert.True(File.Exists(Path.Combine(run, "response-by-dose.svg"))))
        let document = File.ReadAllText "docs/report.md"
        Assert.Single(runs, fun run -> document.Contains $"](images/{Path.GetFileName run}/response-by-dose.svg)")
        |> ignore)

[<Fact>]
let ``The F# examples that wait save the data that they waited for`` () =
    inNewDirectory (fun () ->
        let token = TestContext.Current.CancellationToken
        let wait (saved: Task) = saved.WaitAsync(TimeSpan.FromSeconds 30.0, token).GetAwaiter().GetResult()
        let loading = TaskCompletionSource<DataFrame> TaskCreationOptions.RunContinuationsAsynchronously
        let page = saveWhenReady loading.Task
        let sites = saveSites (fun site _ -> if site = "South" then loading.Task else Task.FromResult trial) token
        Assert.False(File.Exists "report.html")
        Assert.False(File.Exists "sites.txt")

        loading.SetResult trial
        wait page
        wait sites
        let text = TextContentWriter.Render trial
        let markdown = MarkdownContentWriter.Render trial
        let html = HtmlContentWriter.Render trial
        Assert.EndsWith($"<body>\n{html}</body>\n</html>\n", File.ReadAllText "report.html")
        Assert.Equal($"North\n=====\n\n{text}\nSouth\n=====\n\n{text}", File.ReadAllText "sites.txt")
        Assert.Equal($"# North\n\n{markdown}\n# South\n\n{markdown}", File.ReadAllText "sites.md")
        let sitePage = File.ReadAllText "sites.html"
        Assert.EndsWith($"<body>\n<h1>North</h1>\n{html}<h1>South</h1>\n{html}</body>\n</html>\n", sitePage)

        Directory.CreateDirectory "docs" |> ignore
        let photo = savePhoto (fun _ -> Task.FromResult [| 1uy; 2uy |]) token
        wait photo
        Assert.Equal<string>([| Path.Combine("docs/photos", "north.png") |], photo.Result)
        Assert.Equal("**North**\n\n![The North site.](photos/north.png)\n", File.ReadAllText "docs/photo.md")
        Assert.Equal<byte>([| 1uy; 2uy |], File.ReadAllBytes "docs/photos/north.png"))

[<Fact>]
let ``A function in F# that fails after a wait keeps the old file`` () =
    inNewDirectory (fun () ->
        File.WriteAllText("report.md", "old")
        use source = new CancellationTokenSource()

        let saved =
            MarkdownContentWriter.SaveAsync(
                "report.md",
                (fun page token ->
                    task {
                        page.WriteLine "half"
                        do! Task.Delay(Timeout.Infinite, token)
                    }),
                cancellationToken = source.Token
            )

        Assert.False saved.IsCompleted
        source.Cancel()
        Assert.ThrowsAny<OperationCanceledException>(fun () -> saved.GetAwaiter().GetResult()) |> ignore
        Assert.Equal("old", File.ReadAllText "report.md")
        Assert.Single(Directory.GetFiles ".") |> ignore)

[<Fact>]
let ``The README shows what its F# example writes`` () =
    Assert.Contains($"```markdown\n{written writeTheReadme}```\n", page "README.md")

[<Fact>]
let ``The page that the F# example saves is complete, and another program can open it`` () =
    inNewDirectory (fun () ->
        saveAPage ()
        use file = new FileStream("report.html", FileMode.Open, FileAccess.ReadWrite, FileShare.None)
        use reader = new StreamReader(file)
        let text = reader.ReadToEnd()
        Assert.Contains("<h1>Dose study</h1>", text)
        Assert.EndsWith("</html>", text.TrimEnd()))
