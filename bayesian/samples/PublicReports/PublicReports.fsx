#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// What can other people read about two studies, and what can they no longer check?
open System
open System.IO
open System.Text
open Axiotypic.Statistics.Modeling.Plans

let studies = [ "original"; "replication" ]
let bundle = Path.Combine(__SOURCE_DIRECTORY__, "..", "Replication", "bundle")
let pathTo folder study = Path.Combine(folder, study + ".report.json")

let loadRecord folder study =
    use file = File.OpenRead(Path.Combine(folder, study + ".run"))
    RunRecord.Load file

let loadReport folder study =
    use file = File.OpenRead(pathTo folder study)
    PublicReport.Load file

let disclose (record: RunRecord) access =
    let code = "https://github.com/axiotypic/axiotypic-dotnet/tree/v0.26.0/bayesian/samples/Replication"
    let rows = "https://github.com/axiotypic/axiotypic-dotnet/blob/v0.26.0/bayesian/samples/Replication/bundle"
    let remark = "The rows are synthetic. The statements about planning and access are examples."

    match access with
    | "restricted" ->
        // These say whether each method finished well. They add little to what the estimates already tell about the rows.
        Disclosure
            .Create(
                AnalysisKind.Planned,
                code,
                "Write to data@example.org. A committee decides within a month. With the rows you also get the record."
            )
            .WithRemark(remark)
            .ReleaseDetails("wald", "fitStatus", "standardError")
            .ReleaseDetails("nuts", "divergences", "estimateSimulationError", "samplingCheck")
    | "open" ->
        // Anyone can get these rows, so nothing in the record needs protection.
        let disclosure =
            Disclosure
                .Create(AnalysisKind.Planned, code, $"The rows are in {rows}/{record.StudyId}.csv")
                .WithRemark(remark)
                .WithSignificantDigits(17)
                .AllowHashes()
                .ReleaseExpectedGrid()
                .ReleaseEvidence()
                .ReleasePlanChangeReason()

        (disclosure, record.Outcomes)
        ||> Seq.fold (fun all outcome ->
            let names =
                [|
                    yield! outcome.Details.Names
                    for effect in outcome.Effects do
                        yield! effect.Details.Names
                |]

            all.ReleaseReason(outcome.MethodId).ReleaseDetails(outcome.MethodId, names))
    | _ -> invalidArg "access" $"The access is open or restricted, and not {access}."

let makeReport folder access study =
    let record = loadRecord folder study
    PublicReport.Create(record, disclose record access)

// The authors read everything that the files would have. This writes no file.
let preview folder access =
    for study in studies do
        Console.WriteLine(makeReport folder access study)

    0

// Write both reports or neither. A pair with one report from another export could mix the two kinds of access.
let export folder target access =
    let reports = [ for study in studies -> pathTo target study, makeReport folder access study ]
    Directory.CreateDirectory target |> ignore
    let created = ResizeArray()

    try
        for path, report in reports do
            use file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)
            created.Add path
            report.Save file
    with _ ->
        Seq.iter File.Delete created
        reraise ()

    let names = String.concat " and " studies
    Console.WriteLine $"Exported {names} for {access} data."
    0

// A reader has only the exported files.
let read target =
    for study in studies do
        Console.WriteLine(loadReport target study)

    0

let textOf (report: PublicReport) =
    use text = new MemoryStream()
    report.Save text
    Encoding.UTF8.GetString(text.ToArray())

// Git can change the line ends of a text file.
let lines (text: string) = text.Replace("\r\n", "\n").Split '\n'

/// Compares one report with its record, and says whether they agree.
let agrees folder target access study =
    let published = lines (File.ReadAllText(pathTo target study))
    let expected = lines (textOf (makeReport folder access study))

    if published = expected then
        Console.WriteLine $"{study}, {access}: the report agrees with the record"
        true
    else
        // Print only the place. Either line can have a private value, and the output can end up in a public log.
        let same = Seq.zip published expected |> Seq.takeWhile (fun (one, other) -> one = other) |> Seq.length
        Console.WriteLine $"{study}, {access}: the report differs at line {same + 1}"
        false

// Someone with the private records can check that the reports say what the records say, and release only what they should.
let check sets =
    let results =
        [
            for folder, target, access in sets do
                yield! List.map (agrees folder target access) studies
        ]
    let isChecked = List.forall id results
    Console.WriteLine(if isChecked then "Checked." else "Not checked.")
    if isChecked then 0 else 1

let code =
    match fsi.CommandLineArgs[1..] with
    | [| "preview"; folder; access |] -> preview folder access
    | [| "export"; folder; target; access |] -> export folder target access
    | [| "read"; target |] -> read target
    | [| "check"; folder; target; access |] -> check [ folder, target, access ]
    | [||] -> check [ bundle, bundle, "open"; bundle, Path.Combine(__SOURCE_DIRECTORY__, "restricted"), "restricted" ]
    | _ ->
        invalidArg
            "args"
            "Use preview FOLDER ACCESS, export FOLDER TARGET ACCESS, read TARGET, check FOLDER TARGET ACCESS or no arguments."

exit code
