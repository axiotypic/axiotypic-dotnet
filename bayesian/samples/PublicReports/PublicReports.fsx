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
                .Create(AnalysisKind.Planned, code, $"The rows are in {record.StudyId}.csv, beside this report.")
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

// Make both reports before the first file, so that a refused report leaves nothing behind.
let export folder target access =
    let reports = studies |> List.map (makeReport folder access)
    Directory.CreateDirectory target |> ignore

    for study, report in List.zip studies reports do
        use file = new FileStream(pathTo target study, FileMode.CreateNew, FileAccess.Write)
        report.Save file
        Console.WriteLine $"{study}: exported for {access} data"

    0

// A reader has only the exported files.
let read target =
    for study in studies do
        Console.WriteLine(loadReport target study)

    0

// Git can change the line ends of a text file, so compare what the reports say and not the bytes of their files.
let lines (report: PublicReport) =
    use text = new MemoryStream()
    report.Save text
    (Encoding.UTF8.GetString(text.ToArray())).Split '\n'

/// Compares one report with its record, and says whether they agree.
let agrees folder target study =
    try
        let report = loadReport target study
        let published = lines report
        let expected = lines (PublicReport.Create(loadRecord folder study, report.Disclosure))

        if published = expected then
            Console.WriteLine $"{study}: the report agrees with the record"
            true
        else
            let line = Seq.zip published expected |> Seq.takeWhile (fun (one, other) -> one = other) |> Seq.length
            Console.WriteLine $"{study}: the report differs from the record"
            Console.WriteLine $"  report: {published[line].Trim()}"
            Console.WriteLine $"  record: {expected[line].Trim()}"
            false
    with
    | :? FormatException
    | :? ArgumentException as problem ->
        Console.WriteLine $"{study}: the report cannot be checked. {problem.Message}"
        false

// Someone with the private records can check that the reports say what the records say.
let check folder target =
    let results = studies |> List.map (agrees folder target)
    let isChecked = List.forall id results
    Console.WriteLine(if isChecked then "Checked." else "Not checked.")
    if isChecked then 0 else 1

let code =
    match fsi.CommandLineArgs[1..] with
    | [| "preview"; folder; access |] -> preview folder access
    | [| "export"; folder; target; access |] -> export folder target access
    | [| "read"; target |] -> read target
    | [| "check"; folder; target |] -> check folder target
    | [||] -> max (check bundle bundle) (check bundle (Path.Combine(__SOURCE_DIRECTORY__, "restricted")))
    | _ ->
        invalidArg
            "args"
            "Use preview FOLDER ACCESS, export FOLDER TARGET ACCESS, read TARGET, check FOLDER TARGET or no arguments."

exit code
