// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Compares what the F# examples write with content/Guide.md. The C# tests of the guide check that it holds these examples.
module Axiotypic.Content.FSharp.Tests.GuideTests

open System
open System.Globalization
open System.IO
open Axiotypic.Content
open Axiotypic.Content.FSharp.Tests.GuideExamples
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

/// What an example writes on a machine set to German, where a number has a comma.
let private written example =
    let previous = CultureInfo.CurrentCulture
    CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo "de-DE"

    try
        use output = new StringWriter(NewLine = "\n")
        example { Out = output }
        output.ToString()
    finally
        CultureInfo.CurrentCulture <- previous

let private assertShown fence (output: string) = Assert.Contains($"```{fence}\n{output}```\n", guide)

[<Fact>]
let ``The guide shows what each F# example writes`` () =
    inNewDirectory (fun () ->
        for example in [ printAFrame; describeAType; writeATable; titleATable; formatAType; addToAType ] do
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

        assertShown "html" (written writeMarkup)

        let path = Path.GetFullPath "figures/response-by-dose.html"
        assertShown "text" ((written showAFigure).Replace(path, "/home/ann/figures/response-by-dose.html"))
        Assert.True(File.Exists path)
        Assert.Equal("Response by dose\nThe response rises with the dose.\n", written saveNoFigure)

        Directory.CreateDirectory "docs" |> ignore
        saveImages ()
        assertShown "markdown" (File.ReadAllText("docs/report.md").ReplaceLineEndings "\n")
        Assert.StartsWith("<svg ", File.ReadAllText "docs/images/response-by-dose.svg"))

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
