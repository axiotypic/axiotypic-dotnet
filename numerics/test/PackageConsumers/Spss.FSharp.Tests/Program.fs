// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program trimmed, with Native AOT and for the browser, where it must print the
// same lines. It uses no printf, and no union or record of its own, because printf and the methods that F# adds to those
// types use reflection, which the trimmer and the Native AOT compiler warn about.
//
// The expected values are those that pyreadstat reads from the same files. They are in survey.json, beside the SpssSurvey
// sample, and in expected.json, beside the tests of the reader.

open System
open System.Globalization
open System.IO
open System.Linq
open System.Reflection
open System.Threading
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.DataFrames.Spss

let require condition message = if not condition then failwith message

let bytes (name: string) =
    match Assembly.GetExecutingAssembly().GetManifestResourceStream name with
    | null -> failwith ("The program has no " + name + ".")
    | source ->
        use source = source
        use copy = new MemoryStream()
        source.CopyTo copy
        copy.ToArray()

let read (options: SpssOptions) (name: string) =
    use stream = new MemoryStream(bytes name)
    SpssFrames.Read(stream, options)

// SequenceEqual treats two missing numbers as equal, and = does not.
let same (label: string) (expected: 'T list) (found: seq<'T>) =
    require (Enumerable.SequenceEqual(found, expected)) (label + ": the values differ.")

let texts (name: string) (data: SpssDataset) =
    data.Frame.Column<NaValue<string>>(name) |> Seq.map (fun text -> if text.IsNa then "NA" else text.Value)

let clinic = Col.Named<string>("clinic")
let satisfaction = Col.Named<float>("satisfaction")
let wait = Col.Named<float>("wait")
let visit = Col.Named<NaValue<DateOnly>>("visit")

let checkSurvey (label: string) (survey: SpssDataset) =
    let frame = survey.Frame
    let question = survey.Variable satisfaction
    let visits = frame.Column visit
    same (label + ", satisfaction") [ 1.; 5.; nan; nan; 4.; 3.; nan ] (frame.Column satisfaction)
    same (label + ", wait") [ 12.; 30.5; nan; nan; nan; 45.; nan ] (frame.Column wait)
    require (visits[0].Value = DateOnly(2024, 2, 29) && visits[2].IsNa) (label + ": the dates differ.")
    require (question.Label = "How satisfied were you with your visit?") (label + ": the question differs.")
    require (question.Level = SpssMeasurementLevel.Ordinal) (label + ": the level differs.")
    require
        (survey.Variable(wait).MissingRange = Nullable(SpssMissingRange(900., 999.)))
        (label + ": the range differs.")
    // The code 900 has no label, so its reason is the code. The last person left the question blank, for no reason.
    survey
    |> texts "wait_reason"
    |> same (label + ", no wait") [ "NA"; "NA"; "Left before being seen"; "Not recorded"; "900"; "NA"; "NA" ]

    // Clinic A answered 1, 5, 98 and 99. With the codes as numbers, its mean would be 50.75.
    let means = frame.GroupByColumns(clinic).Summarize(satisfaction.Mean(MissingValueHandling.Omit).As("mean"))
    let clinics = means.Column clinic
    let mean = means.Column<float>("mean")
    same (label + ", means") [ 3.; 3.5 ] mean

    for i in 0 .. clinics.Count - 1 do
        let value = mean[i].ToString("F6", CultureInfo.InvariantCulture)
        Console.WriteLine(label + ", clinic " + clinics[i] + ": mean " + value)

    match question.ReasonColumn with
    | null -> failwith (label + ": there are no reasons.")
    | name ->
        let present = survey |> texts name |> Seq.filter (fun reason -> reason <> "NA") |> Seq.toArray
        same (label + ", reasons") [ "Don't know"; "Refused" ] present
        Console.WriteLine(label + ", reasons: " + String.Join(", ", present))

let run () =
    task {
        read (SpssOptions()) "survey.sav" |> checkSurvey "survey"
        use stream = new MemoryStream(bytes "survey.sav")
        let! later = SpssFrames.ReadAsync(stream, CancellationToken.None)
        checkSurvey "async survey" later

        // The caller can keep the codes, or name the columns of reasons.
        let kept = read (SpssOptions(MissingCodeHandling = SpssMissingCodeHandling.Keep)) "survey.sav"
        same "kept codes" [ 1.; 5.; 98.; 99.; 4.; 3.; nan ] (kept.Frame.Column satisfaction)
        let renamed = read (SpssOptions(ReasonSuffix = "_why")) "survey.sav"
        require (renamed.Variable(wait).ReasonColumn = "wait_why") "The column of reasons has another name."

        // Codes of text answers, and two codes with one label.
        let codes = read (SpssOptions()) "codes.sav"
        codes |> texts "nine" |> same "texts" [ "NA"; "other"; ""; "refused x"; "123456789"; "é" ]
        codes |> texts "nine_reason" |> same "reasons" [ "Would not say"; "NA"; "NA"; "NA"; "NA"; "NA" ]
        let shared = codes.Variable "same"
        require (shared.HasDuplicateLabels && shared.Codes.Count = 3) "The two codes must keep their label."
        Console.WriteLine "codes: texts and shared labels"

        // Write a survey with a description of its own, and read it again.
        let answers =
            ReadOnlyDataFrame.Create(
                ReadOnlySeries.Create([| 5.; nan |], satisfaction.Name),
                ReadOnlySeries.Create([| NaValue<string>.Na; NaValue<string>.op_Implicit "Refused" |], "why")
            )
        let question =
            SpssVariable(
                satisfaction.Name,
                Label = "How satisfied were you?",
                Codes = [ SpssCode(99, "Refused", isMissing = true) ],
                ReasonColumn = "why"
            )
        use written = new MemoryStream()
        do! SpssFrames.WriteAsync(written, SpssDataset(answers, [ question ]), CancellationToken.None)
        written.Position <- 0L
        let copy = SpssFrames.Read written
        same "written" [ 5.; nan ] (copy.Frame.Column satisfaction)
        copy |> texts "satisfaction_reason" |> same "written reasons" [ "NA"; "Refused" ]
        Console.WriteLine("written: " + string (copy.Variable(satisfaction).Label))

        // A shortened file never looks complete, and the caller sets the limits.
        let whole = bytes "survey.sav"

        let stopped =
            try
                use part = new MemoryStream(whole, 0, whole.Length - 1)
                SpssFrames.Read part |> ignore
                ""
            with :? InvalidDataException as error ->
                error.Message

        Console.WriteLine("cut short: " + stopped)
        require (stopped = "The file ends early.") "The reader must refuse a shortened file."

        let limited =
            try
                read (SpssOptions(Limits = FrameImportOptions(MaxRows = 6))) "survey.sav" |> ignore
                false
            with :? InvalidOperationException ->
                true

        require limited "The reader must keep to the limit on rows."
    }

run().GetAwaiter().GetResult()
